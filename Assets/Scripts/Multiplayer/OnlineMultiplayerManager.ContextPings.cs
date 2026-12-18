using System;
using System.Collections.Generic;
using System.Net;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private readonly List<ContextPing> _contextPings = new List<ContextPing>(20);
        private readonly Dictionary<int, double> _pingCadence = new Dictionary<int, double>();
        private readonly Dictionary<int, int> _pingSequences = new Dictionary<int, int>();
        private int _pingLocalSequence, _pingRevision, _pingLastSeen;
        public event Action<ContextPing> TeamPingPublished;

        /// <summary>Host bots filter their real team; a client can read only its own team's sampled clues.</summary>
        public IReadOnlyList<ContextPing> GetContextPingsForTeam(string team)
        {
            var result = new List<ContextPing>();
            if (!IsHost && team != LocalTeam) return result.AsReadOnly();
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (var ping in _contextPings) if (ping.Team == team && ping.Remaining(now) > 0) result.Add(ping);
            return result.AsReadOnly();
        }

        public bool TryRequestContextPing(PingIntent intent, Vector3 aim)
        {
            if (!_roomGameplayReady || _roomMatch?.phase != RoomMatchPhase.Live ||
                !Enum.IsDefined(typeof(PingIntent), intent) || !BombInteractionRules.Finite(aim)) return false;
            int sequence = ++_pingLocalSequence;
            if (IsHost) return AcceptContextPing(LocalPeerId, _roomMatch.round, sequence, intent, aim);
            if (_hostEndPoint == null) return false;
            SendReliableToEndpoint(_hostEndPoint, FormattableString.Invariant(
                $"PING_CONTEXT_REQ|{_roomSession}|{_roomMatch.round}|{_rulesRevision}|{sequence}|{(int)intent}|{aim.x:F5}|{aim.y:F5}|{aim.z:F5}"));
            return true;
        }

        private bool AcceptContextPing(int peer, int round, int sequence, PingIntent intent, Vector3 aim)
        {
            if (!IsHost || !_roomActors.TryGetValue(peer, out var actor) || !actor.State.Alive ||
                _roomMatch?.phase != RoomMatchPhase.Live || round != _roomMatch.round || RoomGame?.CustomRoomIsPaused == true ||
                !BombInteractionRules.Finite(aim) || aim.sqrMagnitude < .98f || aim.sqrMagnitude > 1.02f)
            {
                Telemetry.RecordStateValidationFailure("context_ping_rejected");
                return false;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (_pingSequences.TryGetValue(peer, out int previous) && sequence <= previous)
            {
                Telemetry.RecordStateValidationFailure("context_ping_stale_sequence");
                return false;
            }
            if (_pingCadence.TryGetValue(peer, out double next) && now < next || now - actor.LastPose > 1.5)
                return false;
            float heading = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle(actor.State.yaw, heading)) > 65) return false;
            _pingSequences[peer] = sequence; _pingCadence[peer] = now + .85;
            Vector3 origin = actor.State.position + Vector3.up * (actor.State.crouched ? 1 : 1.55f);
            int count = Physics.RaycastNonAlloc(origin, aim.normalized, _authorityHits, 120, ~0, QueryTriggerInteraction.Ignore);
            var hits = _authorityHits;
            if (count == hits.Length) { hits = Physics.RaycastAll(origin, aim.normalized, 120, ~0, QueryTriggerInteraction.Ignore); count = hits.Length; }
            RaycastHit hit = default; float best = float.PositiveInfinity;
            var own = RootForRoomPeer(peer);
            for (int i = 0; i < count; i++)
                if (hits[i].collider != null && hits[i].distance < best && !(own != null && hits[i].collider.transform.IsChildOf(own)))
                { hit = hits[i]; best = hit.distance; }
            if (float.IsPositiveInfinity(best) || GrenadeSmoke.BlocksSight(origin, hit.point)) return false;
            Vector3 position = hit.point;
            PingType type = intent == PingIntent.Route ? PingType.Route : intent == PingIntent.Support ? PingType.Support : PingType.Terrain;
            var remote = hit.collider.GetComponentInParent<RemotePlayerAvatar>();
            int observed = remote != null ? remote.peerId : _playerMovement != null && hit.collider.transform.IsChildOf(_playerMovement.transform) ? LocalPeerId : 0;
            if (intent == PingIntent.Context)
            {
                if (observed > 0 && _roomActors.TryGetValue(observed, out var subject) && subject.State.Alive && subject.State.team != actor.State.team)
                    type = PingType.Enemy;
                else if (hit.collider.GetComponentInParent<PlantedBomb>() != null) type = PingType.Bomb;
                else if (hit.collider.GetComponentInParent<CS2Prototype.Weapons.DroppedWeapon>() != null) type = PingType.Weapon;
                else if (RoomGame != null && RoomGame.TryGetRadarDroppedC4(out var loose) &&
                    (position - loose).sqrMagnitude < 2.25f) { type = PingType.Bomb; position = loose; }
            }
            position = new Vector3(Mathf.Round(position.x * 100) / 100, Mathf.Round(position.y * 100) / 100, Mathf.Round(position.z * 100) / 100);
            if (RoomGame?.ActiveMap != null) MapCallouts.RegisterMap(RoomGame.ActiveMap);
            var wire = new ContextPingWire { session = _roomSession, map = CurrentMapId, peer = peer, author = actor.State.name,
                team = actor.State.team, revision = ++_pingRevision, round = round, rulesRevision = _rulesRevision,
                position = position, type = type, callout = MapCallouts.Resolve(CurrentMapId, position), ttl = 4 };
            StoreContextPing(wire);
            foreach (var target in _roomActors.Values)
                if (target.State.peer != LocalPeerId && target.State.connected && target.State.loaded && target.State.team == wire.team &&
                    _hostPeers.TryGetValue(target.State.peer, out var endpoint))
                    SendReliableToEndpoint(endpoint.endPoint, "PING_CONTEXT|" + RoomEncode(wire));
            return true;
        }

        private bool ReadContextPingPacket(IPEndPoint sender, string[] p, string command)
        {
            if (command != "PING_CONTEXT_REQ" && command != "PING_CONTEXT") return false;
            if (command == "PING_CONTEXT_REQ")
            {
                if (IsHost && p.Length == 9 && p[1] == _roomSession && Int(p, 2, 1, 10000, out var round) &&
                    Int(p, 3, _rulesRevision, _rulesRevision, out _) && Int(p, 4, 1, int.MaxValue, out var seq) &&
                    Int(p, 5, 0, 2, out var intent) && Vec(p, 6, 1.001f, out var aim))
                    AcceptContextPing(GetPeerIdByEndpoint(sender), round, seq, (PingIntent)intent, aim);
            }
            else if (IsClient && IsJoined && sender.Equals(_hostEndPoint) && p.Length == 2)
            {
                var wire = RoomDecode<ContextPingWire>(p[1]);
                if (wire != null && wire.session == _roomSession && wire.map == CurrentMapId && wire.rulesRevision == _rulesRevision &&
                    wire.round == _roomMatch?.round && wire.team == LocalTeam && wire.revision > _pingLastSeen && wire.peer > 0 &&
                    wire.author != null && wire.author.Length <= 48 && wire.callout != null && wire.callout.Length <= 96 &&
                    Enum.IsDefined(typeof(PingType), wire.type) && BombInteractionRules.Finite(wire.position) &&
                    float.IsFinite(wire.ttl) && wire.ttl > 0 && wire.ttl <= 4)
                { _pingLastSeen = wire.revision; StoreContextPing(wire); }
            }
            return true;
        }

        private void StoreContextPing(ContextPingWire wire)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            _contextPings.RemoveAll(p => p.AuthorPeer == wire.peer || p.Remaining(now) <= 0);
            if (_contextPings.Count >= 20) _contextPings.RemoveAt(0);
            var observation = new ContextPing(wire, now);
            _contextPings.Add(observation);
            TeamPingPublished?.Invoke(observation);
        }
        private void TickContextPings()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            _contextPings.RemoveAll(p => p.Remaining(now) <= 0 || p.Round != _roomMatch?.round || p.Map != CurrentMapId);
        }
        private void ClearContextPings()
        {
            _contextPings.Clear(); _pingCadence.Clear(); _pingSequences.Clear();
            _pingLocalSequence = _pingRevision = _pingLastSeen = 0;
        }
    }
}
