using CS2Prototype.Multiplayer;
using UnityEngine;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        private const float C4PickupRange = 1.6f;
        private int _c4Revision;
        private int _c4GroundCacheRound = -1;
        private int _c4GroundCacheCarrier = -1;
        private bool _c4GroundCached;
        private float _c4NextGroundSample;
        private Vector3 _c4LastGrounded;
        private readonly RaycastHit[] _c4Hits = new RaycastHit[16];

        // Position and ownership come only from the host and its admitted player records.
        private bool TryGetOnlinePlayerPose(OnlineMultiplayerManager net, int peer, out Vector3 feet,
            out bool aliveT, out Transform playerRoot)
        {
            feet = default;
            aliveT = false;
            playerRoot = null;
            if (peer <= 0) return false;
            if (peer == net.LocalPeerId)
            {
                if (_playerMovement == null || net.LocalTeam != "T") return false;
                playerRoot = _playerMovement.transform;
                feet = playerRoot.position;
                aliveT = _playerHealth != null && !_playerHealth.IsDead;
                return true;
            }
            if (!net.RemotePlayers.TryGetValue(peer, out var avatar) || avatar == null || avatar.team != "T")
                return false;
            playerRoot = avatar.transform;
            feet = avatar.LastNetworkPosition;
            // A reserved but disconnected peer still has a roster entry and a
            // cached position. It cannot hold, pick up or plant the objective.
            aliveT = avatar.gameObject.activeInHierarchy && avatar.isAlive && avatar.health > 0f;
            return true;
        }

        internal void DropOnlineC4ForSuspendedPeer(OnlineMultiplayerManager net, int peer)
        {
            if (peer > 0 && _onlineBombCarrierPeerId == peer)
                TickHostOnlineC4(net, peer);
        }

        private void CacheOnlineC4Ground(Vector3 feet)
        {
            int count = Physics.RaycastNonAlloc(feet + Vector3.up * 1.25f, Vector3.down,
                _c4Hits, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _c4Hits[i];
                if (hit.distance >= closest || hit.normal.y < .48f || hit.collider == null ||
                    hit.collider.GetComponentInParent<RemotePlayerAvatar>() != null ||
                    (_playerMovement != null && hit.collider.transform.IsChildOf(_playerMovement.transform)))
                    continue;
                _c4LastGrounded = hit.point;
                _c4GroundCached = true;
                closest = hit.distance;
            }
        }

        private void TickHostOnlineC4(OnlineMultiplayerManager net, int departingPeer = -1)
        {
            if (net == null || !net.IsHost || !_roundActive || _onlineIsWarmup || _onlineRoundEnded ||
                _plantedBomb != null || RoundNumber <= 0) return;

            if (_onlineBombCarrierPeerId > 0)
            {
                int carrier = _onlineBombCarrierPeerId;
                if (_c4GroundCacheRound != RoundNumber || _c4GroundCacheCarrier != carrier)
                {
                    _c4GroundCacheRound = RoundNumber;
                    _c4GroundCacheCarrier = carrier;
                    _c4GroundCached = false;
                    _c4NextGroundSample = 0f;
                }
                bool known = TryGetOnlinePlayerPose(net, carrier, out var feet, out bool alive, out _);
                if (known && (alive || !_onlineIsFreeze) &&
                    (!alive || departingPeer == carrier || Time.unscaledTime >= _c4NextGroundSample))
                {
                    _c4NextGroundSample = Time.unscaledTime + .125f;
                    CacheOnlineC4Ground(feet);
                }
                if (departingPeer != carrier && (_onlineIsFreeze || (known && alive))) return;
                Vector3 drop = _c4GroundCached ? _c4LastGrounded :
                    known ? feet : tSpawnPoint != null ? tSpawnPoint.position : Vector3.zero;
                _onlineBombCarrierPeerId = -1;
                SpawnLooseRadarC4(drop);
                PublishOnlineC4(net);
                // Let the package exist before considering anyone for pickup.
                return;
            }

            if (_onlineIsFreeze || !TryGetRadarDroppedC4(out var dropped)) return;
            int bestPeer = -1;
            float bestDistance = C4PickupRange * C4PickupRange;
            CheckOnlineC4Pickup(net, net.LocalPeerId, dropped, ref bestPeer, ref bestDistance);
            foreach (var pair in net.RemotePlayers)
                if (pair.Key != departingPeer)
                    CheckOnlineC4Pickup(net, pair.Key, dropped, ref bestPeer, ref bestDistance);
            if (bestPeer <= 0) return;

            _onlineBombCarrierPeerId = bestPeer;
            ClearLooseRadarC4();
            PublishOnlineC4(net);
            if (bestPeer == net.LocalPeerId) NotifyOnlineC4Pickup();
        }

        internal static bool PreferOnlineC4Pickup(float distance, int peer, float bestDistance, int bestPeer) =>
            distance < bestDistance || (bestPeer > 0 && distance == bestDistance && peer < bestPeer);

        private void CheckOnlineC4Pickup(OnlineMultiplayerManager net, int peer, Vector3 dropped,
            ref int bestPeer, ref float bestDistance)
        {
            if (!TryGetOnlinePlayerPose(net, peer, out var feet, out bool alive, out var root) || !alive) return;
            float distance = (feet - dropped).sqrMagnitude;
            if (!PreferOnlineC4Pickup(distance, peer, bestDistance, bestPeer)) return;
            Vector3 origin = feet + Vector3.up * .6f;
            Vector3 delta = dropped + Vector3.up * .18f - origin;
            int count = Physics.RaycastNonAlloc(origin, delta.normalized, _c4Hits, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // Treat saturated queries conservatively instead of allowing pickup through geometry.
            if (count == _c4Hits.Length) return;
            for (int i = 0; i < count; i++)
                if (_c4Hits[i].collider != null && !_c4Hits[i].collider.transform.IsChildOf(root)) return;
            bestPeer = peer;
            bestDistance = distance;
        }

        private void NotifyOnlineC4Pickup()
        {
            _hud?.ShowWarningToast("VOCÊ PEGOU A C4", new Color(1f, .72f, .25f), 2f);
        }

        private void PublishOnlineC4(OnlineMultiplayerManager net, int peer = -1)
        {
            if (peer <= 0) ++_c4Revision;
            bool loose = TryGetRadarDroppedC4(out var position);
            net.SendOnlineC4State(peer, RoundNumber, _c4Revision,
                loose ? -1 : _onlineBombCarrierPeerId, loose, loose ? position : Vector3.zero);
        }

        internal void ReceiveOnlineC4State(int round, int revision, int carrier, bool loose, Vector3 position)
        {
            var net = OnlineMultiplayerManager.Instance;
            if (!IsOnlineMatch || net == null || net.IsHost || !_roundActive || _onlineIsWarmup ||
                _onlineRoundEnded || _plantedBomb != null || round != RoundNumber || revision < _c4Revision)
                return;
            bool pickedUp = !loose && carrier == net.LocalPeerId && _onlineBombCarrierPeerId != carrier;
            _c4Revision = revision;
            _onlineBombCarrierPeerId = carrier;
            if (loose)
            {
                if (_looseRadarC4 == null || (_looseRadarPosition - position).sqrMagnitude > .0004f)
                    SpawnLooseRadarC4(position);
            }
            else ClearLooseRadarC4();
            if (pickedUp) NotifyOnlineC4Pickup();
        }

        internal bool TryAcceptOnlineC4Plant(int round, int peer, string site, out Vector3 approvedPosition)
        {
            approvedPosition = default;
            var net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsHost || !IsOnlineMatch || !_roundActive || _onlineIsWarmup ||
                _onlineIsFreeze || _onlineRoundEnded || _plantedBomb != null || round != RoundNumber ||
                peer != _onlineBombCarrierPeerId ||
                !TryGetOnlinePlayerPose(net, peer, out var feet, out bool alive, out _) || !alive)
                return false;

            Transform target = site == "A" ? bombSiteA :
                site == "B" && CurrentGameMode != GameMode.Wingman ? bombSiteB : null;
            if (target == null || !BombInteractionRules.InSite(feet,target.position) ||
                !_hostObjectiveHolds.TryGetValue(peer,out var hold) || hold.Round != round || !hold.Plant || hold.Site != site ||
                !hold.IsActiveAt(Time.unscaledTimeAsDouble,feet) || hold.ProgressAt(Time.unscaledTimeAsDouble) < 1 ||
                !HostObjectiveEligible(peer,true,site,out _)) return false;
            approvedPosition = feet;
            return true;
        }
    }
}
