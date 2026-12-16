using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Player;
using CS2Prototype.Weapons;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private readonly List<MatchReviewEvent> journal = new List<MatchReviewEvent>();
        private float journalSeconds;
        private bool journalTruncated;
        internal void AdvanceJournal(float dt) => journalSeconds += dt;
        internal void JournalEvent(int round, MatchReviewEventKind kind, string detail)
        {
            if (kind == MatchReviewEventKind.RoundObserved) journalSeconds = 0;
            if (journal.Count < MatchReviewRecord.MaxEvents)
                journal.Add(new MatchReviewEvent { round = round, kind = kind, seconds = journalSeconds,
                    detail = MatchReviewText.Plain(detail) });
            else journalTruncated = true;
        }

        internal bool HasRemoteRider(Vector3 center, Vector3 half)
        {
            foreach (var actor in _roomActors.Values)
            {
                if (!actor.State.Alive || actor.State.peer == LocalPeerId) continue;
                Vector3 offset = actor.State.position + Vector3.up * .8f - center;
                if (Mathf.Abs(offset.x) < half.x && Mathf.Abs(offset.z) < half.z &&
                    Mathf.Abs(offset.y) < half.y + .5f) return true;
            }
            return false;
        }

        internal void RecordFlash(int round, int id, int source, int target)
        {
            if (IsHost && _roomMatch?.round == round && _roomActors.TryGetValue(source, out var owner) &&
                _roomActors.TryGetValue(target, out var victim))
                owner.Utilities.Flash(round, id, target, owner.State.team != victim.State.team);
        }

        private int _localShotSequence, _localPoseSequence, _combatEvent, _lastCombatReceipt;
        private bool _reloadRequested;
        private double _equipRequestAt;
        private readonly RaycastHit[] _authorityHits = new RaycastHit[64];
        public event Action<RoomConfirmedCombat> HostConfirmedCombat;
        public event Action<MatchReviewHostFinal> HostReviewFinalReceived;

        // ---- Friend/custom-room spectator (126) ----
        // Host-side seat registry. A spectator is removed from _roomActors (below), so it
        // holds no CT/T slot, is never spawned/counted/carried and cannot ready-block the
        // match. The snapshot wire format (RoomActorSnapshot) is unchanged: the spectator
        // actor is published once with health 0 and then leaves the host ledger.
        private sealed class SpectatorSeatInfo
        {
            internal string Team = "CT";
            internal float Delay;
            internal bool AllowAny;
        }

        private readonly Dictionary<int, SpectatorSeatInfo> _roomSpectators = new Dictionary<int, SpectatorSeatInfo>();
        private bool _localSpectator;
        private string _localSpectatorTeam = "CT";
        private float _localSpectatorDelay;
        private bool _localSpectatorAllowAny;
        // Pending (unconfirmed) spectator intent. Set before joining (JoinCustomRoomAsSpectator /
        // JoinByCodeAsSpectator), survives the Disconnect inside StartOpenRelayMatch, expires in 90s.
        private bool _pendingSpectatorJoin;
        private string _pendingSpectatorTeam = "CT";
        private float _pendingSpectatorDelay;
        private double _pendingSpectatorExpiresAt;
        private bool _spectateReqSent;
        private double _lastSpectateReqAt;
        private SpectatorController _spectatorController;

        /// <summary>Raised on the local client when the host confirms spectator&lt;-&gt;player, and on the host when a seat changes.</summary>
        public event Action SpectatorStateChanged;

        /// <summary>Local player is a confirmed spectator, or expressed spectator intent that is still pending.</summary>
        public bool IsLocalRoomSpectator => _localSpectator || IsPendingSpectatorIntentActive();

        public bool IsRoomSpectator(int peer) => peer > 0 && _roomSpectators.ContainsKey(peer);

        public IReadOnlyList<int> RoomSpectatorPeers
        {
            get
            {
                var peers = new List<int>(_roomSpectators.Keys);
                peers.Sort();
                return peers.AsReadOnly();
            }
        }

        /// <summary>Presentation delay currently applied (confirmed) or requested (pending), in seconds.</summary>
        public float LocalSpectatorDelaySeconds => _localSpectator ? _localSpectatorDelay : _pendingSpectatorDelay;

        public static float ClampSpectatorDelay(float seconds) =>
            float.IsFinite(seconds) ? Mathf.Clamp(seconds, 0f, SpectatorController.MaxPresentationDelaySeconds) : 0f;

        /// <summary>
        /// Client-only: ask the host for spectator mode (or, with <paramref name="spectate"/> false,
        /// ask to be promoted back to player). The host decides; nothing is applied locally until
        /// SPECTATE_STATE confirms it. The host can never spectate its own room.
        /// </summary>
        public bool RequestSpectatorMode(bool spectate, string preferredTeam = "CT", float delaySeconds = 0f)
        {
            if (IsHost || IsDedicatedServer)
            {
                Debug.LogWarning("[OnlineMultiplayerManager] O anfitrião não pode entrar como espectador na própria sala.");
                return false;
            }
            if (spectate && MirageMatchPoolSelection.Current == MirageMatchPool.Protected && _matchRelay != null)
            {
                // The protected Relay pool is 1v1 (TransportCapacity 2) and its packet allowlist
                // (ProtectedRelay.cs, out of scope) drops SPECTATE_REQ, so a request would only
                // freeze local pose sends for 90s with no confirmation. Fail closed here instead.
                // The dedicated-TLS protected path (_matchRelay == null) can still confirm.
                Debug.LogWarning("[OnlineMultiplayerManager] Espectador indisponível na sala protegida 1v1 via Relay.");
                return false;
            }
            if (!spectate)
            {
                _pendingSpectatorJoin = false;
                _pendingSpectatorTeam = "PLAYER";
                _pendingSpectatorDelay = 0f;
                _pendingSpectatorExpiresAt = Time.realtimeSinceStartupAsDouble + 90d;
                _spectateReqSent = false;
                TrySendSpectateRequest();
                return true;
            }
            _pendingSpectatorJoin = true;
            _pendingSpectatorTeam = preferredTeam == "T" || preferredTeam == "ANY" ? preferredTeam : "CT";
            _pendingSpectatorDelay = ClampSpectatorDelay(delaySeconds);
            _pendingSpectatorExpiresAt = Time.realtimeSinceStartupAsDouble + 90d;
            _spectateReqSent = false;
            TrySendSpectateRequest();
            return true;
        }

        /// <summary>Sets the local presentation delay (0..30s); applied to the live spectator camera when active.</summary>
        public float SetLocalSpectatorDelay(float seconds)
        {
            float clamped = ClampSpectatorDelay(seconds);
            _pendingSpectatorDelay = clamped;
            if (_localSpectator)
            {
                _localSpectatorDelay = clamped;
                ResolveSpectatorController()?.SetPresentationDelay(clamped);
            }
            return clamped;
        }

        /// <summary>Cancels an unconfirmed spectator join intent without touching a confirmed seat.</summary>
        internal void CancelPendingSpectatorIntent()
        {
            _pendingSpectatorJoin = false;
            _pendingSpectatorTeam = "PLAYER";
            _pendingSpectatorDelay = 0f;
            _spectateReqSent = false;
        }

        /// <summary>Host only: expels a spectator seat (same transport rules as KickRoomPeer).</summary>
        public bool KickRoomSpectator(int peer)
        {
            if (!IsHost || peer == LocalPeerId || !IsRoomSpectator(peer)) return false;
            if (!KickRoomPeer(peer)) return false;
            _roomSpectators.Remove(peer);
            SpectatorStateChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Host only: promotes a spectator back to a player, allocating a free CT/T slot.
        /// Returns false (and keeps the spectator seat) when both teams are full.
        /// </summary>
        public bool PromoteRoomSpectator(int peer, string team)
        {
            if (!IsHost || peer == LocalPeerId || !HasRoomRuntime) return false;
            if (!_roomSpectators.TryGetValue(peer, out var seat)) return false;
            if (!_hostPeers.TryGetValue(peer, out var info))
            {
                _roomSpectators.Remove(peer);
                return false;
            }
            string wanted = team == "T" || team == "CT" ? team : seat.Team == "T" || seat.Team == "CT" ? seat.Team : "CT";
            var actor = AddRoomActor(peer, info.name, wanted, null);
            if (actor == null) return false;
            actor.State.health = 0;
            actor.State.ready = false;
            actor.State.loaded = false;
            _roomSpectators.Remove(peer);
            PublishActor(actor);
            SendSpectatorState(peer, false, actor.State.team, 0f, false);
            SpectatorStateChanged?.Invoke();
            return true;
        }

        private bool IsPendingSpectatorIntentActive() =>
            _pendingSpectatorJoin && Time.realtimeSinceStartupAsDouble <= _pendingSpectatorExpiresAt;

        private SpectatorController ResolveSpectatorController()
        {
            if (_spectatorController == null)
                _spectatorController = FindFirstObjectByType<SpectatorController>();
            return _spectatorController;
        }

        private void TrySendSpectateRequest()
        {
            if (IsHost || IsDedicatedServer || _hostEndPoint == null || !IsJoined || _roomSession == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (_spectateReqSent && now - _lastSpectateReqAt < 5d) return;
            if (!_localSpectator && !IsPendingSpectatorIntentActive()) return;
            SendReliableToEndpoint(_hostEndPoint, FormattableString.Invariant(
                $"SPECTATE_REQ|{_roomSession}|{_pendingSpectatorTeam}|{_pendingSpectatorDelay:F2}"));
            _spectateReqSent = true;
            _lastSpectateReqAt = now;
        }

        // Runs from TickRoomLocalInput (every TickRoomRuntime frame, even before gameplay-ready):
        // sends/retries the request and re-asserts the friend camera if GameManager stopped it
        // during room entry (BeginCustomRoomMatch calls StopSpectating once).
        private void TickSpectatorLocal()
        {
            if (IsHost)
            {
                // Prune seats whose transport peer is gone (peer IDs are never reused in a session).
                List<int> stale = null;
                foreach (int peer in _roomSpectators.Keys)
                    if (!_hostPeers.ContainsKey(peer)) (stale ??= new List<int>()).Add(peer);
                if (stale != null) foreach (int peer in stale) _roomSpectators.Remove(peer);
                return;
            }
            if (_pendingSpectatorJoin && !IsPendingSpectatorIntentActive())
            {
                _pendingSpectatorJoin = false;
                _spectateReqSent = false;
                return;
            }
            TrySendSpectateRequest();
            if (!_localSpectator) return;
            var controller = ResolveSpectatorController();
            if (controller != null && (!controller.IsSpectating || !controller.IsFriendSpectating))
                controller.BeginFriendSpectating(_localSpectatorTeam, _localSpectatorDelay, _localSpectatorAllowAny);
        }

        private bool MarkRoomSpectator(int peer, string preferredTeam, float delaySeconds)
        {
            if (!IsHost || peer <= 0 || peer == LocalPeerId) return false;
            if (_roomSpectators.TryGetValue(peer, out var existing))
            {
                // Already seated: honor a changed preference (team/delay) without re-clearing
                // equipment; the ANY grant from the first conversion is preserved.
                string existingTeam = preferredTeam == "ANY" ? existing.AllowAny ? "ANY" : existing.Team
                    : preferredTeam == "CT" || preferredTeam == "T" ? preferredTeam
                    : existing.Team;
                float existingDelay = ClampSpectatorDelay(delaySeconds);
                if (existingTeam != existing.Team || !Mathf.Approximately(existingDelay, existing.Delay))
                {
                    existing.Team = existingTeam;
                    existing.Delay = existingDelay;
                    SpectatorStateChanged?.Invoke();
                }
                SendSpectatorState(peer, true, existing.Team, existing.Delay, existing.AllowAny);
                return true;
            }
            if (!_roomActors.TryGetValue(peer, out var actor)) return false;
            // ANY-team observation is a friendly-custom privilege: only the open pool grants it.
            // The protected/EAC pool stays team-locked, exactly like post-death spectating.
            bool allowAny = _sessionPool == MirageMatchPool.Open;
            string team = preferredTeam == "ANY" ? allowAny ? "ANY" : actor.State.team
                : preferredTeam == "CT" || preferredTeam == "T" ? preferredTeam
                : actor.State.team;
            float delay = ClampSpectatorDelay(delaySeconds);
            actor.State.health = 0;
            actor.State.ready = false;
            actor.State.weapon = 0;
            actor.State.magazine = actor.State.reserve = 0;
            actor.Weapons.Clear();
            _roomSpectators[peer] = new SpectatorSeatInfo { Team = team, Delay = delay, AllowAny = allowAny };
            PublishActor(actor);
            _roomActors.Remove(peer);
            SendSpectatorState(peer, true, team, delay, allowAny);
            SpectatorStateChanged?.Invoke();
            return true;
        }

        private void SendSpectatorState(int peer, bool spectator, string team, float delay, bool allowAny)
        {
            if (!_hostPeers.TryGetValue(peer, out var info)) return;
            SendReliableToEndpoint(info.endPoint, FormattableString.Invariant(
                $"SPECTATE_STATE|{_roomSession}|{(spectator ? 1 : 0)}|{peer}|{team}|{ClampSpectatorDelay(delay):F2}|{(allowAny ? 1 : 0)}"));
        }

        private void HandleSpectateRequest(IPEndPoint sender, string[] p)
        {
            if (!IsHost || !HasRoomRuntime || p.Length != 4 || p[1] != _roomSession) return;
            int peer = GetPeerIdByEndpoint(sender);
            if (peer <= 0 || peer == LocalPeerId) return;
            if (!_roomRate.TryConsume(peer.ToString(CultureInfo.InvariantCulture), "request").Allowed) return;
            if (p[2] == "PLAYER")
            {
                string team = _roomSpectators.TryGetValue(peer, out var seat) ? seat.Team : "CT";
                PromoteRoomSpectator(peer, team);
                return;
            }
            float delay = float.TryParse(p[3], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out float parsed) ? parsed : 0f;
            MarkRoomSpectator(peer, p[2], delay);
        }

        private void HandleSpectateStatePacket(IPEndPoint sender, string[] p)
        {
            if (IsHost || !IsJoined || _hostEndPoint == null || !sender.Equals(_hostEndPoint)) return;
            if (p.Length != 7 || p[1] != _roomSession) return;
            if (!Int(p, 2, 0, 1, out int role) || !Int(p, 3, 1, int.MaxValue, out int peer) || peer != LocalPeerId) return;
            string team = p[4];
            if (team != "CT" && team != "T" && team != "ANY") return;
            if (!Number(p, 5, 0, SpectatorController.MaxPresentationDelaySeconds, out float delay)) return;
            bool allowAny = p[6] == "1" && team == "ANY";
            _localSpectator = role == 1;
            _localSpectatorTeam = team;
            _localSpectatorDelay = delay;
            _localSpectatorAllowAny = allowAny;
            _pendingSpectatorJoin = false;
            _pendingSpectatorTeam = "PLAYER";
            _pendingSpectatorDelay = 0f;
            _spectateReqSent = false;
            var controller = ResolveSpectatorController();
            if (_localSpectator)
            {
                controller?.BeginFriendSpectating(team, delay, allowAny);
            }
            else
            {
                if (controller != null && controller.IsFriendSpectating) controller.StopSpectating();
                // Re-register as loaded so the host spawns this actor from the next round.
                if (_roomGameplayReady)
                    SendReliableToEndpoint(_hostEndPoint, $"ROOM_LOADED|{RoomRules.Protocol}|{_roomSession}");
            }
            SpectatorStateChanged?.Invoke();
        }

        // Gameplay intents a spectator must never get accepted. The host drops them before any
        // other handler (context pings, utility, C4, smoke shots) can see them; the actor is
        // also absent from _roomActors, so every authority check downstream fails closed too.
        private static bool IsSpectatorBlockedCommand(string command) =>
            command == "ACTOR_POSE" || command == "SHOT_REQ" || command == "BUY_REQ" ||
            command == "EQUIP_REQ" || command == "RELOAD_REQ" || command == "PING_CONTEXT_REQ" ||
            command == "UTIL_REQ" || command == "SMOKE_SHOT_REQ" || command == "BOMB_PLANT_REQ" ||
            command == "C4_HOLD" || command == "BOMB_DEFUSE_REQ";

        private static bool IsRoomClientCommand(string command) => command == "ROOM_PAUSE" || command == "ROOM_LOADED" || command == "ROOM_READY" ||
            command == "ROOM_TEAM" || command == "ROOM_ACCEPT" || command == "ACTOR_POSE" || command == "SHOT_REQ" ||
            command == "EQUIP_REQ" || command == "BUY_REQ" || command == "RELOAD_REQ" || command == "PING_CONTEXT_REQ" ||
            command == "SPECTATE_REQ";

        private void ResetRoomAuthority()
        {
            reviewParts = null;
            _localShotSequence = _localPoseSequence = _combatEvent = _lastCombatReceipt = 0;
            _reloadRequested = false; _equipRequestAt = 0;
            // Confirmed spectator state does not survive a session. A pending join intent is
            // deliberately kept here (Disconnect runs inside StartOpenRelayMatch, right after
            // JoinCustomRoomAsSpectator set it); it expires on its own after 90s.
            _localSpectator = false;
            _localSpectatorTeam = "CT";
            _localSpectatorDelay = 0f;
            _localSpectatorAllowAny = false;
            _spectateReqSent = false;
            _lastSpectateReqAt = 0;
            _roomSpectators.Clear();
        }

        private void TickRoomLocalInput()
        {
            TickSpectatorLocal();
            if (IsLocalRoomSpectator) return;
            if (!_roomGameplayReady) return;
            if (IsHost)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                foreach (var actor in _roomActors.Values)
                    if (actor.ReloadEnds > 0 && now >= actor.ReloadEnds)
                    {
                        actor.ReloadEnds = 0;
                        if (actor.Weapons.TryGetValue(actor.ReloadWeapon, out var ammo))
                        {
                            int needed = Mathf.Min(WeaponDatabase.GetDefinition(actor.ReloadWeapon).magazineSize - ammo.magazine, ammo.reserve);
                            actor.Weapons[actor.ReloadWeapon] = (ammo.magazine + needed, ammo.reserve - needed);
                            PublishActor(actor);
                        }
                    }
            }
            if (IsDedicatedServer || _playerMovement == null || !_roomViews.TryGetValue(LocalPeerId, out var local) || !local.Alive) return;
            double clock = Time.realtimeSinceStartupAsDouble;
            if (clock >= _nextLocalPose)
            {
                _nextLocalPose = clock + 1d / Mathf.Clamp(NetworkTickRate, 15, 64);
                Vector3 pos = _playerMovement.transform.position;
                float yaw = _playerMovement.transform.eulerAngles.y;
                if (IsHost) AcceptRoomPose(LocalPeerId, ++_localPoseSequence, pos, yaw, _playerMovement.IsCrouching);
                else SendRawUdp(_hostEndPoint, FormattableString.Invariant(
                    $"ACTOR_POSE|{_roomSession}|{local.round}|{++_localPoseSequence}|{pos.x:F3}|{pos.y:F3}|{pos.z:F3}|{yaw:F2}|{(_playerMovement.IsCrouching ? 1 : 0)}"));
            }
            var weapons = _playerMovement.GetComponent<WeaponController>();
            if (RoomRuntimeWeaponAdapter.TryActive(weapons, out var equipped) && (int)equipped != local.weapon && clock >= _equipRequestAt)
            { _equipRequestAt = clock + .35; SubmitEquipmentCommand("EQUIP_REQ", (int)equipped); }
            bool reloading = weapons != null && weapons.ReloadProgress > 0;
            if (reloading && !_reloadRequested) SubmitEquipmentCommand("RELOAD_REQ", 0);
            _reloadRequested = reloading;
        }

        public bool RequestRoomPurchase(WeaponId weapon) => HasRoomRuntime && SubmitEquipmentCommand("BUY_REQ", (int)weapon);
        public bool RequestRoomArmor(bool body, bool helmet) => HasRoomRuntime && SubmitEquipmentCommand("BUY_REQ", body && helmet ? 102 : body ? 100 : 101);
        private bool SubmitEquipmentCommand(string command, int value)
        {
            if (IsLocalRoomSpectator || !_roomGameplayReady || !_roomViews.TryGetValue(LocalPeerId, out var actor) || !actor.Alive) return false;
            int sequence = ++_localCommand;
            if (IsHost) return AcceptEquipmentCommand(LocalPeerId, actor.round, sequence, command, value);
            SendReliableToEndpoint(_hostEndPoint, $"{command}|{_roomSession}|{actor.round}|{sequence}|{value}"); return true;
        }

        private bool AcceptEquipmentCommand(int peer, int round, int sequence, string command, int value)
        {
            if (IsRoomSpectator(peer) || !_roomActors.TryGetValue(peer, out var actor) || !actor.State.Alive || actor.State.round != round ||
                sequence <= actor.LastCommand || _roomMatch == null) return false;
            actor.LastCommand = sequence;
            double now = Time.realtimeSinceStartupAsDouble;
            var id = (WeaponId)value;
            if (command == "BUY_REQ")
            {
                if (RoomGame == null || !RoomGame.CustomRoomCanBuy(actor.State.team, actor.State.position)) return false;
                if (value >= 100 && value <= 102)
                {
                    bool body = (value == 100 || value == 102) && actor.State.bodyArmor < 100;
                    bool helmet = (value == 101 || value == 102) && actor.State.helmetArmor < 100;
                    int price = (body ? ArmorSystem.BodyArmorPrice : 0) + (helmet ? ArmorSystem.HelmetPrice : 0);
                    if (price == 0 || actor.State.money < price) return false;
                    actor.State.money -= price;
                    if (body) actor.State.bodyArmor = 100;
                    if (helmet) actor.State.helmetArmor = 100;
                }
                else
                {
                    if (value < 0 || value > (int)WeaponId.LMG || id == WeaponId.Knife) return false;
                    var def = WeaponDatabase.GetDefinition(id);
                    if (def.price <= 0 || actor.State.money < def.price || actor.Weapons.ContainsKey(id)) return false;
                    foreach (var owned in new List<WeaponId>(actor.Weapons.Keys))
                        if (WeaponDatabase.GetDefinition(owned).slot == def.slot) actor.Weapons.Remove(owned);
                    actor.Weapons[id] = (def.magazineSize, def.maxReserveAmmo);
                    actor.State.money -= def.price; actor.State.weapon = value;
                    actor.EquipEnds = now + DrawTimeCalculator.Calculate(def);
                }
            }
            else if (command == "EQUIP_REQ")
            {
                if (!actor.Weapons.ContainsKey(id)) { PublishActor(actor); return false; }
                actor.State.weapon = value; actor.ReloadEnds = 0;
                actor.EquipEnds = now + DrawTimeCalculator.Calculate(WeaponDatabase.GetDefinition(id));
            }
            else if (command == "RELOAD_REQ")
            {
                id = (WeaponId)actor.State.weapon;
                var def = WeaponDatabase.GetDefinition(id);
                if (def.isMelee || actor.ReloadEnds > 0 || !actor.Weapons.TryGetValue(id, out var ammo) ||
                    ammo.magazine >= def.magazineSize || ammo.reserve <= 0) return false;
                actor.ReloadWeapon = id; actor.ReloadEnds = now + def.reloadTime;
            }
            else return false;
            PublishActor(actor); return true;
        }

        internal void SubmitRoomMeleeIntent(bool heavy)
        {
            if (_playerMovement == null || !RoomRuntimeWeaponAdapter.TryActive(_playerMovement.GetComponent<WeaponController>(), out var id) || id != WeaponId.Knife) return;
            SubmitRoomShotIntent(true, heavy);
        }

        private void SubmitRoomShotIntent(bool melee, bool heavy)
        {
            if (IsLocalRoomSpectator || !_roomGameplayReady || _playerMovement == null || !_roomViews.TryGetValue(LocalPeerId, out var local) || !local.Alive ||
                !RoomRuntimeWeaponAdapter.TryActive(_playerMovement.GetComponent<WeaponController>(), out var id) ||
                (id == WeaponId.Knife) != melee) return;
            var aim = _playerMovement.AimRotation * Vector3.forward;
            int seq = ++_localShotSequence;
            if (IsHost) AcceptRoomShot(LocalPeerId, local.round, seq, (int)id, heavy, aim);
            else SendReliableToEndpoint(_hostEndPoint, FormattableString.Invariant(
                $"SHOT_REQ|{_roomSession}|{local.round}|{seq}|{(int)id}|{(heavy ? 1 : 0)}|{aim.x:F5}|{aim.y:F5}|{aim.z:F5}"));
        }

        private bool ReadRoomAuthorityPacket(IPEndPoint sender, string[] p, string command)
        {
            // v3 client-reported outcomes are never accepted, even before a v4 room is admitted.
            if (command == "HIT" || command == "KILL" || command == "STATE" || command == "SHOOT") return true;
            // Spectate (126) uses a non-ROOM_ command so ReadRoomRuntimePacket does not consume it.
            if (command == "SPECTATE_REQ") { HandleSpectateRequest(sender, p); return true; }
            if (command == "SPECTATE_STATE") { HandleSpectateStatePacket(sender, p); return true; }
            if (IsHost && IsSpectatorBlockedCommand(command))
            {
                int spectatorPeer = GetPeerIdByEndpoint(sender);
                if (spectatorPeer > 0 && IsRoomSpectator(spectatorPeer)) return true;
            }
            bool request = command == "ACTOR_POSE" || command == "SHOT_REQ" || command == "BUY_REQ" || command == "EQUIP_REQ" || command == "RELOAD_REQ";
            if (!request && command != "COMBAT_RECEIPT" && command != "SHOT_FX" && command != "REVIEW_PART") return false;
            if (!HasRoomRuntime) return true;
            if (!request)
            {
                if (IsHost || !IsJoined || !sender.Equals(_hostEndPoint)) return true;
                if (command == "COMBAT_RECEIPT" && p.Length == 2)
                {
                    var receipt = RoomDecode<RoomConfirmedCombat>(p[1]);
                    if (receipt != null && receipt.session == _roomSession && receipt.map == CurrentMapId && receipt.eventId > _lastCombatReceipt &&
                        receipt.round == _roomMatch?.round && ValidSeconds(receipt.healthRemoved, 100) && ValidSeconds(receipt.armorRemoved, 100))
                    { _lastCombatReceipt = receipt.eventId; HostConfirmedCombat?.Invoke(receipt.Copy()); }
                }
                else if (command == "REVIEW_PART" && p.Length == 5 && p[1] == _roomSession &&
                    Int(p, 3, 1, 256, out int count) && Int(p, 2, 0, count - 1, out int index) && p[4].Length <= 900)
                {
                    reviewParts ??= new string[count];
                    if (reviewParts.Length != count) return true;
                    reviewParts[index] = p[4];
                    DeliverReview();
                }
                else if (command == "SHOT_FX" && p.Length == 6 && Int(p, 1, 1, int.MaxValue, out var peer) &&
                    Int(p, 2, 0, (int)WeaponId.LMG, out var weapon) && Vec(p, 3, 1024, out var pos))
                {
                    if (peer != LocalPeerId) _audio?.PlaySoundAtPoint(WeaponDatabase.GetDefinition((WeaponId)weapon).fireSound, pos, .7f);
                }
                return true;
            }
            int actual = GetPeerIdByEndpoint(sender);
            if (!IsHost || actual <= 0 || p.Length < 4 || p[1] != _roomSession ||
                !Int(p, 2, 1, 10000, out int round) || !Int(p, 3, 1, int.MaxValue, out int sequence)) return true;
            string key = actual.ToString(CultureInfo.InvariantCulture);
            if (!_roomRate.TryConsume(key, command == "ACTOR_POSE" ? "pose" : command == "SHOT_REQ" ? "shot" : "request").Allowed) return true;
            if (!_roomActors.TryGetValue(actual, out var actor) || actor.State.round != round) return true;
            if (command == "ACTOR_POSE" && p.Length == 9 && Vec(p, 4, 1024, out var position) &&
                Number(p, 7, -360, 360, out float yaw) && (p[8] == "0" || p[8] == "1"))
                AcceptRoomPose(actual, sequence, position, yaw, p[8] == "1");
            else if (command == "SHOT_REQ" && p.Length == 9 && Int(p, 4, 0, (int)WeaponId.LMG, out int weapon) &&
                (p[5] == "0" || p[5] == "1") && Vec(p, 6, 1.001f, out var aim))
                AcceptRoomShot(actual, round, sequence, weapon, p[5] == "1", aim);
            else if (p.Length == 5 && Int(p, 4, 0, 102, out int value)) AcceptEquipmentCommand(actual, round, sequence, command, value);
            return true;
        }

        private void AcceptRoomPose(int peer, int sequence, Vector3 pos, float yaw, bool crouched)
        {
            if (IsRoomSpectator(peer) || !_roomActors.TryGetValue(peer, out var actor) || !actor.State.Alive || sequence <= actor.LastPoseSequence ||
                !float.IsFinite(yaw) || RoomGame == null || !RoomGame.CustomRoomPositionValid(pos)) return;
            actor.LastPoseSequence = sequence;
            double now = Time.realtimeSinceStartupAsDouble;
            bool frozen = _roomMatch.phase != RoomMatchPhase.Live || RoomGame.IsPeerUsingObjective(peer);
            if (!actor.Movement.TryMove(actor.State.position, pos, now, frozen) ||
                !RoomGame.CustomRoomWorldLine(actor.State.position + Vector3.up * .9f, pos + Vector3.up * .9f, RootForRoomPeer(peer)))
            {
                if (peer == LocalPeerId) _playerMovement?.ApplyRoomPositionCorrection(actor.State.position);
                else if (_hostPeers.TryGetValue(peer, out var peerInfo)) SendReliableToEndpoint(peerInfo.endPoint, FormattableString.Invariant(
                    $"RECONCILE|{actor.State.position.x:F3}|{actor.State.position.y:F3}|{actor.State.position.z:F3}"));
                return;
            }
            actor.LastPose = now; actor.State.position = pos; actor.State.yaw = yaw; actor.State.crouched = crouched;
            if (_hostPeers.TryGetValue(peer, out var info)) { info.lastValidPos = pos; info.lastStateMs = NowMs(); }
            PublishActor(actor, false);
        }

        private Transform RootForRoomPeer(int peer) => peer == LocalPeerId ? _playerMovement?.transform :
            RemotePlayers.TryGetValue(peer, out var avatar) && avatar != null ? avatar.transform : null;

        private void AcceptRoomShot(int peer, int round, int sequence, int weapon, bool heavy, Vector3 aim)
        {
            if (IsRoomSpectator(peer) || !_roomActors.TryGetValue(peer, out var shooter) || !shooter.State.Alive || shooter.State.round != round ||
                _roomMatch?.phase != RoomMatchPhase.Live || RoomGame == null || RoomGame.CustomRoomIsPaused || RoomGame.IsPeerUsingObjective(peer) ||
                sequence <= shooter.LastShot || weapon != shooter.State.weapon || !shooter.Weapons.TryGetValue((WeaponId)weapon, out var ammo) ||
                !BombInteractionRules.Finite(aim) || aim.sqrMagnitude < .98f || aim.sqrMagnitude > 1.02f) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < shooter.NextShot || now < shooter.EquipEnds || shooter.ReloadEnds > 0 || now - shooter.LastPose > 1.5) return;
            var def = WeaponDatabase.GetDefinition((WeaponId)weapon);
            if (!def.isMelee && ammo.magazine <= 0) return;
            float heading = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle(shooter.State.yaw, heading)) > 65) return;
            shooter.LastShot = sequence;
            shooter.NextShot = now + (def.isMelee ? (heavy ? .85 : .42) : 1d / Mathf.Max(.1f, def.fireRate));
            if (!def.isMelee) shooter.Weapons[(WeaponId)weapon] = (ammo.magazine - 1, ammo.reserve);
            Vector3 origin = shooter.State.position + Vector3.up * (shooter.State.crouched ? 1 : 1.55f);
            // Server-owned dispersion; no target, hit location, damage or headshot is submitted.
            float elapsed = (float)(now - shooter.LastShotAt);
            shooter.Bloom = ShotPresentation.RecoveredBloom(shooter.Bloom, elapsed, def.recoilRecoverySpeed, 1 / Mathf.Max(.1f, def.fireRate));
            float cone = def.isMelee ? 0 : Mathf.Max(def.standingSpread, .02f) + shooter.Bloom;
            float angle = (float)(now * 97.137 + peer * 31 + sequence * 137.508) * Mathf.Deg2Rad;
            Vector3 direction = Quaternion.AngleAxis(Mathf.Cos(angle) * cone, Vector3.up) *
                Quaternion.AngleAxis(Mathf.Sin(angle) * cone, Vector3.Cross(aim, Vector3.up).normalized) * aim.normalized;
            shooter.Bloom = Mathf.Min(def.maxRecoilBloom, shooter.Bloom + def.recoilBloomPerShot);
            shooter.LastShotAt = now;
            PublishActor(shooter);
            BroadcastUnreliableFromHost(FormattableString.Invariant($"SHOT_FX|{peer}|{weapon}|{origin.x:F2}|{origin.y:F2}|{origin.z:F2}"), peer);
            if (TryRoomRay(origin, direction, def.range, peer, out var hit, out int target, out float multiplier, out bool head))
            {
                float falloff = Mathf.Clamp(1 - hit.distance / 50 * def.damageFalloffPer50m, .55f, 1);
                float raw = (def.isMelee && heavy ? 100 : def.baseDamage) * multiplier * falloff;
                ApplyAuthorityDamage(peer, target, raw, head, def.armorPenetration, def.displayName);
            }
        }

        private bool TryRoomRay(Vector3 from, Vector3 direction, float distance, int shooter,
            out RaycastHit nearest, out int target, out float multiplier, out bool head)
        {
            nearest = default; target = 0; multiplier = 1; head = false;
            int count = Physics.RaycastNonAlloc(from, direction, _authorityHits, distance, ~0, QueryTriggerInteraction.Ignore);
            var hits = _authorityHits;
            if (count == hits.Length) { hits = Physics.RaycastAll(from, direction, distance, ~0, QueryTriggerInteraction.Ignore); count = hits.Length; }
            Transform ignored = RootForRoomPeer(shooter);
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.distance >= best || ignored != null && h.collider.transform.IsChildOf(ignored)) continue;
                best = h.distance; nearest = h;
            }
            if (float.IsPositiveInfinity(best)) return false;
            var remote = nearest.collider.GetComponentInParent<RemotePlayerAvatar>();
            if (remote != null) target = remote.peerId;
            else if (_playerMovement != null && nearest.collider.transform.IsChildOf(_playerMovement.transform) && !IsDedicatedServer) target = LocalPeerId;
            if (target == 0 || !_roomActors.TryGetValue(target, out var victim) || !victim.State.Alive) return false;
            var region = nearest.collider.GetComponent<RemoteHitbox>();
            if (region != null) { multiplier = Mathf.Clamp(region.damageMultiplier, .65f, 4); head = region.isHead; }
            else
            {
                var body = HitboxMultipliers.RegionFromCapsule(nearest.collider, nearest.point);
                multiplier = HitboxMultipliers.GetMultiplier(body); head = body == HitboxRegion.Head;
            }
            return true;
        }

        internal void ApplyAuthorityDamage(int source, int target, float raw, bool head, float penetration, string weapon)
        {
            if (!IsHost || !_roomActors.TryGetValue(target, out var victim) || !victim.State.Alive ||
                _roomMatch?.phase != RoomMatchPhase.Live || !float.IsFinite(raw) || raw <= 0) return;
            _roomActors.TryGetValue(source, out var attacker);
            if (attacker != null && source != target && !_roomRules.friendlyFire && attacker.State.team == victim.State.team) return;
            float armor = victim.State.bodyArmor + victim.State.helmetArmor;
            float removed = victim.Damage(raw, head, penetration);
            if (removed <= 0) return;
            if (attacker != null) attacker.DamageDealt = Mathf.Min(10000000, attacker.DamageDealt + removed);
            if (attacker != null) attacker.Utilities.Applied(removed, attacker.State.team != victim.State.team, weapon);
            victim.DamageReceived = Mathf.Min(10000000, victim.DamageReceived + removed);
            bool lethal = victim.State.health <= 0;
            if (lethal)
            {
                JournalEvent(_roomMatch.round, MatchReviewEventKind.Kill, (attacker?.State.name ?? "C4") + " → " + victim.State.name);
                victim.State.deaths++;
                if (attacker != null && source != target)
                { attacker.State.kills++; attacker.Award($"kill/{_roomMatch.round}/{target}", _roomRules.killReward, _roomRules.moneyCap); PublishActor(attacker); }
            }
            PublishActor(victim);
            var receipt = new RoomConfirmedCombat { eventId = ++_combatEvent, session = _roomSession, map = CurrentMapId,
                round = _roomMatch.round, sourcePeer = source, targetPeer = target, weapon = weapon,
                sourceName = attacker?.State.name ?? "C4", targetName = victim.State.name,
                healthRemoved = removed, armorRemoved = armor - victim.State.bodyArmor - victim.State.helmetArmor,
                lethal = lethal, headshot = head, pedigree = IsDedicatedServer ? "dedicated-host-decided-unranked" : "player-host-decided-unranked" };
            HostConfirmedCombat?.Invoke(receipt.Copy());
            // Damage receipts contain no hidden poses. Only the involved client receives private damage information.
            foreach (int peer in new[] { source, target })
                if (peer != LocalPeerId && _hostPeers.TryGetValue(peer, out var endpoint))
                    SendReliableToEndpoint(endpoint.endPoint, "COMBAT_RECEIPT|" + RoomEncode(receipt));
        }

        private LossBonusTracker _roomCtLoss = new LossBonusTracker(), _roomTLoss = new LossBonusTracker();
        private int _lastRoomEconomyAwardRound;

        internal void ResetRoomMatchEconomy()
        {
            ++_openMatchEpoch;
            journal.Clear();
            journalTruncated = false;
            _roomCtLoss.Reset();
            _roomTLoss.Reset();
            _lastRoomEconomyAwardRound = 0;
            foreach (var actor in _roomActors.Values)
            {
                actor.State.money = _roomRules.startingMoney; actor.State.kills = actor.State.deaths = 0;
                actor.Utilities = new UtilityTotals();
                actor.DamageDealt = actor.DamageReceived = 0;
                actor.Awards.Clear(); actor.Weapons.Clear();
            }
        }
        internal void SwapRoomTeams(bool resetMoney = true)
        {
            if (resetMoney) { _roomCtLoss.Reset(); _roomTLoss.Reset(); }
            else (_roomCtLoss, _roomTLoss) = (_roomTLoss, _roomCtLoss);
            foreach (var actor in _roomActors.Values)
            {
                actor.State.team = actor.State.team == "CT" ? "T" : "CT";
                // Regulation halftime resets wallets; overtime swaps keep money.
                if (resetMoney) actor.State.money = _roomRules.startingMoney;
            }
        }
        internal void SpawnRoomRound(int round, bool resetEquipment)
        {
            ClearContextPings();
            foreach (var actor in _roomActors.Values)
            {
                if (!actor.State.connected || !actor.State.loaded) continue;
                if (_hostPeers.TryGetValue(actor.State.peer, out var peer)) peer.team = actor.State.team;
                actor.Spawn(RoomGame.CustomRoomSpawn(actor.State.team, actor.State.slot), round, _roomRules,
                    Time.realtimeSinceStartupAsDouble, resetEquipment || actor.State.health <= 0);
                actor.State.yaw = actor.State.team == "T" ? 180 : 0;
                if (actor.State.peer == LocalPeerId) LocalTeam = actor.State.team;
                PublishActor(actor);
            }
        }
        internal int PickRoomCarrier(int round)
        {
            var eligible = new List<int>();
            foreach (var actor in _roomActors.Values) if (actor.State.Alive && actor.State.team == "T") eligible.Add(actor.State.peer);
            eligible.Sort(); return eligible.Count > 0 ? eligible[(round - 1) % eligible.Count] : -1;
        }
        internal void CountRoomAlive(out int ct, out int t)
        {
            ct = t = 0;
            foreach (var actor in _roomActors.Values) if (actor.State.Alive) { if (actor.State.team == "CT") ct++; else t++; }
        }
        internal void AwardRoomRound(int round, bool ctWon)
        {
            if (!IsHost || _roomRules == null || round <= _lastRoomEconomyAwardRound) return;
            _lastRoomEconomyAwardRound = round;
            var loser = ctWon ? _roomTLoss : _roomCtLoss;
            var winner = ctWon ? _roomCtLoss : _roomTLoss;
            loser.RecordLoss();
            winner.RecordWin();
            bool standard = (_roomRules.preset == RoomPreset.Competitive || _roomRules.preset == RoomPreset.Wingman) &&
                _roomRules.lossReward == 1400;
            int loss = standard ? loser.GetBonus() : _roomRules.lossReward;
            foreach (var actor in _roomActors.Values)
                if (actor.Award("round/" + round, (actor.State.team == "CT") == ctWon ? _roomRules.winReward : loss,
                    _roomRules.moneyCap)) PublishActor(actor);
        }
        internal void AwardRoomObjective(int peer, int round, string kind, int amount)
        {
            if (_roomActors.TryGetValue(peer, out var actor) && actor.Award(kind + "/" + round, amount, _roomRules.moneyCap)) PublishActor(actor);
        }
        internal void ApplyRoomBombBlast(Vector3 position)
        {
            foreach (var actor in _roomActors.Values)
            {
                float dist = Vector3.Distance(position, actor.State.position);
                if (dist < 32) ApplyAuthorityDamage(0, actor.State.peer, Mathf.Lerp(500, 35, dist / 32), false, .7f, "C4");
            }
        }

        public bool TryBuildHostReviewFinal(out MatchReviewHostFinal final)
            => TryBuildHostReviewFinal(LocalPeerId, out final);

        private bool TryBuildHostReviewFinal(int peerId, out MatchReviewHostFinal final)
        {
            final = null;
            if (!IsHost || _roomMatch?.phase != RoomMatchPhase.MatchOver || !_roomActors.TryGetValue(peerId, out var owner)) return false;
            final = new MatchReviewHostFinal
            {
                sessionId = _roomSession, mapId = CurrentMapId, ownerPeerId = peerId,
                utilityKnown = true, flashHits = owner.Utilities.Flashes, grenadeDamage = owner.Utilities.Damage,
                roundClock = true, eventsTruncated = journalTruncated, canonicalEvents = new List<MatchReviewEvent>(journal),
                scoreKnown = true, killsKnown = true, deathsKnown = true,
                damageDealtKnown = true, damageReceivedKnown = true,
                ctScore = _roomMatch.ctScore, tScore = _roomMatch.tScore,
                kills = owner.State.kills, deaths = owner.State.deaths,
                damageDealt = owner.DamageDealt, damageReceived = owner.DamageReceived
            };
            return final.IsValid();
        }

        internal void PublishHostReviewFinal()
        {
            if (!IsHost || _roomMatch?.phase != RoomMatchPhase.MatchOver) return;
            foreach (var actor in _roomActors.Values)
            {
                if (!actor.State.connected || !TryBuildHostReviewFinal(actor.State.peer, out var final)) continue;
                if (actor.State.peer == LocalPeerId && !IsDedicatedServer)
                { HostReviewFinalReceived?.Invoke(final); continue; }
                if (!_hostPeers.TryGetValue(actor.State.peer, out var peer)) continue;
                string data = RoomEncode(final);
                const int size = 900;
                int count = (data.Length + size - 1) / size;
                for (int i = 0; i < count; i++)
                    SendReliableToEndpoint(peer.endPoint, $"REVIEW_PART|{_roomSession}|{i}|{count}|" +
                        data.Substring(i * size, Math.Min(size, data.Length - i * size)));
            }
        }

        private string[] reviewParts;
        private void DeliverReview()
        {
            if (!_roomGameplayReady || _roomMatch?.phase != RoomMatchPhase.MatchOver || reviewParts == null ||
                Array.IndexOf(reviewParts, null) >= 0) return;
            var final = RoomDecode<MatchReviewHostFinal>(string.Concat(reviewParts), 256 * 900);
            reviewParts = null;
            if (final != null && final.sessionId == _roomSession && final.mapId == CurrentMapId &&
                final.ownerPeerId == LocalPeerId && final.IsValid()) HostReviewFinalReceived?.Invoke(final);
        }
    }
}
