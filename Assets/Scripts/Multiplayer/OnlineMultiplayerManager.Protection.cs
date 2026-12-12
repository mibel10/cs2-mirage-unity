using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private const long EacClientStartupTimeoutMs = 180000;
        private const long EacHandshakeTimeoutMs = 75000;
        private MirageMatchPool _sessionPool;
        private IMirageEacProvider _eac;
        private bool _eacServer;
        private string _eacClientNonce;
        private bool _eacHelloSent;
        private bool _eacConnectStarted;
        private bool _eacPeerReady;
        private long _eacDeadline;
        private int _eacSendIndex;
        private readonly List<byte[]> _eacClientBuffer = new List<byte[]>();
        private MirageEacOrderedMessages _eacClientReceive = new MirageEacOrderedMessages();
        private readonly Dictionary<string, PendingProtectedPeer> _protectedPeers = new Dictionary<string, PendingProtectedPeer>();

        private sealed class PendingProtectedPeer
        {
            public IPEndPoint Endpoint;
            public string ConnectionId;
            public string Nonce;
            public string Name;
            public string Team;
            public long Deadline;
            public int SendIndex;
            public bool Verified;
            public MirageEacOrderedMessages Receive = new MirageEacOrderedMessages();
        }

        private void ConnectionError(string message)
        {
            StatusMessage = message;
            OnStatusChanged?.Invoke(message);
            OnConnectionFailed?.Invoke(message);
        }

        private bool StartProtectedSession(bool server)
        {
            if (_sessionPool != MirageMatchPool.Protected)
            {
                ConnectionError("Fila protegida indisponível nesta sessão.");
                return false;
            }
            _eac = MirageEacRuntime.Provider;
            _eacServer = server;

            if (_eac == null)
            {
                ConnectionError("Fila protegida indisponível: Easy Anti-Cheat não configurado nesta instalação.");
                return false;
            }

            if (server)
            {
                _eac.PeerProtectionChanged += OnProtectionChanged;
                _eac.ServerMessageToPeer += SendEacToPeer;
            }
            else
            {
                _eac.ClientMessageToServer += SendEacToServer;
                _eacClientNonce = Guid.NewGuid().ToString("N");
                _eacDeadline = NowMs() + EacClientStartupTimeoutMs;
            }
            bool started = server ? _eac.StartServer() && _eac.ServerReady : _eac.StartClient();
            if (started) return true;
            string details = server ? null : _eac.ClientFailureMessage;
            ReleaseProtectedSession();
            ConnectionError(server ? "Servidor protegido não pôde iniciar o EAC." :
                details ?? "Não foi possível iniciar o EAC. Abra o modo protegido no launcher.");
            return false;
        }

        private void ReleaseProtectedSession()
        {
            var eac = _eac;
            _eac = null;
            if (eac != null)
            {
                eac.PeerProtectionChanged -= OnProtectionChanged;
                eac.ServerMessageToPeer -= SendEacToPeer;
                eac.ClientMessageToServer -= SendEacToServer;
                if (_eacServer)
                {
                    foreach (var peer in _protectedPeers.Values)
                        eac.UnregisterPeer(peer.ConnectionId);
                    eac.StopServer();
                }
                else eac.StopClient();
            }
            _protectedPeers.Clear();
            _eacServer = false;
            _eacHelloSent = false;
            _eacConnectStarted = false;
            _eacPeerReady = false;
            _eacDeadline = 0;
            _eacSendIndex = 0;
            _eacClientNonce = null;
            _eacClientBuffer.Clear();
            _eacClientReceive = new MirageEacOrderedMessages();
        }

        private void TickProtection()
        {
            SweepStaleTlsPending(NowMs());
            if (_sessionPool != MirageMatchPool.Protected || _eac == null) return;
            if (_eacServer)
            {
                if (!_eac.ServerReady)
                {
                    Disconnect();
                    ConnectionError("Servidor protegido perdeu a proteção EAC.");
                    return;
                }
                long now = NowMs();
                MirageTlsMatchPeer[] stale;
                lock (_netLock)
                    stale = _tlsPeers.Values.Where(x => now - x.EstablishedAtMs > 30000 &&
                        !_protectedPeers.ContainsKey(x.Endpoint.ToString())).ToArray();
                foreach (var socket in stale) socket.Dispose();
                foreach (var peer in _protectedPeers.Values.Where(x => !x.Verified && now >= x.Deadline).ToArray())
                    RejectProtectedPeer(peer);
                return;
            }
            string failure = _eac.ClientFailureMessage;
            if (!string.IsNullOrEmpty(failure) || (IsJoined && !_eac.ClientReady))
            {
                Disconnect();
                ConnectionError(failure ?? "A sessão protegida do EAC foi interrompida.");
                return;
            }
            if (IsJoined) return;
            if (NowMs() >= _eacDeadline)
            {
                Disconnect();
                ConnectionError("O Easy Anti-Cheat não validou a conexão a tempo. Não houve troca de fila.");
                return;
            }
            if (_eacHelloSent || !_eac.ClientReady) return;
            string puid = _eac.ClientProductUserId;
            string token = _eac.ClientIdentityToken;
            if (!IsValidEacPuid(puid) || !IsValidEacToken(token)) return;
            if (!_eacConnectStarted)
            {
                _eacConnectStarted = true;
                StartTlsClient(_sessionGeneration);
                return;
            }
            if (_hostEndPoint == null) return;
            _eacHelloSent = true;
            _eacDeadline = NowMs() + EacHandshakeTimeoutMs;
            SendReliableToEndpoint(_hostEndPoint, $"EAC_HELLO|{RoomCode}|{LocalPlayerName}|{LocalTeam}|{_eacClientNonce}|{puid}|{token}|{MirageMatchRevision.LegacyHello}");
        }

        private static bool IsValidEacPuid(string value) =>
            value != null && value.Length == 32 && value.All(Uri.IsHexDigit);

        private static bool IsValidEacToken(string token) =>
            token != null && token.Length > 0 && token.Length <= 4096 &&
            token.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_');

        // The protected TLS handshake is quarantined from all application packets.
        // Endpoint + a fresh attempt nonce map the transport to one server-generated SDK handle.
        private bool HandleProtectionPacket(IPEndPoint sender, string[] parts, string cmd)
        {
            if (_sessionPool != MirageMatchPool.Protected)
            {
                if (IsHost && cmd == "EAC_HELLO")
                    SendReliableToEndpoint(sender, "REJECT|Esta sala não usa Easy Anti-Cheat.");
                return cmd.StartsWith("EAC_", StringComparison.Ordinal);
            }
            if (IsHost)
            {
                lock (_netLock)
                    if (!_tlsPeers.ContainsKey(sender)) return true;
                switch (cmd)
                {
                    case "HELLO":
                        SendReliableToEndpoint(sender, "REJECT|Esta sala exige Easy Anti-Cheat.");
                        return true;
                    case "EAC_HELLO":
                        BeginProtectedPeer(sender, parts);
                        return true;
                    case "EAC_DATA":
                        if (_protectedPeers.TryGetValue(sender.ToString(), out var peer) &&
                            TryParseEacData(parts, peer.Nonce, out int seq, out byte[] bytes))
                            peer.Receive.Push(seq, bytes, payload =>
                            {
                                if (_protectedPeers.ContainsKey(sender.ToString()))
                                    _eac?.ReceiveFromPeer(peer.ConnectionId, payload);
                            });
                        return true;
                    default:
                        // Even a verified peer cannot send roster/moderation or server-only commands.
                        if (!_protectedPeers.TryGetValue(sender.ToString(), out var active) || !active.Verified)
                            return true;
                        switch (cmd)
                        {
                            case "STATE":
                            case "SHOOT":
                            case "HIT":
                            case "BOMB_DEFUSE_REQ":
                            case "C4_HOLD":
                                return !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int claimedId) ||
                                    claimedId != GetPeerIdByEndpoint(sender);
                            case "KILL":
                            case "BOMB_PLANT_REQ":
                                return false;
                            default:
                                return true;
                        }
                }
            }
            if (!IsClient || _hostEndPoint == null || !sender.Equals(_hostEndPoint)) return true;
            if (cmd == "EAC_READY")
            {
                if (!_eacHelloSent || parts.Length != 2 || parts[1] != _eacClientNonce || _eacPeerReady) return true;
                _eacPeerReady = true;
                lock (_netLock)
                    if (_tlsPeers.TryGetValue(sender, out var tlsPeer)) tlsPeer.Verified = true;
                foreach (var packet in _eacClientBuffer)
                    SendEacData(sender, _eacClientNonce, _eacSendIndex++, packet);
                _eacClientBuffer.Clear();
                return true;
            }
            if (cmd == "EAC_DATA")
            {
                if (_eacHelloSent && TryParseEacData(parts, _eacClientNonce, out int seq, out byte[] bytes))
                    _eacClientReceive.Push(seq, bytes, payload => _eac?.ReceiveFromServer(payload));
                return true;
            }
            if (cmd == "REJECT") return false;
            if (cmd == "ROOM_RULES" || cmd == "ROOM_OFFER" || cmd == "ROOM_SEAT" || cmd == "ROOM_ACTOR" || cmd == "ROOM_MATCH")
                return !_eacHelloSent || _eac?.ClientReady != true || !string.IsNullOrEmpty(_eac.ClientFailureMessage);
            if (cmd == "WELCOME")
                return !_eacHelloSent || _eac?.ClientReady != true || parts.Length != 7 ||
                    parts[5] != "EAC" || parts[6] != _eacClientNonce || IsJoined;
            return !IsJoined || cmd.StartsWith("EAC_", StringComparison.Ordinal);
        }

        private void BeginProtectedPeer(IPEndPoint sender, string[] parts)
        {
            if (!IsDedicatedServer || _eac?.ServerReady != true || parts.Length < 7 || parts[2].Length > 48 ||
                !string.Equals(parts[1], RoomCode, StringComparison.Ordinal) ||
                !Guid.TryParseExact(parts[4], "N", out _) || !IsValidEacPuid(parts[5]) || !IsValidEacToken(parts[6])) return;
            lock (_netLock)
                if (!_tlsPeers.ContainsKey(sender)) return;
            if (parts.Length != 8 || !string.Equals(parts[7], MirageMatchRevision.LegacyHello, StringComparison.Ordinal))
            {
                SendReliableToEndpoint(sender, "REJECT|Atualize o Mirage. Versão de partida incompatível.");
                return;
            }

            string key = sender.ToString();
            if (_protectedPeers.TryGetValue(key, out var current))
            {
                if (current.Nonce == parts[4])
                    SendReliableToEndpoint(sender, "EAC_READY|" + current.Nonce);
                return;
            }
            if (_protectedPeers.Count >= MaxPlayers - 1)
            {
                SendReliableToEndpoint(sender, "REJECT|A sala protegida está cheia.");
                return;
            }
            var peer = new PendingProtectedPeer
            {
                Endpoint = sender,
                ConnectionId = Guid.NewGuid().ToString("N"),
                Nonce = parts[4],
                Name = Sanitize(parts[2]),
                Team = parts[3] == "T" ? "T" : "CT",
                Deadline = NowMs() + EacHandshakeTimeoutMs
            };
            _protectedPeers.Add(key, peer);
            if (!_eac.RegisterPeer(peer.ConnectionId, parts[5], parts[6]))
            {
                RejectProtectedPeer(peer);
                return;
            }
            SendReliableToEndpoint(sender, "EAC_READY|" + peer.Nonce);
        }

        private void OnProtectionChanged(string connectionId, bool verified)
        {
            var peer = _protectedPeers.Values.FirstOrDefault(x => x.ConnectionId == connectionId);
            if (peer == null) return;
            if (!verified || (!peer.Verified && NowMs() >= peer.Deadline))
            {
                RejectProtectedPeer(peer);
                return;
            }
            if (peer.Verified) return;
            peer.Verified = true;
            lock (_netLock)
                if (_tlsPeers.TryGetValue(peer.Endpoint, out var tlsPeer)) tlsPeer.Verified = true;
            if (!AdmitPeer(peer.Endpoint, peer.Name, peer.Team, "|EAC|" + peer.Nonce))
                RejectProtectedPeer(peer);
        }

        private void RejectProtectedPeer(PendingProtectedPeer peer)
        {
            _protectedPeers.Remove(peer.Endpoint.ToString());
            _eac?.UnregisterPeer(peer.ConnectionId);
            int id = 0;
            lock (_netLock)
            {
                if (_endpointToPeerId.TryGetValue(peer.Endpoint.ToString(), out id))
                {
                    _endpointToPeerId.Remove(peer.Endpoint.ToString());
                    _hostPeers.Remove(id);
                }
            }
            SendReliableToEndpoint(peer.Endpoint, "REJECT|A conexão não foi validada pelo Easy Anti-Cheat.");
            if (id != 0)
            {
                BroadcastReliableFromHost("LEAVE|" + id, id);
                HandleLeaveLocal(id);
                // Remove the authority actor too; leaving it connected would
                // burn a team slot and resurrect the avatar every round.
                SetRoomPeerConnected(id, false, remove: true);
            }
        }

        private void ForgetProtectedPeer(IPEndPoint endpoint)
        {
            string key = endpoint.ToString();
            if (_protectedPeers.TryGetValue(key, out var peer))
            {
                _protectedPeers.Remove(key);
                _eac?.UnregisterPeer(peer.ConnectionId);
            }
        }

        private void SendEacToPeer(string connectionId, byte[] bytes)
        {
            var peer = _protectedPeers.Values.FirstOrDefault(x => x.ConnectionId == connectionId);
            if (peer != null) SendEacData(peer.Endpoint, peer.Nonce, peer.SendIndex++, bytes);
        }

        private void SendEacToServer(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MirageEacOrderedMessages.MaxMessageBytes) return;
            if (_eacPeerReady) SendEacData(_hostEndPoint, _eacClientNonce, _eacSendIndex++, bytes);
            else if (_eacClientBuffer.Count < MirageEacOrderedMessages.MaxOutOfOrder)
                _eacClientBuffer.Add((byte[])bytes.Clone());
        }

        private void SendEacData(IPEndPoint endpoint, string nonce, int sequence, byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MirageEacOrderedMessages.MaxMessageBytes) return;
            SendReliableToEndpoint(endpoint, $"EAC_DATA|{nonce}|{sequence.ToString(CultureInfo.InvariantCulture)}|{Convert.ToBase64String(bytes)}");
        }

        private static bool TryParseEacData(string[] parts, string nonce, out int seq, out byte[] bytes)
        {
            seq = -1;
            bytes = null;
            if (parts.Length != 4 || parts[1] != nonce || parts[3].Length > 4 * ((MirageEacOrderedMessages.MaxMessageBytes + 2) / 3) ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out seq))
                return false;
            try { bytes = Convert.FromBase64String(parts[3]); }
            catch (FormatException) { return false; }
            return bytes.Length > 0 && bytes.Length <= MirageEacOrderedMessages.MaxMessageBytes;
        }
    }
}
