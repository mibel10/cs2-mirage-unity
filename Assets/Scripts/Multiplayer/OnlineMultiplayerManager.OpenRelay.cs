using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using CS2Prototype.Network.UGS.Core;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        // Logical endpoints for the match's existing peer API. No sockets bind here.
        private readonly Dictionary<ulong,IPEndPoint> _openClientEndpoints = new Dictionary<ulong,IPEndPoint>();
        private readonly Dictionary<IPEndPoint,ulong> _openEndpoints = new Dictionary<IPEndPoint,ulong>();
        private int _openEndpointPort = 2;
        private double _openHandshakeDeadline, _openRetryAt;
        private string _openRetryCode, _openRetryName, _openRetryTeam, _openRetryMap;

        private async void StartOpenRelayMatch(bool host,string code,string name,string team,string map,
            string publicRoom = null, MirageRoomDirectory.Seat roomSeat = null, OpenGuestTicket resume = null,
            CS2Prototype.Core.RoomRules rules = null, string previewHash = null)
        {
            Disconnect();
            _openPresentedTicket = resume;
            _customSeat = roomSeat;
            _pendingPublicRoom = publicRoom;
            RefreshSceneRefs();
            _sessionPool = MirageMatchPool.Open;
            var relay = UgsNetworkGameService.GetMatchRelayService();
            if (relay == null)
            {
                CloseCustomRoom();
                ConnectionError("Unity Relay indisponível nesta build.");
                return;
            }
            _matchRelay = relay;
            LocalPlayerName = string.IsNullOrWhiteSpace(name) ? (host ? "Host" : "Jogador") : Sanitize(name.Trim());
            if (LocalPlayerName.Length > 48) LocalPlayerName = LocalPlayerName.Substring(0,48);
            LocalTeam = team == "T" ? "T" : "CT";
            CurrentMapId = string.IsNullOrWhiteSpace(map) ? "mirage" : Sanitize(map.Trim());
            LocalPeerId = host ? 1 : 0;
            _previewHash = previewHash;
            if (host) ConfigureHostRoom(rules);
            LocalOnlineKills = LocalOnlineDeaths = 0;
            IsConnecting = true;
            _running = true;
            int generation = _sessionGeneration;
            RoomCode = code;
            InviteCode = host ? "" : OpenInvitePrefix + code;
            if (!host) _lastJoinedInviteCode = InviteCode;
            _openHandshakeDeadline = Time.realtimeSinceStartupAsDouble + 35;
            relay.OnStatusChanged += SetStatus;
            relay.OnHostReady += OnOpenRelayRoom;
            relay.OnConnectionFailed += OnOpenRelayFailed;
            relay.OpenMatchConnected += OnOpenRelayConnected;
            relay.OpenMatchDisconnected += OnOpenRelayDisconnected;
            relay.OpenMatchFrame += OnOpenRelayFrame;
            try
            {
                bool ok = host
                    ? await relay.StartHostInternalAsync(LocalPlayerName,LocalTeam,CurrentMapId,openBridge:true)
                    : await relay.JoinByCodeInternalAsync(code,LocalPlayerName,LocalTeam,openBridge:true);
                if (ok && !host && roomSeat != null && generation == _sessionGeneration)
                    await MirageRoomDirectory.BindAllocation(roomSeat, relay.MatchAllocationId);
                if (!ok && generation == _sessionGeneration)
                    OnOpenRelayFailed("Não foi possível iniciar a sala aberta no Unity Relay.");
            }
            catch (Exception)
            {
                if (generation == _sessionGeneration)
                    OnOpenRelayFailed("O Unity Relay interrompeu a conexão aberta.");
            }
        }

        private void OnOpenRelayRoom(string code)
        {
            string relayCode = code.Trim().ToUpperInvariant();
            string advertised = _pendingPublicRoom;
            _pendingPublicRoom = null;
            if (advertised != null)
            {
                PublishPublicRoom(advertised, relayCode);
                return;
            }
            FinishOpenRelayRoom(relayCode);
        }

        private void FinishOpenRelayRoom(string code)
        {
            RoomCode = code;
            InviteCode = OpenInvitePrefix + RoomCode;
            IsHost = IsJoined = true;
            IsConnecting = false;
            _openHandshakeDeadline = 0;
            OnHostReady?.Invoke(InviteCode);
        }

        private void OnOpenRelayConnected()
        {
            if (_matchRelay?.IsOpenMatchBridge != true) return;
            IPEndPoint host = OpenEndpoint(UgsNetworkGameService.OpenMatchServerId);
            if (host == null)
            {
                OnOpenRelayFailed("Falha ao iniciar a sessão aberta local.");
                return;
            }
            IsClient = true;
            _hostEndPoint = host;
            SendAdmissionHello();
        }

        private IPEndPoint OpenEndpoint(ulong id)
        {
            if (_openClientEndpoints.TryGetValue(id,out var endpoint)) return endpoint;
            if (_openEndpointPort > 65535) return null;
            endpoint=new IPEndPoint(IPAddress.Loopback,_openEndpointPort++);
            _openClientEndpoints.Add(id,endpoint);
            _openEndpoints.Add(endpoint,id);
            return endpoint;
        }

        private void OnOpenRelayFrame(ulong id,string packet)
        {
            if (_matchRelay?.IsOpenMatchBridge != true) return;
            IPEndPoint sender=OpenEndpoint(id);
            if (sender == null) return;
            if (packet.StartsWith("PING|", StringComparison.Ordinal))
            {
                if ((IsHost && GetPeerIdByEndpoint(sender)>0) || (IsClient && sender.Equals(_hostEndPoint)))
                    SendRawUdp(sender,"PONG|"+packet.Substring(5));
                return;
            }
            if (packet.StartsWith("PONG|",StringComparison.Ordinal))
            {
                if (IsClient && sender.Equals(_hostEndPoint) &&
                    long.TryParse(packet.Substring(5),NumberStyles.None,CultureInfo.InvariantCulture,out long probe))
                    Telemetry.RecordPongReceived(probe);
                return;
            }
            try { ProcessPacket(sender,packet); }
            catch (Exception)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (now - _lastOpenRelayPacketWarnAt >= 1d)
                {
                    _lastOpenRelayPacketWarnAt = now;
                    Debug.LogWarning("[Online] Pacote da sala aberta descartado apos erro de processamento.");
                }
            }
        }

        private bool AllowOpenRelayPacket(IPEndPoint sender,string[] p,string command)
        {
            if (_matchRelay?.IsOpenMatchBridge != true || !_openEndpoints.ContainsKey(sender)) return false;
            if (IsClient && sender.Equals(_hostEndPoint))
                return IsJoined ? command != "WELCOME" && command != "SYNC_CAPS" :
                    command == "WELCOME" || command == "REJECT" || command == "ROOM_RULES" || command == "ROOM_OFFER" || command == "ROOM_SEAT";
            if (!IsHost) return false;
            int peer=GetPeerIdByEndpoint(sender);
            if (peer <= 0)
                return command == "HELLO" &&
                    p.Length == 8 && p[4] == OpenTicketCapability &&
                     (p[5].Length == 0 || IsOpenTicket(p[5])) && p[2].Length <= 48;
            if (IsRoomClientCommand(command)) return true;
            if (command == "STATE" || command == "SHOOT" || command == "HIT" || command == "BOMB_DEFUSE_REQ" || command == "C4_HOLD")
                return int.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out int claimed) && claimed == peer;
            return command == "BOMB_PLANT_REQ" || command == "UTIL_REQ" || command == "SMOKE_SHOT_REQ";
        }

        private void OnOpenRelayDisconnected(ulong id,bool host)
        {
            if (!host)
            {
                if (IsJoined) ScheduleOpenRelayRetry("O anfitrião saiu ou a conexão Relay caiu.");
                else OnOpenRelayFailed("O Unity Relay desconectou antes de entrar na sala.");
                return;
            }
            if (!_openClientEndpoints.TryGetValue(id,out var endpoint)) return;
            _openClientEndpoints.Remove(id);
            _openEndpoints.Remove(endpoint);
            int peer=GetPeerIdByEndpoint(endpoint);
            if (peer <= 0) return;
            PeerInfo info;
            lock (_netLock)
            {
                _hostPeers.TryGetValue(peer, out info);
                _hostPeers.Remove(peer);
                _endpointToPeerId.Remove(endpoint.ToString());
            }
            if (info != null && ReserveOpenPeer(info))
                SetRoomPeerConnected(peer, false);
            else
            {
                SetRoomPeerConnected(peer, false, remove: true);
                HandleLeaveLocal(peer);
                BroadcastReliableFromHost($"LEAVE|{peer}");
            }
        }

        private void OnOpenRelayFailed(string reason)
        {
            if (_matchRelay == null) return;
            if (_reconnectAttempts > 0 && !IsHost)
            {
                ScheduleOpenRelayRetry(reason);
                return;
            }
            Disconnect();
            ConnectionError(reason);
        }

        private void ScheduleOpenRelayRetry(string reason)
        {
            bool valid=TryParseInviteCode(_lastJoinedInviteCode,out _,out var code);
            string player=LocalPlayerName,team=LocalTeam;
            string map = string.IsNullOrWhiteSpace(CurrentMapId) ? "mirage" : CurrentMapId;
            OpenGuestTicket resume = _openPresentedTicket ?? _openGuestTicket;
            if (resume != null && _openPresentedTicket == null)
            {
                resume.Kills = LocalOnlineKills;
                resume.Deaths = LocalOnlineDeaths;
            }
            Disconnect();
            if (!valid || _reconnectAttempts >= 3)
            {
                _reconnectAttempts=0;
                ConnectionError(reason);
                return;
            }
            _reconnectAttempts++;
            _openRetryTicket = resume;
            _openRetryCode=code;
            _openRetryName=player;
            _openRetryTeam=team;
            _openRetryMap=map;
            _openRetryAt=Time.realtimeSinceStartupAsDouble+1.5d;
            IsConnecting=true;
            SetStatus($"Reconectando ao mesmo convite Relay ({_reconnectAttempts}/3)...");
        }

        private void TickOpenRelayBridge()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            TickOpenReservations(now);
            if (_openRetryCode != null && now >= _openRetryAt)
            {
                string code=_openRetryCode,name=_openRetryName,team=_openRetryTeam,map=string.IsNullOrWhiteSpace(_openRetryMap)?"mirage":_openRetryMap;
                _openRetryCode=null;
                StartOpenRelayMatch(false,code,name,team,map,resume:_openRetryTicket);
            }
            else if (_openHandshakeDeadline>0 && now >= _openHandshakeDeadline)
            {
            _openHandshakeDeadline=0;
                OnOpenRelayFailed("A sala aberta não respondeu. Confira o convite AB-XXXXXX.");
            }
        }

        private void CompleteOpenRelayJoin() => _openHandshakeDeadline=0;

        private void CloseOpenRelayBridge()
        {
            ClearOpenReservations();
            _openRetryCode=_openRetryName=_openRetryTeam=null;
            _openHandshakeDeadline=_openRetryAt=0;
            _openClientEndpoints.Clear();
            _openEndpoints.Clear();
            _openEndpointPort=2;
        }

        private void DetachOpenRelayListeners(UgsNetworkGameService relay)
        {
            relay.OnHostReady -= OnOpenRelayRoom;
            relay.OnConnectionFailed -= OnOpenRelayFailed;
            relay.OpenMatchConnected -= OnOpenRelayConnected;
            relay.OpenMatchDisconnected -= OnOpenRelayDisconnected;
            relay.OpenMatchFrame -= OnOpenRelayFrame;
        }
    }
}
