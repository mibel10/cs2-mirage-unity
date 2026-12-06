using CS2Prototype.Multiplayer;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;

internal static class TlsTests
{
    private static async Task Check(string certificatePath, bool expected)
    {
        using var certificate = new X509Certificate2(certificatePath, "test-only");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(() =>
            {
                using var tcp = listener.AcceptTcpClient();
                using var peer = new MirageTlsMatchPeer(tcp);
                try
                {
                    peer.Authenticate(null, certificate);
                }
                catch (AuthenticationException) when (!expected) { return; }
                catch (System.IO.IOException) when (!expected) { return; }
                if (!expected) return;
                try
                {
                    peer.RunReader(frame =>
                    {
                        if (frame != "Olá, Mirage")
                            throw new InvalidOperationException("unexpected client frame");
                        if (!peer.TrySend("Recebido"))
                            throw new InvalidOperationException("server could not reply");
                    });
                }
                catch (System.IO.IOException) { }
            });
            using var clientSocket = new TcpClient();
            await clientSocket.ConnectAsync(IPAddress.Loopback, port);
            using var client = new MirageTlsMatchPeer(clientSocket);
            if (!expected)
            {
                bool rejected = false;
                try { client.Authenticate("wrong.example", null); }
                catch (AuthenticationException) { rejected = true; }
                if (!rejected) throw new InvalidOperationException("certificate name was not enforced");
            }
            else
            {
                client.Authenticate("localhost", null);
                if (!client.TrySend("Olá, Mirage")) throw new InvalidOperationException("client could not queue hello");
                await Task.Run(() => client.RunReader(frame =>
                {
                    if (frame != "Recebido") throw new InvalidOperationException("unexpected reply");
                    client.Dispose();
                })).WaitAsync(TimeSpan.FromSeconds(5));
            }
            await server.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { listener.Stop(); }
    }

    public static Task RoundTrip(string certificatePath) => Check(certificatePath, true);
    public static Task RejectWrongHost(string certificatePath) => Check(certificatePath, false);
}
