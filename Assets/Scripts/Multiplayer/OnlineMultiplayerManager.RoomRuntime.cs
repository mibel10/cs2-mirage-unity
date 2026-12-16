using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using CS2Prototype.Core;
using CS2Prototype.Network.UGS.Security;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private RoomRules _roomRules;
        private string _roomSession, _previewHash, _pendingOfferName, _pendingOfferTeam, _pendingOfferTicket;
        private int _rulesRevision, _matchRevision, _localCommand;
        private bool _roomGameplayReady, _roomOfferPending;
        private double _nextRoomSnapshot, _nextLocalPose;
        private RoomMatchSnapshot _roomMatch;
        private GameManager _roomGame;
        private readonly Dictionary<int, RoomAuthorityActor> _roomActors = new Dictionary<int, RoomAuthorityActor>();
        // IDs crescem durante a sala; não recrie um ator removido por um snapshot fora de ordem.
        private readonly HashSet<int> _roomDeparted = new HashSet<int>();
        private readonly Dictionary<int, RoomActorSnapshot> _roomViews = new Dictionary<int, RoomActorSnapshot>();
        private readonly Dictionary<string, double> _offerTimes = new Dictionary<string, double>();
        private readonly NetworkRateLimiter _roomRate = new NetworkRateLimiter();

        public bool HasRoomRuntime => _roomRules != null;
        public bool RoomGameplayReady => _roomGameplayReady;
        public bool HasRoomOffer => _roomOfferPending;
        public bool RoomSettingsEditable => IsHost && (_roomMatch == null ||
            _roomMatch.phase == RoomMatchPhase.Lobby || _roomMatch.phase == RoomMatchPhase.MatchOver);
        public RoomRules CurrentRoomRules => _roomRules?.Copy();
        public RoomMatchSnapshot CurrentRoomMatch => _roomMatch?.Copy();
        public string RoomSessionId => _roomSession;
        public event Action RoomChanged;
        public event Action RoomOfferReceived;
        public event Action<RoomMatchSnapshot> HostConfirmedMatch;
        public IReadOnlyList<RoomActorSnapshot> RoomPlayers
        {
            get
            {
                var result = new List<RoomActorSnapshot>(_roomViews.Count);
                foreach (var view in _roomViews.Values) result.Add(view.Copy());
                result.Sort((a, b) => a.peer.CompareTo(b.peer));
                return result.AsReadOnly();
            }
        }

        private GameManager RoomGame => _roomGame != null ? _roomGame : (_roomGame = FindFirstObjectByType<GameManager>());
        private int TransportCapacity => _sessionPool == MirageMatchPool.Protected && _matchRelay != null ? 2 : 10;

        private void ConfigureHostRoom(RoomRules requested = null)
        {
            requested ??= RoomRules.ForPreset(RoomPreset.Competitive, CurrentMapId,
                _sessionPool == MirageMatchPool.Protected && !IsDedicatedServer);
            if (!RoomRules.TryValidate(requested, TransportCapacity, out _roomRules, out _))
                throw new InvalidOperationException("Regras de sala incompatíveis com o transporte.");
            _roomSession = Guid.NewGuid().ToString("N");
            _rulesRevision = 1;
            _roomRate.SetRule("pose", NetworkRateLimitRule.PerWindow(80, 1));
            _roomRate.SetRule("request", NetworkRateLimitRule.PerWindow(12, 1));
            _roomRate.SetRule("shot", NetworkRateLimitRule.PerWindow(35, 1));
            _roomRate.SetRule("c4hold", NetworkRateLimitRule.PerWindow(20, 1));
            _roomRate.SetRule("hello", NetworkRateLimitRule.PerWindow(6, 1));
            _roomRate.SetRule("util", NetworkRateLimitRule.PerWindow(8, 1));
            _roomMatch = new RoomMatchSnapshot { session = _roomSession, map = CurrentMapId,
                rulesHash = _roomRules.Fingerprint(), rulesRevision = 1, phase = RoomMatchPhase.Lobby };
            if (!IsDedicatedServer) AddRoomActor(LocalPeerId, LocalPlayerName, LocalTeam, null);
        }

        private void ResetRoomRuntime()
        {
            if (_roomGame != null) _roomGame.EndCustomRoomMatch();
            _roomRules = null; _roomMatch = null; _roomSession = null; _previewHash = null;
            _pendingOfferName = _pendingOfferTeam = _pendingOfferTicket = null;
            _roomGameplayReady = _roomOfferPending = false;
            _rulesRevision = _matchRevision = _localCommand = 0;
            _nextRoomSnapshot = _nextLocalPose = 0;
            _roomActors.Clear(); _roomViews.Clear(); _roomDeparted.Clear(); _offerTimes.Clear();
            _roomRate.ResetAll();
            ResetRoomAuthority(); ClearContextPings();
            RoomChanged?.Invoke();
        }

        internal static string RoomEncode<T>(T data) => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data)));
        internal static T RoomDecode<T>(string text, int limit = 3800) where T : class
        {
            if (string.IsNullOrEmpty(text) || text.Length > limit) return null;
            try { return JsonUtility.FromJson<T>(new UTF8Encoding(false, true).GetString(Convert.FromBase64String(text))); }
            catch (Exception) { return null; }
        }

        private bool RoomMapAvailable(string map)
        {
            if (!RoomRules.ValidMapId(map) || RoomGame?.maps == null) return false;
            foreach (var item in RoomGame.maps) if (item != null && item.mapId == map) return true;
            return false;
        }

        public bool TryUpdateRoomRules(RoomRules requested, out string error)
        {
            error = "Somente o anfitrião pode mudar regras, antes ou após a partida.";
            if (!RoomSettingsEditable) return false;
            if (!RoomRules.TryValidate(requested, TransportCapacity, out var valid, out error)) return false;
            if (valid.map != CurrentMapId || !RoomMapAvailable(valid.map))
            { error = "O mapa é fixo nesta sala. Crie outra sala para trocar o mapa."; return false; }
            foreach (var actor in _roomActors.Values)
                if (actor.State.slot >= valid.teamSize) { error = "Remova/realoque participantes antes de reduzir as equipes."; return false; }
            _roomRules = valid; ++_rulesRevision;
            foreach (var actor in _roomActors.Values) { actor.State.ready = false; PublishActor(actor); }
            _roomMatch.phase = RoomMatchPhase.Lobby;
            _roomMatch.rulesHash = valid.Fingerprint(); _roomMatch.rulesRevision = _rulesRevision;
            BroadcastRoomRules(); PublishRoomMatch(_roomMatch);
            RoomGame?.ResetCustomRoomLobby();
            error = null; return true;
        }

        private string RulesPacket => $"ROOM_RULES|{RoomRules.Protocol}|{_roomSession}|{_rulesRevision}|{RoomEncode(_roomRules)}";
        private void BroadcastRoomRules()
        {
            BroadcastReliableFromHost(RulesPacket);
            RoomGame?.ApplyCustomRoomRules(_roomRules);
            RoomChanged?.Invoke();
        }

        private bool OfferOrValidateJoin(IPEndPoint sender, string name, string team, string ticket, string hash)
        {
            if (_roomRules == null || name.Length > 48) return false;
            if (hash == _roomRules.Fingerprint()) return true;
            string key = sender.ToString(); double now = Time.realtimeSinceStartupAsDouble;
            if (_offerTimes.TryGetValue(key, out double next) && now < next) return false;
            if (_offerTimes.Count >= 32 && !_offerTimes.ContainsKey(key)) return false;
            _offerTimes[key] = now + 2;
            SendReliableToEndpoint(sender, RulesPacket);
            SendReliableToEndpoint(sender, $"ROOM_OFFER|{RoomRules.Protocol}|{_roomRules.Fingerprint()}");
            return false;
        }

        public void AcceptRoomOffer()
        {
            if (!_roomOfferPending || _roomRules == null || _hostEndPoint == null) return;
            _roomOfferPending = false; _previewHash = _roomRules.Fingerprint();
            SendAdmissionHello();
        }

        private void SendAdmissionHello()
        {
            if (_hostEndPoint == null) return;
            if (_sessionPool == MirageMatchPool.Open)
                SendReliableToEndpoint(_hostEndPoint, $"HELLO|{RoomCode}|{LocalPlayerName}|{LocalTeam}|{OpenTicketCapability}|{_openPresentedTicket?.Value ?? ""}|{RoomRules.Protocol}|{_previewHash ?? ""}");
            else if (_matchRelay != null)
                SendReliableToEndpoint(_hostEndPoint, $"HELLO|{RoomCode}|{LocalPlayerName}|{LocalTeam}|{RoomRules.Protocol}|{_previewHash ?? ""}");
        }

        public void NotifyRoomGameplayReady()
        {
            if (_roomRules == null || !IsOnlineActive || _roomGameplayReady) return;
            _roomGameplayReady = true;
            RoomGame?.BeginCustomRoomMatch(this);
            if (IsHost)
            {
                if (_roomActors.TryGetValue(LocalPeerId, out var local))
                { local.State.loaded = true; local.State.ready = !_roomRules.requireReady; PublishActor(local); }
            }
            else SendReliableToEndpoint(_hostEndPoint, $"ROOM_LOADED|{RoomRules.Protocol}|{_roomSession}");
            // Initial events received during loading were retained, never used as one-shot truth.
            if (_roomMatch != null) RoomGame?.ApplyCustomRoomSnapshot(_roomMatch);
            DeliverReview();
            foreach (var actor in _roomViews.Values) RoomGame?.ApplyCustomRoomActor(actor);
            RoomChanged?.Invoke();
        }

        public void SetRoomReady(bool ready)
        {
            if (!_roomGameplayReady) return;
            if (IsHost) SetActorReady(LocalPeerId, ready);
            else SendReliableToEndpoint(_hostEndPoint, $"ROOM_READY|{_rulesRevision}|{(ready ? 1 : 0)}");
        }

        public bool RequestRoomTeam(string team)
        {
            if (team != "CT" && team != "T") return false;
            if (IsHost) return MoveRoomActor(LocalPeerId, team);
            if (!IsJoined) return false;
            SendReliableToEndpoint(_hostEndPoint, $"ROOM_TEAM|{_rulesRevision}|{team}"); return true;
        }

        private void SetActorReady(int peer, bool ready)
        {
            if (!RoomSettingsEditable || !_roomActors.TryGetValue(peer, out var actor) || !actor.State.loaded) return;
            actor.State.ready = ready; PublishActor(actor);
        }

        private bool MoveRoomActor(int peer, string team)
        {
            if (!RoomSettingsEditable || !_roomActors.TryGetValue(peer, out var actor)) return false;
            int slot = FreeTeamSlot(team, peer);
            if (slot < 0) return false;
            actor.State.team = team; actor.State.slot = slot; actor.State.ready = false;
            if (peer == LocalPeerId) LocalTeam = team;
            if (_hostPeers.TryGetValue(peer, out var info)) info.team = team;
            PublishActor(actor); return true;
        }

        private int FreeTeamSlot(string team, int except = -1)
        {
            for (int slot = 0; slot < _roomRules.teamSize; slot++)
            {
                bool used = false;
                foreach (var actor in _roomActors.Values)
                    if (actor.State.peer != except && actor.State.team == team && actor.State.slot == slot) { used = true; break; }
                if (!used) return slot;
            }
            return -1;
        }

        private RoomAuthorityActor AddRoomActor(int peer, string name, string team, RoomAuthorityActor reserved)
        {
            if (reserved != null)
            {
                reserved.State.connected = true; reserved.State.loaded = false;
                // Nova época de sessão autenticada (resume protegido/open): o cliente zerou os
                // contadores locais no Disconnect; re-baselinar os do ator reservado no host.
                reserved.LastPoseSequence = reserved.LastShot = reserved.LastCommand = 0;
                reserved.NextShot = reserved.EquipEnds = reserved.ReloadEnds = 0;
                _pingSequences.Remove(peer); _pingCadence.Remove(peer);
                _roomRate.ResetPeer(peer.ToString(CultureInfo.InvariantCulture));
                _roomActors[peer] = reserved; return reserved;
            }
            int slot = FreeTeamSlot(team);
            if (slot < 0) { team = team == "T" ? "CT" : "T"; slot = FreeTeamSlot(team); }
            if (slot < 0) return null;
            var actor = new RoomAuthorityActor();
            actor.State.peer = peer; actor.State.name = Sanitize(name); actor.State.team = team; actor.State.slot = slot;
            actor.State.connected = true; actor.State.money = _roomRules.startingMoney;
            actor.State.weapon = 0;
            _roomActors[peer] = actor;
            return actor;
        }

        internal void SetRoomPeerConnected(int peer, bool connected, bool remove = false)
        {
            if (!IsHost || !_roomActors.TryGetValue(peer, out var actor)) return;
            if (remove)
            {
                _roomActors.Remove(peer);
                _roomRate.ResetPeer(peer.ToString(CultureInfo.InvariantCulture));
                ForgetRoomPeer(peer);
                BroadcastReliableFromHost("ROOM_DEPARTED|" + _roomSession + "|" + peer.ToString(CultureInfo.InvariantCulture));
                return;
            }
            actor.State.connected = connected; actor.State.loaded = connected && actor.State.loaded;
            actor.State.ready = false;
            PublishActor(actor);
        }

        private void ForgetRoomPeer(int peer)
        {
            if (!_roomDeparted.Add(peer)) return;
            _roomViews.Remove(peer);
            HandleLeaveLocal(peer);
            RoomChanged?.Invoke();
        }

        public bool TryStartRoomMatch(out string error)
        {
            error = "Aguarde jogadores carregados e prontos em ambos os times.";
            if (!RoomSettingsEditable || RoomGame == null || !_roomGameplayReady) return false;
            bool ct = false, t = false;
            foreach (var actor in _roomActors.Values)
            {
                var s = actor.State;
                if (!s.connected) continue;
                if (!s.loaded || (_roomRules.requireReady && !s.ready)) return false;
                if (s.team == "CT") ct = true; else t = true;
            }
            if (!ct || !t) return false;
            RoomGame.StartCustomRoomCompetition(); error = null; return true;
        }

        public bool KickRoomPeer(int peer)
        {
            if (!IsHost || peer == LocalPeerId || !_hostPeers.TryGetValue(peer, out var info)) return false;
            if (_matchRelay != null && _sessionPool == MirageMatchPool.Protected)
            {
                // O relay protegido é 1:1 e não tem disconnect por peer neste escopo; encerrar
                // o transporte derrubaria a sessão do próprio host. Recusar sem derrubar o host.
                SetStatus("A sala protegida não permite expulsar neste transporte; expulsão recusada.");
                return false;
            }
            SendReliableToEndpoint(info.endPoint, "REJECT|Você foi removido desta sala pelo anfitrião.");
            if (_matchRelay != null && _openEndpoints.TryGetValue(info.endPoint, out ulong id))
            {
                _openLiveTickets.Remove(peer); // Expulsão é definitiva, não uma reserva de reconexão.
                _matchRelay.DisconnectOpenMatchPeer(id);
            }
            else if (_protectedPeers.TryGetValue(info.endPoint.ToString(), out var protectedPeer))
            { RejectProtectedPeer(protectedPeer); CloseProtectedPeerTransport(info.endPoint); }
            SetRoomPeerConnected(peer, false, true);
            return true;
        }

        internal void PublishActor(RoomAuthorityActor actor, bool reliable = true)
        {
            ++actor.State.revision; actor.CopyAmmo();
            ReceiveRoomActor(actor.State.Copy());
            string packet = "ROOM_ACTOR|" + _roomSession + "|" + RoomEncode(actor.State);
            if (reliable) BroadcastReliableFromHost(packet); else BroadcastUnreliableFromHost(packet);
        }

        private void ReceiveRoomActor(RoomActorSnapshot value)
        {
            if (value == null || _roomDeparted.Contains(value.peer) || !value.IsValid(_roomRules)) return;
            if (_roomViews.TryGetValue(value.peer, out var old) && value.revision <= old.revision) return;
            if (_roomViews.Count >= 10 && !_roomViews.ContainsKey(value.peer)) return;
            _roomViews[value.peer] = value.Copy();
            if (value.peer == LocalPeerId)
            { LocalTeam = value.team; LocalOnlineKills = value.kills; LocalOnlineDeaths = value.deaths; }
            else
            {
                if (!RemotePlayers.TryGetValue(value.peer, out var avatar) || avatar == null)
                    RemotePlayers[value.peer] = avatar = RemotePlayerAvatar.Spawn(value.peer, value.name, value.team, value.position);
                avatar.team = value.team; avatar.playerName = value.name;
                avatar.ApplyNetworkState(value.position, value.yaw, value.crouched, value.health, value.Alive, value.kills, value.deaths);
                avatar.gameObject.SetActive(value.connected);
            }
            if (_roomGameplayReady) RoomGame?.ApplyCustomRoomActor(value);
            if (value.peer == LocalPeerId) TryFinishOpenRoomResume();
            RoomChanged?.Invoke();
        }

        internal void PublishRoomMatch(RoomMatchSnapshot snapshot)
        {
            if (!IsHost || snapshot == null) return;
            snapshot.revision = ++_matchRevision; snapshot.session = _roomSession;
            snapshot.map = CurrentMapId; snapshot.rulesHash = _roomRules.Fingerprint(); snapshot.rulesRevision = _rulesRevision;
            _roomMatch = snapshot.Copy();
            BroadcastReliableFromHost("ROOM_MATCH|" + RoomEncode(snapshot));
            HostConfirmedMatch?.Invoke(snapshot.Copy()); RoomChanged?.Invoke();
        }

        private void SendRoomSnapshot(IPEndPoint endpoint)
        {
            SendReliableToEndpoint(endpoint, RulesPacket);
            foreach (var actor in _roomActors.Values)
                SendReliableToEndpoint(endpoint, "ROOM_ACTOR|" + _roomSession + "|" + RoomEncode(actor.State));
            if (_roomMatch != null) SendReliableToEndpoint(endpoint, "ROOM_MATCH|" + RoomEncode(_roomMatch));
            RoomGame?.SendCustomRoomObjective();
        }

        internal void RequestRoomPause()
        {
            if (!_roomGameplayReady || _roomMatch == null) return;
            if (IsHost)
            {
                if (_roomActors.TryGetValue(LocalPeerId, out var actor)) RoomGame?.RequestTactical(actor.State.team);
            }
            else if (_hostEndPoint != null)
                SendReliableToEndpoint(_hostEndPoint, $"ROOM_PAUSE|{_roomSession}|{_roomMatch.round}|{_rulesRevision}");
        }

        private bool ReadRoomRuntimePacket(IPEndPoint sender, string[] p, string command)
        {
            if (!command.StartsWith("ROOM_", StringComparison.Ordinal)) return false;
            bool server = IsClient && sender.Equals(_hostEndPoint);
            if (server)
            {
                if (command == "ROOM_RULES" && p.Length == 5 && p[1] == RoomRules.Protocol.ToString(CultureInfo.InvariantCulture) &&
                    Guid.TryParseExact(p[2], "N", out _) && Int(p, 3, 1, int.MaxValue, out int revision) &&
                    RoomRules.TryValidate(RoomDecode<RoomRules>(p[4]), TransportCapacity, out var rules, out _) && RoomMapAvailable(rules.map))
                {
                    if (_roomSession != null && _roomSession != p[2] || revision < _rulesRevision) return true;
                    _roomSession = p[2]; _roomRules = rules; _rulesRevision = revision; CurrentMapId = rules.map;
                    if (_roomGameplayReady) RoomGame?.ApplyCustomRoomRules(rules);
                    else if (_openRoundSyncDeadline > 0 && RoomGame != null) NotifyRoomGameplayReady();
                    RoomChanged?.Invoke();
                }
                else if (command == "ROOM_OFFER" && p.Length == 3 && _roomRules != null && p[2] == _roomRules.Fingerprint())
                { _roomOfferPending = true; SetStatus("Confira as regras e confirme a entrada."); RoomOfferReceived?.Invoke(); }
                else if (command == "ROOM_DEPARTED" && p.Length == 3 && _roomSession != null && p[1] == _roomSession &&
                    Int(p, 2, 2, int.MaxValue, out int departed) && departed != LocalPeerId)
                    ForgetRoomPeer(departed);
                else if (command == "ROOM_ACTOR" && p.Length == 3 && p[1] == _roomSession)
                    ReceiveRoomActor(RoomDecode<RoomActorSnapshot>(p[2]));
                else if (command == "ROOM_MATCH" && p.Length == 2)
                {
                    var state = RoomDecode<RoomMatchSnapshot>(p[1]);
                    if (!ValidRoomSnapshot(state) || _roomMatch != null && state.revision <= _roomMatch.revision) return true;
                    _roomMatch = state; if (_roomGameplayReady) RoomGame?.ApplyCustomRoomSnapshot(state);
                    DeliverReview();
                    TryFinishOpenRoomResume(); FinishProtectedResumeSync();
                    HostConfirmedMatch?.Invoke(state.Copy()); RoomChanged?.Invoke();
                }
                else if (command == "ROOM_SEAT" && p.Length == 3 && (p[1] == "CT" || p[1] == "T")) LocalTeam = p[1];
                return true;
            }
            int peer = GetPeerIdByEndpoint(sender);
            if (!IsHost || peer <= 0 || !_roomActors.TryGetValue(peer, out var actor) ||
                !_roomRate.TryConsume(peer.ToString(CultureInfo.InvariantCulture), "request").Allowed) return true;
            if (command == "ROOM_PAUSE" && p.Length == 4 && p[1] == _roomSession && actor.State.loaded &&
                actor.State.connected && _roomMatch != null && Int(p, 2, _roomMatch.round, _roomMatch.round, out _) &&
                Int(p, 3, _rulesRevision, _rulesRevision, out _)) RoomGame?.RequestTactical(actor.State.team);
            else if (command == "ROOM_LOADED" && p.Length == 3 && p[1] == RoomRules.Protocol.ToString(CultureInfo.InvariantCulture) && p[2] == _roomSession)
            {
                // Idempotente: replay após loaded não republica nem reenvia snapshot.
                if (!actor.State.loaded)
                {
                    actor.State.loaded = true; actor.State.ready = !_roomRules.requireReady;
                    // A fresh entrant into a live round waits dead; a reserved actor keeps its host ledger.
                    if (actor.State.round == 0 && _roomMatch.round > 0) actor.State.health = 0;
                    PublishActor(actor); SendRoomSnapshot(sender);
                }
            }
            else if (p.Length == 3 && Int(p, 1, _rulesRevision, _rulesRevision, out _))
            {
                if (command == "ROOM_READY" && (p[2] == "0" || p[2] == "1")) SetActorReady(peer, p[2] == "1");
                if (command == "ROOM_TEAM" && (p[2] == "CT" || p[2] == "T")) MoveRoomActor(peer, p[2]);
            }
            return true;
        }

        private bool ValidRoomSnapshot(RoomMatchSnapshot s) => s != null && _roomRules != null && s.session == _roomSession &&
            s.map == CurrentMapId && s.rulesRevision == _rulesRevision && s.rulesHash == _roomRules.Fingerprint() &&
            Enum.IsDefined(typeof(RoomMatchPhase), s.phase) && s.round >= 0 && s.round <= 10000 && s.ctScore >= 0 && s.tScore >= 0 &&
            BombInteractionRules.Finite(s.bombPosition) && ValidSeconds(s.roundRemaining, 600) && ValidSeconds(s.freezeRemaining, 30) &&
            ValidSeconds(s.buyRemaining, 120) && ValidSeconds(s.bombRemaining, 60) && ValidSeconds(s.postRemaining, 10) &&
            ValidSeconds(s.liftHeight, MatchExtras.Top) && ValidSeconds(s.pauseRemaining, MatchExtras.PauseSeconds) &&
            s.pausesUsed >= 0 && s.pausesUsed <= 3 && (string.IsNullOrEmpty(s.pauseTeam) || s.pauseTeam == "CT" || s.pauseTeam == "T") &&
            ValidSeconds(s.defuseProgress, 1) && (s.bombSite == "A" || s.bombSite == "B");
        private static bool ValidSeconds(float value, float cap) => float.IsFinite(value) && value >= 0 && value <= cap;

        private void TickRoomRuntime()
        {
            if (_roomRules == null) return;
            if (_roomGameplayReady && RoomGame != null) RoomGame.TickCustomRoomMatch(Time.deltaTime);
            TickRoomLocalInput(); TickContextPings();
            if (!IsHost) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (_roomGameplayReady && _roomMatch.phase == RoomMatchPhase.Lobby) TryStartRoomMatch(out _);
            if (now < _nextRoomSnapshot) return;
            _nextRoomSnapshot = now + 1;
            foreach (var actor in _roomActors.Values) PublishActor(actor);
            RoomGame?.PublishCustomRoomSnapshot();
        }
    }
}
