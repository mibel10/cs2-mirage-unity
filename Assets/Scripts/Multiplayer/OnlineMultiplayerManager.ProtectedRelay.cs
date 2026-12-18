using System;
using System.Globalization;
using System.Net;
using CS2Prototype.Network.UGS.Core;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        // Identity for the existing game protocol only. All real I/O uses DTLS via Unity Relay.
        private static readonly IPEndPoint RelayRemoteEndpoint = new IPEndPoint(IPAddress.Loopback, 1);
        private UgsNetworkGameService _matchRelay;

        private async void StartProtectedRelayMatch(bool hosting, string code, string name, string team, string map,
            string expectedHost = null, int previousKills = 0, int previousDeaths = 0)
        {
            Disconnect();
            _protectedTryingResume = _protectedResumeUsed = expectedHost != null;
            _protectedResumeKills = previousKills;
            _protectedResumeDeaths = previousDeaths;
            RefreshSceneRefs();
            _sessionPool = MirageMatchPool.Protected;
            if (!hosting && (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 24))
            {
                ConnectionError("Cole o código Relay enviado por quem criou a sala EAC.");
                return;
            }
            _matchRelay = UgsNetworkGameService.GetMatchRelayService();
            if (_matchRelay == null)
            {
                ConnectionError("O serviço Unity Relay não está disponível nesta build.");
                return;
            }
            LocalPlayerName = string.IsNullOrWhiteSpace(name) ? (hosting ? "Host" : "Jogador") : Sanitize(name.Trim());
            if (LocalPlayerName.Length > 48) LocalPlayerName = LocalPlayerName.Substring(0, 48);
            LocalTeam = team == "T" ? "T" : "CT";
            CurrentMapId = string.IsNullOrWhiteSpace(map) ? "mirage" : Sanitize(map.Trim());
            LocalPeerId = hosting ? 1 : 0;
            if (hosting) ConfigureHostRoom();
            LocalOnlineKills = LocalOnlineDeaths = 0;
            IsConnecting = true;
            _running = true;
            Telemetry.Reset();
            int generation = _sessionGeneration;
            var relay = _matchRelay;
            relay.OnStatusChanged += SetStatus;
            relay.OnHostReady += OnRelayRoomReady;
            relay.OnClientJoined += OnRelayValidated;
            relay.OnConnectionFailed += OnRelayMatchFailed;
            relay.ProtectedGamePacket += ReceiveRelayMatchPacket;
            relay.ProtectedGuestSuspended += OnProtectedGuestSuspended;
            relay.ProtectedTransportInterrupted += OnProtectedTransportInterrupted;
            try
            {
                bool connected = hosting
                    ? await relay.StartHostInternalAsync(LocalPlayerName, LocalTeam, CurrentMapId)
                    : await relay.JoinByCodeInternalAsync(code.Trim(), LocalPlayerName, LocalTeam, expectedHost);
                if (generation == _sessionGeneration && !connected)
                    OnRelayMatchFailed("Não foi possível iniciar a sala protegida via Relay.");
            }
            catch (Exception)
            {
                if (generation == _sessionGeneration)
                    OnRelayMatchFailed("O Unity Relay interrompeu a conexão protegida.");
            }
        }

        private void OnRelayRoomReady(string code)
        {
            RoomCode = InviteCode = code;
            IsHost = true;
            IsConnecting = false;
            OnHostReady?.Invoke(code);
        }

        private void OnRelayValidated()
        {
            if (_matchRelay == null || !_matchRelay.IsJoined) return;
            RoomCode = _matchRelay.RoomCode;
            if (_matchRelay.IsHost) return; // The protected guest requests admission once validated.
            IsClient = true;
            _protectedHostIdentity = _matchRelay.VerifiedRelayProductUser;
            _hostEndPoint = RelayRemoteEndpoint;
            SendReliableToEndpoint(_hostEndPoint, "SYNC_CAPS|1");
            SendAdmissionHello();
        }

        private void ReceiveRelayMatchPacket(string text)
        {
            if (_matchRelay == null || !_matchRelay.IsJoined || text == null || text.Length > 4096) return;
            if (text.StartsWith("PING|", StringComparison.Ordinal))
            {
                TouchPeerHeartbeat(RelayRemoteEndpoint);
                SendRawUdp(RelayRemoteEndpoint, "PONG|" + text.Substring(5));
                return;
            }
            if (text.StartsWith("PONG|", StringComparison.Ordinal))
            {
                TouchPeerHeartbeat(RelayRemoteEndpoint);
                if (IsClient && long.TryParse(text.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out long sent))
                    Telemetry.RecordPongReceived(sent);
                return;
            }
            TouchPeerHeartbeat(RelayRemoteEndpoint);
            if (TryAdmitReservedProtectedGuest(text)) return;
            int count = _hostPeers.Count;
            try { ProcessPacket(RelayRemoteEndpoint, text); }
            catch (Exception)
            {
                double now = UnityEngine.Time.realtimeSinceStartupAsDouble;
                if (now - _lastProtectedRelayPacketWarnAt >= 1d)
                {
                    _lastProtectedRelayPacketWarnAt = now;
                    UnityEngine.Debug.LogWarning("[Online] Pacote da sala protegida descartado apos erro de processamento.");
                }
            }
            if (IsHost && _hostPeers.Count > count)
            {
                IsJoined = true;
                OnClientJoined?.Invoke();
            }
        }

        private bool AllowRelayMatchPacket(IPEndPoint sender, string[] parts, string cmd)
        {
            if (!sender.Equals(RelayRemoteEndpoint) || _matchRelay?.IsJoined != true) return false;
            if (cmd == "SYNC_CAPS") return !IsJoined && parts.Length == 2 && parts[1] == "1" && (IsHost || IsClient);
            if (!IsHost)
                return IsClient && (IsJoined ? cmd != "WELCOME" && !cmd.StartsWith("EAC_", StringComparison.Ordinal) :
                    cmd is "WELCOME" or "REJECT" or "ROOM_RULES" or "ROOM_OFFER" or "ROOM_SEAT");
            if (!IsJoined)
                return cmd == "HELLO" && (parts.Length == 4 || parts.Length == 6) &&
                    string.Equals(parts[1], RoomCode, StringComparison.OrdinalIgnoreCase) && parts[2].Length <= 48;
            switch (cmd)
            {
                case "UTIL_REQ":
                case "SMOKE_SHOT_REQ":
                    return _relayGameplayPeerCapable && GetPeerIdByEndpoint(sender) > 1;
                case "STATE":
                case "SHOOT":
                case "HIT":
                case "BOMB_DEFUSE_REQ":
                case "C4_HOLD":
                    return int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int claimed)
                        && claimed == GetPeerIdByEndpoint(sender);
                case "KILL":
                case "BOMB_PLANT_REQ":
                    return true;
                case "ROOM_PAUSE":
                case "ROOM_LOADED":
                case "ROOM_READY":
                case "ROOM_TEAM":
                case "ACTOR_POSE":
                case "SHOT_REQ":
                case "EQUIP_REQ":
                case "BUY_REQ":
                case "RELOAD_REQ":
                case "PING_CONTEXT_REQ":
                    return true;
                default:
                    return false;
            }
        }

        private void OnRelayMatchFailed(string reason)
        {
            if (_matchRelay == null) return;
            Disconnect();
            ConnectionError(reason);
        }

        private void CloseRelayMatch()
        {
            var relay = _matchRelay;
            _matchRelay = null;
            if (relay == null) return;
            relay.OnStatusChanged -= SetStatus;
            DetachOpenRelayListeners(relay);
            relay.OnHostReady -= OnRelayRoomReady;
            relay.OnClientJoined -= OnRelayValidated;
            relay.OnConnectionFailed -= OnRelayMatchFailed;
            relay.ProtectedGamePacket -= ReceiveRelayMatchPacket;
            relay.ProtectedGuestSuspended -= OnProtectedGuestSuspended;
            relay.ProtectedTransportInterrupted -= OnProtectedTransportInterrupted;
            relay.Disconnect();
        }
    }
}
