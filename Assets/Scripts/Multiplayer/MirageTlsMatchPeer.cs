using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace CS2Prototype.Multiplayer
{
    // One authenticated TLS stream, independent read/write workers, bounded UTF-8 frames.
    internal sealed class MirageTlsMatchPeer : IDisposable
    {
        internal const int MaxFrameBytes = 16384;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly TcpClient tcp;
        private readonly BlockingCollection<byte[]> outbound = new BlockingCollection<byte[]>(256);
        private SslStream stream;
        private int disposed;

        public MirageTlsMatchPeer(TcpClient tcp)
        {
            this.tcp = tcp;
            Endpoint = (IPEndPoint)tcp.Client.RemoteEndPoint;
            tcp.NoDelay = true;
            tcp.ReceiveTimeout = 10000;
            tcp.SendTimeout = 10000;
        }

        public IPEndPoint Endpoint { get; }
        internal long EstablishedAtMs { get; set; }
        // Set by the session layer once EAC verification completes; pre-verification
        // frame rate is capped far lower (see RunReader).
        internal volatile bool Verified;

        public void Authenticate(string dnsName, X509Certificate2 serverCertificate)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            stream = new SslStream(tcp.GetStream(), false)
            {
                ReadTimeout = 10000,
                WriteTimeout = 10000
            };
            if (serverCertificate == null)
                stream.AuthenticateAsClient(dnsName, null, SslProtocols.None, true);
            else
                stream.AuthenticateAsServer(serverCertificate, false, SslProtocols.None, false);
            // Total handshake deadline: per-read timeouts alone let a peer drip
            // one byte per window and hold a pending slot indefinitely.
            if (System.Diagnostics.Stopwatch.GetTimestamp() - started >
                System.Diagnostics.Stopwatch.Frequency * 10)
                throw new AuthenticationException("TLS handshake deadline exceeded");
            if (stream.SslProtocol != SslProtocols.Tls12 && (int)stream.SslProtocol != 12288 /* TLS 1.3 */)
                throw new AuthenticationException("TLS 1.2 or later required");
            // TLS authentication cannot hang indefinitely. Once active, game heartbeat
            // processing owns the stricter connection timeout.
            stream.ReadTimeout = 60000;
            stream.WriteTimeout = 10000;
        }

        public bool TrySend(string message)
        {
            if (Volatile.Read(ref disposed) != 0 || string.IsNullOrEmpty(message) || message.Length > MaxFrameBytes) return false;
            try
            {
                if (Utf8.GetByteCount(message) > MaxFrameBytes) return false;
                return outbound.TryAdd(Utf8.GetBytes(message));
            }
            catch (InvalidOperationException) { return false; }
            catch (EncoderFallbackException) { return false; }
        }

        public void RunReader(Action<string> handleFrame)
        {
            var writer = new Thread(RunWriter) { IsBackground = true, Name = "Mirage TLS writer" };
            writer.Start();
            var length = new byte[4];
            long window = System.Diagnostics.Stopwatch.GetTimestamp();
            int count = 0;
            while (Volatile.Read(ref disposed) == 0)
            {
                ReadExact(stream, length);
                int n = (length[0] << 24) | (length[1] << 16) | (length[2] << 8) | length[3];
                if (n <= 0 || n > MaxFrameBytes) throw new InvalidDataException("Invalid TLS frame size");
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (now - window >= System.Diagnostics.Stopwatch.Frequency)
                {
                    window = now;
                    count = 0;
                }
                if (++count > (Verified ? 512 : 32)) throw new InvalidDataException("TLS frame rate exceeded");
                var payload = new byte[n];
                ReadExact(stream, payload);
                handleFrame(Utf8.GetString(payload));
            }
        }

        private void RunWriter()
        {
            try
            {
                byte[] record = new byte[MaxFrameBytes + 4];
                foreach (byte[] payload in outbound.GetConsumingEnumerable())
                {
                    int n = payload.Length;
                    record[0] = (byte)(n >> 24);
                    record[1] = (byte)(n >> 16);
                    record[2] = (byte)(n >> 8);
                    record[3] = (byte)n;
                    Buffer.BlockCopy(payload, 0, record, 4, n);
                    stream.Write(record, 0, n + 4);
                }
            }
            catch (Exception) { Dispose(); }
        }

        internal static void ReadExact(Stream input, byte[] result)
        {
            int read = 0;
            while (read < result.Length)
            {
                int n = input.Read(result, read, result.Length - read);
                if (n <= 0) throw new EndOfStreamException();
                read += n;
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            outbound.CompleteAdding();
            try { tcp.Close(); } catch (Exception) { }
            try { stream?.Dispose(); } catch (Exception) { }
        }
    }
}
