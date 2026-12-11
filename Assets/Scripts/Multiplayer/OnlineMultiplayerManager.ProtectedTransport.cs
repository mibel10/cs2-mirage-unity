using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private readonly Dictionary<IPEndPoint, MirageTlsMatchPeer> _tlsPeers = new Dictionary<IPEndPoint, MirageTlsMatchPeer>();
        // Pending (pre-auth) sockets carry their accept timestamp: the per-read
        // TLS timeout alone does not bound a slowloris handshake.
        private readonly Dictionary<TcpClient, long> _tlsPendingSockets = new Dictionary<TcpClient, long>();
        private const long TlsHandshakeDeadlineMs = 10000;
        private const int MaxPendingPerIp = 3;
        private TcpListener _tlsListener;

        private static string GetProtectedSetting(string argument, string variable)
        {
            string prefix = argument + "=";
            foreach (string value in Environment.GetCommandLineArgs())
                if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return value.Substring(prefix.Length);
            return Environment.GetEnvironmentVariable(variable);
        }

        [Serializable]
        private sealed class ProtectedEndpointSettings
        {
            public string host = "";
            public int port = 443;
        }

        internal static bool TryGetProtectedEndpoint(out string dnsName, out int port)
        {
            dnsName = GetProtectedSetting("--protected-host", "MIRAGE_EAC_HOST")?.Trim();
            string raw = GetProtectedSetting("--protected-port", "MIRAGE_EAC_PORT");
            port = 443;
            if (string.IsNullOrEmpty(dnsName))
            {
                try
                {
                    string path = Path.Combine(UnityEngine.Application.streamingAssetsPath, "mirage-protected-endpoint.json");
                    var file = new FileInfo(path);
                    if (!file.Exists || file.Length > 4096) return false;
                    var config = UnityEngine.JsonUtility.FromJson<ProtectedEndpointSettings>(File.ReadAllText(path));
                    if (config == null) return false;
                    dnsName = config.host?.Trim();
                    port = config.port;
                }
                catch (Exception) { return false; }
            }

            if (!string.IsNullOrEmpty(raw) && !int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out port))
                return false;
            return !string.IsNullOrEmpty(dnsName) && Uri.CheckHostName(dnsName) == UriHostNameType.Dns &&
                port >= 1 && port <= 65535;
        }

        private void StartTlsHost(int gen)
        {
            string certificatePath = Environment.GetEnvironmentVariable("MIRAGE_EAC_TLS_PFX");
            string password = Environment.GetEnvironmentVariable("MIRAGE_EAC_TLS_PFX_PASSWORD");
            if (!TryGetProtectedEndpoint(out _, out int port) || string.IsNullOrWhiteSpace(certificatePath) || !File.Exists(certificatePath))
            {
                Disconnect();
                ConnectionError("Configure o domínio, porta e certificado TLS do servidor protegido.");
                return;
            }

            var listener = new TcpListener(IPAddress.Any, port);
            X509Certificate2 certificate = null;
            try
            {
                certificate = new X509Certificate2(certificatePath, password, X509KeyStorageFlags.EphemeralKeySet);
                if (!certificate.HasPrivateKey) throw new InvalidOperationException();
                listener.Start(MaxPlayers + 2);
            }
            catch (Exception)
            {
                listener.Stop();
                certificate?.Dispose();
                Disconnect();
                ConnectionError("Falha ao abrir o servidor TLS. Confira certificado, chave privada e porta.");
                return;
            }
            _tlsListener = listener;
            RoomCode = "EAC";
            IsHost = true;
            IsConnecting = false;
            SetStatus("Servidor EAC dedicado pronto.");
            try { OnHostReady?.Invoke(""); }
            catch (Exception)
            {
                listener.Stop();
                if (_tlsListener == listener) _tlsListener = null;
                certificate.Dispose();
                if (gen == _sessionGeneration)
                {
                    Disconnect();
                    ConnectionError("Falha ao iniciar o servidor TLS protegido.");
                }
                return;
            }
            if (!_running || gen != _sessionGeneration)
            {
                listener.Stop();
                if (_tlsListener == listener) _tlsListener = null;
                certificate.Dispose();
                return;
            }

            var thread = new Thread(() =>
            {
                try
                {
                    while (_running && gen == _sessionGeneration)
                    {
                        TcpClient client = listener.AcceptTcpClient();
                        lock (_netLock)
                        {
                            int sameIp = 0;
                            var remoteIp = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
                            if (remoteIp != null)
                            {
                                foreach (var pending in _tlsPendingSockets.Keys)
                                {
                                    try { if (remoteIp.Equals((pending.Client.RemoteEndPoint as IPEndPoint)?.Address)) sameIp++; }
                                    catch (Exception) { }
                                }
                                foreach (var endpoint in _tlsPeers.Keys)
                                    if (remoteIp.Equals(endpoint.Address)) sameIp++;
                            }
                            if (!_running || gen != _sessionGeneration || _tlsPeers.Count + _tlsPendingSockets.Count >= MaxPlayers + 2 ||
                                sameIp >= MaxPendingPerIp)
                            {
                                client.Close();
                                continue;
                            }
                            _tlsPendingSockets[client] = NowMs();
                        }
                        var peerThread = new Thread(() => RunProtectedSocket(gen, client, null, certificate)) { IsBackground = true };
                        try { peerThread.Start(); }
                        catch (Exception)
                        {
                            lock (_netLock) _tlsPendingSockets.Remove(client);
                            client.Close();
                        }
                    }
                }
                catch (Exception)
                {
                    if (_running && gen == _sessionGeneration) FailConnection(gen, "O servidor TLS protegido foi interrompido.");
                }
                // Certificate handshake workers may still retain a reference; GC releases it once they finish.
            }) { IsBackground = true, Name = "Mirage protected listener" };
            try { thread.Start(); }
            catch (Exception)
            {
                listener.Stop();
                if (_tlsListener == listener) _tlsListener = null;
                certificate.Dispose();
                if (gen == _sessionGeneration)
                {
                    Disconnect();
                    ConnectionError("Falha ao iniciar o servidor TLS protegido.");
                }
                return;
            }
        }

        private void StartTlsClient(int gen)
        {
            if (!TryGetProtectedEndpoint(out string host, out int port))
            {
                FailConnection(gen, "Endereço do servidor EAC inválido.");
                return;
            }
            SetStatus("Conectando por TLS ao servidor EAC...");
            var client = new TcpClient();
            lock (_netLock) _tlsPendingSockets[client] = NowMs();
            var thread = new Thread(() =>
            {
                try
                {
                    IAsyncResult connect = client.BeginConnect(host, port, null, null);
                    using (var done = connect.AsyncWaitHandle)
                        if (!done.WaitOne(8000)) throw new TimeoutException();
                    client.EndConnect(connect);
                }
                catch (Exception)
                {
                    lock (_netLock) _tlsPendingSockets.Remove(client);
                    client.Close();
                    if (_running && gen == _sessionGeneration) FailConnection(gen, "Não foi possível conectar ao servidor EAC.");
                    return;
                }
                RunProtectedSocket(gen, client, host, null);
            }) { IsBackground = true, Name = "Mirage protected client" };
            try { thread.Start(); }
            catch (Exception)
            {
                lock (_netLock) _tlsPendingSockets.Remove(client);
                client.Close();
                if (_running && gen == _sessionGeneration) FailConnection(gen, "Não foi possível conectar ao servidor EAC.");
                return;
            }
        }

        // Closes pre-auth sockets whose total handshake time exceeded the deadline,
        // regardless of how slowly the peer drips bytes (per-read timeouts renew).
        private void SweepStaleTlsPending(long now)
        {
            List<TcpClient> stale = null;
            lock (_netLock)
            {
                foreach (var pending in _tlsPendingSockets)
                    if (now - pending.Value > TlsHandshakeDeadlineMs)
                        (stale ??= new List<TcpClient>()).Add(pending.Key);
                if (stale != null)
                    foreach (var socket in stale) _tlsPendingSockets.Remove(socket);
            }
            if (stale != null)
                foreach (var socket in stale)
                {
                    try { socket.Close(); } catch (Exception) { }
                }
        }

        private void RunProtectedSocket(int gen, TcpClient client, string host, X509Certificate2 serverCertificate)
        {
            MirageTlsMatchPeer peer = null;
            try
            {
                peer = new MirageTlsMatchPeer(client);
                peer.Authenticate(host, serverCertificate);
                peer.EstablishedAtMs = NowMs();
                var established = peer;
                lock (_netLock)
                {
                    _tlsPendingSockets.Remove(client);
                    if (!_running || gen != _sessionGeneration) return;
                    _tlsPeers.Add(peer.Endpoint, peer);
                }
                _mainThreadActions.Enqueue(() =>
                {
                    if (gen != _sessionGeneration || host == null) return;
                    _hostEndPoint = established.Endpoint;
                    IsClient = true;
                    Interlocked.Exchange(ref _lastHostPongTicks, NowMs());
                });
                peer.RunReader(frame =>
                {
                    if (!_running || gen != _sessionGeneration) return;
                    // Shed the frame instead of throwing through RunReader and
                    // tearing down an otherwise healthy verified connection.
                    if (_incomingPackets.Count >= 2048) return;
                    // Preserve ordering against subsequent disconnect and other session generations.
                    _incomingPackets.Enqueue(new IncomingPacket { sender = established.Endpoint, payload = frame, generation = gen });
                });
            }
            catch (Exception)
            {
                // No SDK frames or credentials in errors, only a generic TLS/connection result.
            }
            finally
            {
                client.Close();
                peer?.Dispose();
                lock (_netLock)
                {
                    _tlsPendingSockets.Remove(client);
                    if (peer != null && _tlsPeers.TryGetValue(peer.Endpoint, out var current) && current == peer)
                        _tlsPeers.Remove(peer.Endpoint);
                }
                if (gen == _sessionGeneration)
                {
                    if (host != null)
                        FailConnection(gen, "Conexão TLS protegida encerrada ou certificado não confiável. Não houve troca de fila.");
                    else if (peer != null)
                    {
                        var endpoint = peer.Endpoint;
                        _mainThreadActions.Enqueue(() =>
                        {
                            if (gen != _sessionGeneration) return;
                            // Existing authenticated peers are removed immediately, rather than waiting for the heartbeat.
                            if (_protectedPeers.TryGetValue(endpoint.ToString(), out var state))
                                RejectProtectedPeer(state);
                        });
                    }
                }
            }
        }

        private void SendProtectedTransport(IPEndPoint endpoint, string payload)
        {
            MirageTlsMatchPeer peer;
            lock (_netLock) _tlsPeers.TryGetValue(endpoint, out peer);
            if (peer != null && !peer.TrySend(payload)) peer.Dispose();
        }

        private void CloseProtectedPeerTransport(IPEndPoint endpoint)
        {
            MirageTlsMatchPeer peer;
            lock (_netLock) _tlsPeers.TryGetValue(endpoint, out peer);
            peer?.Dispose();
        }

        private void CloseProtectedTransport()
        {
            try { _tlsListener?.Stop(); } catch (Exception) { }
            _tlsListener = null;
            MirageTlsMatchPeer[] peers;
            TcpClient[] pending;
            lock (_netLock)
            {
                peers = _tlsPeers.Values.ToArray();
                pending = new List<TcpClient>(_tlsPendingSockets.Keys).ToArray();
                _tlsPeers.Clear();
                _tlsPendingSockets.Clear();
            }
            foreach (var peer in peers) peer.Dispose();
            foreach (var socket in pending) socket.Close();
        }

        private bool ProcessProtectedHeartbeat(IPEndPoint sender, string[] parts, string cmd)
        {
            if (_sessionPool != MirageMatchPool.Protected || (cmd != "PING" && cmd != "PONG")) return false;
            if ((IsHost && _protectedPeers.ContainsKey(sender.ToString())) ||
                (IsClient && _hostEndPoint != null && sender.Equals(_hostEndPoint)))
            {
                TouchPeerHeartbeat(sender);
                if (cmd == "PING" && long.TryParse(parts[1], out long ticks))
                    SendProtectedTransport(sender, "PONG|" + ticks.ToString(CultureInfo.InvariantCulture));
                else if (IsClient && long.TryParse(parts[1], out ticks))
                    Telemetry.RecordPongReceived(ticks);
            }
            return true;
        }
    }
}
