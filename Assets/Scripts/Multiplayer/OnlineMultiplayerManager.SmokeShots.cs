using System;
using System.Collections.Generic;
using System.Net;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Weapons;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private sealed class SmokeIntent
        {
            internal PeerInfo Owner;
            internal int LastSequence;
            internal double NextAt;
            internal int ConsumedShot;
        }

        private readonly Dictionary<int, SmokeIntent> _smokeIntentByPeer = new();
        private int _smokeLocalSequence, _smokeBroadcastSequence, _smokeLastBroadcast;
        private double _smokeNextLocalAt;
        private const double SmokeShotSpacing = .085d;
        internal const float SmokeShotMaxTravel = 90f;

        private void ResetSmokeShots()
        {
            _smokeIntentByPeer.Clear();
            _smokeLocalSequence = _smokeBroadcastSequence = _smokeLastBroadcast = 0;
            _smokeNextLocalAt = 0d;
        }

        // Presentation only: this does not validate damage or grant weapon/ammo authority.
        internal void SubmitSmokeShot(GameManager game, Vector3 localOrigin, Vector3 direction, float localRange)
        {
            if (!SupportsHostGameplaySync || !IsJoined || !GrenadeSmoke.HasActive || game == null ||
                !game.IsUtilityRoundLive(game.RoundNumber) || _smokeLocalSequence >= int.MaxValue ||
                !TryNormalizeSmokeAim(direction, out direction)) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _smokeNextLocalAt) return;
            _smokeNextLocalAt = now + SmokeShotSpacing;
            if (IsHost)
            {
                if (_playerHealth != null && !_playerHealth.IsDead)
                    BroadcastSmokeTrace(game.RoundNumber, localOrigin, direction, Mathf.Min(localRange, SmokeShotMaxTravel),
                        _playerHealth.transform);
            }
            else if (IsClient && _hostEndPoint != null)
            {
                // The client submits intent only; never an origin, reach, endpoint, or effect.
                SendRawUdp(_hostEndPoint, FormattableString.Invariant(
                    $"SMOKE_SHOT_REQ|{game.RoundNumber}|{++_smokeLocalSequence}|{direction.x:F4}|{direction.y:F4}|{direction.z:F4}"));
            }
        }

        private bool ReadSmokeShotPacket(IPEndPoint sender, string[] p, string command)
        {
            if (command != "SMOKE_SHOT_REQ" && command != "SMOKE_SHOT_FX") return false;
            if (!SupportsHostGameplaySync || !IsJoined || !Int(p, 1, 0, 100, out int round)) return true;
            if (command == "SMOKE_SHOT_FX")
            {
                if (!IsHost && IsClient && sender.Equals(_hostEndPoint) && p.Length == 9 &&
                    Int(p, 2, 1, int.MaxValue, out int id) && id > _smokeLastBroadcast &&
                    Vec(p, 3, 1600f, out var from) && Vec(p, 6, 1600f, out var to) &&
                    (to - from).sqrMagnitude <= (SmokeShotMaxTravel + .02f) * (SmokeShotMaxTravel + .02f))
                {
                    var game = FindFirstObjectByType<GameManager>();
                    if (game != null && game.IsUtilityRoundLive(round))
                    {
                        _smokeLastBroadcast = id;
                        GrenadeSmoke.ApplySmokeShotPath(from, to);
                    }
                }
                return true;
            }

            if (!IsHost || p.Length != 6 || !GrenadeSmoke.HasActive ||
                !Int(p, 2, 1, int.MaxValue, out int request) || !Vec(p, 3, 1.001f, out var aim)) return true;
            int peerId = GetPeerIdByEndpoint(sender);
            if (peerId <= 1 || !RemotePlayers.TryGetValue(peerId, out var actor) || actor == null ||
                !actor.isAlive || !float.IsFinite(actor.health) || actor.health <= 0f) return true;
            PeerInfo peer;
            lock (_netLock) _hostPeers.TryGetValue(peerId, out peer);
            if (peer == null || !sender.Equals(peer.endPoint) || peer.lastStateMs <= 0 ||
                NowMs() - peer.lastStateMs > 2500) return true;
            if (!_smokeIntentByPeer.TryGetValue(peerId, out var track) || track.Owner != peer)
            {
                if (_smokeIntentByPeer.Count >= 32)
                {
                    int stale = 0;
                    lock (_netLock)
                        foreach (var old in _smokeIntentByPeer)
                            if (!_hostPeers.TryGetValue(old.Key, out var tracked) || tracked != old.Value.Owner)
                            {
                                stale = old.Key;
                                break;
                            }
                    if (stale == 0) return true;
                    _smokeIntentByPeer.Remove(stale);
                }
                _smokeIntentByPeer[peerId] = track = new SmokeIntent { Owner = peer };
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (!SmokeIntentMayAdvance(request, track.LastSequence, now, track.NextAt)) return true;
            track.LastSequence = request;
            track.NextAt = now + SmokeShotSpacing;
            var match = FindFirstObjectByType<GameManager>();
            if (match == null || !match.IsUtilityRoundLive(round) ||
                !SmokeAimMatchesYaw(aim, actor.SmokeShotPoseYaw, out aim)) return true;
            // Proof of fire: a smoke hole is a real world effect, so it must be
            // paid for with a host-confirmed shot. AcceptRoomShot already
            // consumed one magazine round host-side (none left, no effect);
            // bind each accepted request to that shot exactly once.
            if (!HasRoomRuntime || !_roomActors.TryGetValue(peerId, out var authority) ||
                !authority.State.Alive || authority.State.round != round ||
                authority.State.weapon == (int)WeaponId.Knife || authority.LastShot <= 0 ||
                authority.LastShot == track.ConsumedShot ||
                now - authority.LastShotAt > 1d || authority.LastShotAt - now > .25d) return true;
            track.ConsumedShot = authority.LastShot;
            // Peer position comes from the admission gate and accepted movement, not the shot packet.
            Vector3 origin = peer.lastValidPos + Vector3.up * (actor.SmokeShotPoseCrouched ? 1.00f : 1.55f);
            BroadcastSmokeTrace(round, origin, aim, SmokeShotMaxTravel, actor.transform);
            return true;
        }

        internal static bool SmokeIntentMayAdvance(int sequence, int previous, double now, double next) =>
            sequence > previous && double.IsFinite(now) && now >= next;

        internal static bool SmokeAimMatchesYaw(Vector3 direction, float yaw, out Vector3 result)
        {
            result = default;
            if (!float.IsFinite(yaw) || !TryNormalizeSmokeAim(direction, out var aim)) return false;
            float heading = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            // Pose/yaw samples arrive independently of fire input; tolerate a
            // fast flick without accepting an unconstrained backwards effect.
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) > 65f) return false;
            result = aim;
            return true;
        }

        private static bool TryNormalizeSmokeAim(Vector3 direction, out Vector3 result)
        {
            result = default;
            float size = direction.sqrMagnitude;
            if (!float.IsFinite(size) || size < .92f || size > 1.02f) return false;
            result = direction / Mathf.Sqrt(size);
            return Mathf.Abs(result.y) < .996f;
        }

        private void BroadcastSmokeTrace(int round, Vector3 origin, Vector3 aim, float range, Transform shooter)
        {
            if (_smokeBroadcastSequence >= int.MaxValue || !GrenadeSmoke.TryClipSmokeShot(origin, aim, range, shooter, out var end))
                return;
            // Quantize identically to the wire before applying locally.
            origin = QuantizeSmokePoint(origin);
            end = QuantizeSmokePoint(end);
            if (!GrenadeSmoke.ApplySmokeShotPath(origin, end)) return;
            BroadcastReliableFromHost(FormattableString.Invariant(
                $"SMOKE_SHOT_FX|{round}|{++_smokeBroadcastSequence}|{origin.x:F3}|{origin.y:F3}|{origin.z:F3}|{end.x:F3}|{end.y:F3}|{end.z:F3}"));
        }

        private static Vector3 QuantizeSmokePoint(Vector3 v) =>
            new Vector3(Mathf.Round(v.x * 1000f), Mathf.Round(v.y * 1000f), Mathf.Round(v.z * 1000f)) * .001f;
    }
}
