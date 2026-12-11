using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Security
{
    /// <summary>
    /// Host-side lag compensation with a per-player hitbox history buffer and rewind-for-hit validation.
    /// The host records collider poses over time, rewinds target players to the shooter's perceived shot time,
    /// performs hit validation, then restores live poses.
    /// </summary>
    [DisallowMultipleComponent]
    public class HostLagCompensation : MonoBehaviour
    {
        [Header("History")]
        [SerializeField, Min(0.05f)] private float historyDurationSeconds = 1.0f;
        [SerializeField, Min(8)] private int maxSnapshotsPerPlayer = 128;
        [SerializeField, Min(0f)] private float maxRewindSeconds = 0.25f;
        [SerializeField] private bool drawDebug;

        private readonly Dictionary<int, PlayerHitboxHistory> _histories = new Dictionary<int, PlayerHitboxHistory>(16);
        private readonly List<Collider> _scratchColliders = new List<Collider>(32);
        private RaycastHit[] _raycastHits = new RaycastHit[64];
        private static HostLagCompensation _instance;

        /// <summary>Active instance, if any. Not required for use; provided for convenience.</summary>
        public static HostLagCompensation Instance => _instance;

        /// <summary>Maximum age, in seconds, kept in the history buffer.</summary>
        public float HistoryDurationSeconds
        {
            get => historyDurationSeconds;
            set => historyDurationSeconds = Mathf.Max(0.05f, value);
        }

        /// <summary>Maximum number of snapshots retained per player.</summary>
        public int MaxSnapshotsPerPlayer
        {
            get => maxSnapshotsPerPlayer;
            set => maxSnapshotsPerPlayer = Mathf.Max(8, value);
        }

        /// <summary>Maximum rewind distance allowed for hit validation.</summary>
        public float MaxRewindSeconds
        {
            get => maxRewindSeconds;
            set => maxRewindSeconds = Mathf.Max(0f, value);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Debug.LogWarning("[HostLagCompensation] Multiple instances detected; destroying the duplicate and keeping the first.");
                Destroy(gameObject);
                return;
            }

            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            ClearAllHistory();
        }

        /// <summary>
        /// Registers or replaces the collider set tracked for a player.
        /// </summary>
        public void RegisterPlayer(int playerId, IReadOnlyList<Collider> hitboxes)
        {
            if (hitboxes == null)
            {
                UnregisterPlayer(playerId);
                return;
            }

            if (!_histories.TryGetValue(playerId, out PlayerHitboxHistory history))
            {
                history = new PlayerHitboxHistory(maxSnapshotsPerPlayer);
                _histories.Add(playerId, history);
            }

            history.SetHitboxes(hitboxes);
            history.MaxSnapshots = maxSnapshotsPerPlayer;
        }

        /// <summary>
        /// Registers or replaces the collider set tracked for a player.
        /// </summary>
        public void RegisterPlayer(int playerId, IEnumerable<Collider> hitboxes)
        {
            if (hitboxes == null)
            {
                UnregisterPlayer(playerId);
                return;
            }

            _scratchColliders.Clear();
            foreach (Collider collider in hitboxes)
            {
                if (collider != null)
                {
                    _scratchColliders.Add(collider);
                }
            }

            RegisterPlayer(playerId, (IReadOnlyList<Collider>)_scratchColliders);
        }

        /// <summary>Stops tracking a player and discards their history.</summary>
        public void UnregisterPlayer(int playerId)
        {
            _histories.Remove(playerId);
        }

        /// <summary>Discards history for all tracked players.</summary>
        public void ClearAllHistory()
        {
            _histories.Clear();
            Array.Clear(_raycastHits, 0, _raycastHits.Length);
        }

        /// <summary>
        /// Records the current world poses of all registered hitboxes for a player.
        /// Call this on the host at a fixed cadence (for example, in FixedUpdate or after simulation).
        /// </summary>
        public void RecordSnapshot(int playerId, float serverTime)
        {
            if (!_histories.TryGetValue(playerId, out PlayerHitboxHistory history))
            {
                return;
            }

            history.MaxSnapshots = maxSnapshotsPerPlayer;
            history.Record(serverTime, historyDurationSeconds);

            if (drawDebug)
            {
                history.DrawDebug(serverTime);
            }
        }

        /// <summary>
        /// Records snapshots for all registered players using the same server timestamp.
        /// </summary>
        public void RecordAllSnapshots(float serverTime)
        {
            foreach (KeyValuePair<int, PlayerHitboxHistory> entry in _histories)
            {
                entry.Value.MaxSnapshots = maxSnapshotsPerPlayer;
                entry.Value.Record(serverTime, historyDurationSeconds);
            }
        }

        /// <summary>
        /// Attempts to rewind a single player to a historical server time. The returned scope restores live poses on dispose.
        /// </summary>
        public bool TryBeginRewind(int playerId, float shotServerTime, float currentServerTime, out RewindScope scope)
        {
            scope = default;
            if (!IsFinite(shotServerTime) || !IsFinite(currentServerTime)) return false;
            if (!_histories.TryGetValue(playerId, out PlayerHitboxHistory history))
            {
                return false;
            }

            float clampedShotTime = ClampShotTime(shotServerTime, currentServerTime);
            if (!HasRecentHistory(history, currentServerTime)) return false;
            if (!history.TryBuildSnapshot(clampedShotTime, out HitboxPose[] poses))
            {
                return false;
            }

            scope = RewindScope.CreateSingle(history, poses);
            scope.Apply();
            return true;
        }

        /// <summary>
        /// Rewinds all tracked players, or an explicit target subset, to a historical server time.
        /// Dispose the returned scope to restore live poses.
        /// </summary>
        public RewindScope BeginRewind(float shotServerTime, float currentServerTime, IReadOnlyCollection<int> targetPlayerIds = null)
        {
            if (!IsFinite(shotServerTime) || !IsFinite(currentServerTime)) return RewindScope.Create();
            float clampedShotTime = ClampShotTime(shotServerTime, currentServerTime);
            RewindScope scope = RewindScope.Create();

            if (targetPlayerIds == null)
            {
                foreach (KeyValuePair<int, PlayerHitboxHistory> entry in _histories)
                {
                    TryAddHistoryToScope(scope, entry.Value, clampedShotTime, currentServerTime);
                }
            }
            else
            {
                foreach (int playerId in targetPlayerIds)
                {
                    if (_histories.TryGetValue(playerId, out PlayerHitboxHistory history))
                    {
                        TryAddHistoryToScope(scope, history, clampedShotTime, currentServerTime);
                    }
                }
            }

            scope.Apply();
            return scope;
        }

        /// <summary>
        /// Validates a hitscan ray against rewound player hitboxes on the host.
        /// Rewinds targets, performs a physics raycast, restores poses, and returns the hit result.
        /// </summary>
        public bool ValidateHitscan(
            Ray ray,
            float maxDistance,
            float shotServerTime,
            float currentServerTime,
            out LagCompHitResult result,
            int layerMask = Physics.DefaultRaycastLayers,
            QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Collide,
            IReadOnlyCollection<int> targetPlayerIds = null,
            int ignoredPlayerId = int.MinValue)
        {
            result = default;

            if (!IsFinite(maxDistance) || maxDistance <= 0f || !IsFinite(shotServerTime) || !IsFinite(currentServerTime)
                || !IsFinite(ray.origin) || !IsFinite(ray.direction) || ray.direction.sqrMagnitude <= 0f)
            {
                return false;
            }

            float clampedShotTime = ClampShotTime(shotServerTime, currentServerTime);
            RewindScope scope = RewindScope.Create();

            try
            {
                if (targetPlayerIds == null)
                {
                    foreach (KeyValuePair<int, PlayerHitboxHistory> entry in _histories)
                    {
                        if (entry.Key == ignoredPlayerId)
                        {
                            continue;
                        }

                        TryAddHistoryToScope(scope, entry.Value, clampedShotTime, currentServerTime);
                    }
                }
                else
                {
                    foreach (int playerId in targetPlayerIds)
                    {
                        if (playerId == ignoredPlayerId)
                        {
                            continue;
                        }

                        if (_histories.TryGetValue(playerId, out PlayerHitboxHistory history))
                        {
                            TryAddHistoryToScope(scope, history, clampedShotTime, currentServerTime);
                        }
                    }
                }

                scope.Apply();
                SyncTransforms();

                int count;
                while (true)
                {
                    count = Physics.RaycastNonAlloc(ray, _raycastHits, maxDistance, layerMask, triggerInteraction);
                    if (count < _raycastHits.Length) break;
                    // A full NonAlloc buffer need not contain the nearest hit.
                    // Grow only on saturation; fail closed at the safety bound.
                    if (_raycastHits.Length >= 4096) return false;
                    Array.Resize(ref _raycastHits, _raycastHits.Length * 2);
                }
                RaycastHit hit = default;
                bool didHit = false;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit candidate = _raycastHits[i];
                    if (candidate.collider == null || ignoredPlayerId != int.MinValue
                        && _histories.TryGetValue(ignoredPlayerId, out PlayerHitboxHistory ignored)
                        && ignored.ContainsCollider(candidate.collider)) continue;
                    if (!didHit || candidate.distance < hit.distance)
                    {
                        hit = candidate;
                        didHit = true;
                    }
                }
                if (!didHit)
                {
                    return false;
                }

                int hitPlayerId = FindPlayerIdForCollider(hit.collider);
                if (targetPlayerIds != null)
                {
                    bool eligible = false;
                    foreach (int id in targetPlayerIds)
                        if (id == hitPlayerId) { eligible = true; break; }
                    if (!eligible) return false;
                }
                result = new LagCompHitResult
                {
                    isValid = hitPlayerId != int.MinValue && scope.ContainsCollider(hit.collider),
                    playerId = hitPlayerId,
                    collider = hit.collider,
                    point = hit.point,
                    normal = hit.normal,
                    distance = hit.distance,
                    shotServerTime = shotServerTime,
                    validatedServerTime = clampedShotTime
                };

                return result.isValid;
            }
            finally
            {
                scope.Dispose();
                SyncTransforms();
            }
        }

        /// <summary>
        /// Returns true if a player has any recorded history.
        /// </summary>
        public bool HasHistory(int playerId)
        {
            return _histories.TryGetValue(playerId, out PlayerHitboxHistory history) && history.Count > 0;
        }

        /// <summary>
        /// Gets the oldest and newest snapshot times for a player.
        /// </summary>
        public bool TryGetHistoryBounds(int playerId, out float oldestServerTime, out float newestServerTime)
        {
            oldestServerTime = 0f;
            newestServerTime = 0f;

            if (!_histories.TryGetValue(playerId, out PlayerHitboxHistory history))
            {
                return false;
            }

            return history.TryGetBounds(out oldestServerTime, out newestServerTime);
        }

        private bool HasRecentHistory(PlayerHitboxHistory history, float currentServerTime) =>
            history.TryGetBounds(out _, out float newest) && newest >= currentServerTime - Mathf.Max(0f, maxRewindSeconds);

        private void TryAddHistoryToScope(RewindScope scope, PlayerHitboxHistory history, float shotServerTime, float currentServerTime)
        {
            if (history == null || !HasRecentHistory(history, currentServerTime))
            {
                return;
            }

            if (history.TryBuildSnapshot(shotServerTime, out HitboxPose[] poses))
            {
                scope.Add(history, poses);
            }
        }

        private float ClampShotTime(float shotServerTime, float currentServerTime)
        {
            float clamped = shotServerTime;
            float minTime = currentServerTime - Mathf.Max(0f, maxRewindSeconds);

            if (clamped > currentServerTime)
            {
                clamped = currentServerTime;
            }

            if (clamped < minTime)
            {
                clamped = minTime;
            }

            return clamped;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);

        private int FindPlayerIdForCollider(Collider collider)
        {
            if (collider == null)
            {
                return int.MinValue;
            }

            foreach (KeyValuePair<int, PlayerHitboxHistory> entry in _histories)
            {
                if (entry.Value.ContainsCollider(collider))
                {
                    return entry.Key;
                }
            }

            return int.MinValue;
        }

        private static void SyncTransforms()
        {
            Physics.SyncTransforms();
        }

        /// <summary>Result of a host rewind hit validation.</summary>
        public struct LagCompHitResult
        {
            public bool isValid;
            public int playerId;
            public Collider collider;
            public Vector3 point;
            public Vector3 normal;
            public float distance;
            public float shotServerTime;
            public float validatedServerTime;
        }

        /// <summary>
        /// Disposable rewind handle. Apply rewinds target hitboxes; Dispose restores their live poses.
        /// </summary>
        public sealed class RewindScope : IDisposable
        {
            private readonly List<RewindEntry> _entries = new List<RewindEntry>(8);
            private bool _applied;
            private bool _disposed;

            public bool IsApplied => _applied;
            public int TargetCount => _entries.Count;

            internal static RewindScope Create()
            {
                return new RewindScope();
            }

            internal static RewindScope CreateSingle(PlayerHitboxHistory history, HitboxPose[] poses)
            {
                RewindScope scope = new RewindScope();
                scope.Add(history, poses);
                return scope;
            }

            internal void Add(PlayerHitboxHistory history, HitboxPose[] poses)
            {
                if (_disposed || history == null || poses == null || poses.Length == 0)
                {
                    return;
                }

                _entries.Add(new RewindEntry(history, poses));
            }

            internal bool ContainsCollider(Collider collider)
            {
                foreach (RewindEntry entry in _entries)
                    if (entry.ContainsCollider(collider)) return true;
                return false;
            }

            internal void Apply()
            {
                if (_applied || _disposed)
                {
                    return;
                }

                for (int i = 0; i < _entries.Count; i++)
                {
                    _entries[i].CaptureOriginal();
                    _entries[i].ApplyRewind();
                }

                _applied = _entries.Count > 0;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                for (int i = _entries.Count - 1; i >= 0; i--)
                {
                    _entries[i].Restore();
                }

                _entries.Clear();
                _applied = false;
                _disposed = true;
            }

            private sealed class RewindEntry
            {
                private readonly PlayerHitboxHistory _history;
                private readonly HitboxPose[] _rewindPoses;
                private HitboxPose[] _originalPoses;

                public RewindEntry(PlayerHitboxHistory history, HitboxPose[] rewindPoses)
                {
                    _history = history;
                    _rewindPoses = rewindPoses;
                }

                public void CaptureOriginal()
                {
                    _originalPoses = _history.CaptureCurrentPoses();
                }

                public bool ContainsCollider(Collider collider) => _history.ContainsCollider(collider);

                public void ApplyRewind()
                {
                    PlayerHitboxHistory.ApplyPoses(_rewindPoses);
                }

                public void Restore()
                {
                    if (_originalPoses != null)
                    {
                        PlayerHitboxHistory.ApplyPoses(_originalPoses);
                    }
                }
            }
        }

        internal readonly struct HitboxPose
        {
            public readonly Collider Collider;
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;

            public HitboxPose(Collider collider, Vector3 position, Quaternion rotation)
            {
                Collider = collider;
                Position = position;
                Rotation = rotation;
            }
        }

        private sealed class HitboxSnapshot
        {
            public float ServerTime;
            public HitboxPose[] Poses;

            public HitboxSnapshot(float serverTime, HitboxPose[] poses)
            {
                ServerTime = serverTime;
                Poses = poses;
            }
        }

        internal sealed class PlayerHitboxHistory
        {
            private readonly List<Collider> _hitboxes = new List<Collider>(8);
            private readonly List<HitboxSnapshot> _snapshots = new List<HitboxSnapshot>(128);
            private readonly Stack<HitboxSnapshot> _recycled = new Stack<HitboxSnapshot>();

            public int MaxSnapshots;

            public int Count => _snapshots.Count;

            public PlayerHitboxHistory(int maxSnapshots)
            {
                MaxSnapshots = Mathf.Max(8, maxSnapshots);
            }

            public void SetHitboxes(IReadOnlyList<Collider> hitboxes)
            {
                _hitboxes.Clear();
                _snapshots.Clear();
                _recycled.Clear();
                for (int i = 0; i < hitboxes.Count; i++)
                {
                    Collider collider = hitboxes[i];
                    if (collider != null && !_hitboxes.Contains(collider))
                    {
                        _hitboxes.Add(collider);
                    }
                }
            }

            public void Record(float serverTime, float historyDurationSeconds)
            {
                if (_hitboxes.Count == 0 || !IsFinite(serverTime))
                {
                    return;
                }

                if (_snapshots.Count > 0)
                {
                    HitboxSnapshot last = _snapshots[_snapshots.Count - 1];
                    if (serverTime < last.ServerTime) return;
                    if (last.ServerTime == serverTime)
                    {
                        last.Poses = CaptureCurrentPoses(last.Poses);
                        return;
                    }
                }

                Prune(serverTime, historyDurationSeconds);
                // Reuse an expired slot before taking the next sample, not one
                // frame later; normal fixed-cadence recording allocates only at warmup.
                while (_snapshots.Count >= Mathf.Max(8, MaxSnapshots))
                {
                    _recycled.Push(_snapshots[0]);
                    _snapshots.RemoveAt(0);
                }
                HitboxSnapshot sample = _recycled.Count > 0 ? _recycled.Pop() : new HitboxSnapshot(0, null);
                sample.ServerTime = serverTime;
                sample.Poses = CaptureCurrentPoses(sample.Poses);
                if (sample.Poses.Length == 0) { _recycled.Push(sample); return; }
                _snapshots.Add(sample);
                TrimToMax();
            }

            public bool TryGetBounds(out float oldest, out float newest)
            {
                if (_snapshots.Count == 0)
                {
                    oldest = 0f;
                    newest = 0f;
                    return false;
                }

                oldest = _snapshots[0].ServerTime;
                newest = _snapshots[_snapshots.Count - 1].ServerTime;
                return true;
            }

            public bool TryBuildSnapshot(float shotServerTime, out HitboxPose[] poses)
            {
                poses = null;
                if (_snapshots.Count == 0 || !IsFinite(shotServerTime))
                {
                    return false;
                }

                // Fail closed when the shot predates the retained history instead of silently
                // validating against the oldest (possibly much newer) snapshot.
                if (shotServerTime < _snapshots[0].ServerTime - 0.001f)
                {
                    return false;
                }

                if (shotServerTime <= _snapshots[0].ServerTime)
                {
                    poses = ClonePoses(_snapshots[0].Poses);
                    return poses.Length > 0;
                }

                HitboxSnapshot last = _snapshots[_snapshots.Count - 1];
                if (shotServerTime >= last.ServerTime)
                {
                    poses = ClonePoses(last.Poses);
                    return poses.Length > 0;
                }

                for (int i = 0; i < _snapshots.Count - 1; i++)
                {
                    HitboxSnapshot a = _snapshots[i];
                    HitboxSnapshot b = _snapshots[i + 1];
                    if (shotServerTime < a.ServerTime || shotServerTime > b.ServerTime)
                    {
                        continue;
                    }

                    float span = b.ServerTime - a.ServerTime;
                    float t = span > 0.0001f ? Mathf.Clamp01((shotServerTime - a.ServerTime) / span) : 0f;
                    poses = InterpolatePoses(a.Poses, b.Poses, t);
                    return poses.Length > 0;
                }

                poses = ClonePoses(last.Poses);
                return poses.Length > 0;
            }

            public bool ContainsCollider(Collider collider)
            {
                for (int i = 0; i < _hitboxes.Count; i++)
                {
                    if (_hitboxes[i] == collider)
                    {
                        return true;
                    }
                }

                return false;
            }

            public HitboxPose[] CaptureCurrentPoses() => CaptureCurrentPoses(null);

            private HitboxPose[] CaptureCurrentPoses(HitboxPose[] reusable)
            {
                int validCount = 0;
                for (int i = 0; i < _hitboxes.Count; i++)
                {
                    if (IsColliderValid(_hitboxes[i]))
                    {
                        validCount++;
                    }
                }

                if (validCount == 0)
                {
                    return Array.Empty<HitboxPose>();
                }

                HitboxPose[] poses = reusable != null && reusable.Length == validCount ? reusable : new HitboxPose[validCount];
                int writeIndex = 0;
                for (int i = 0; i < _hitboxes.Count; i++)
                {
                    Collider collider = _hitboxes[i];
                    if (!IsColliderValid(collider))
                    {
                        continue;
                    }

                    Transform transform = collider.transform;
                    poses[writeIndex++] = new HitboxPose(collider, transform.position, transform.rotation);
                }

                return poses;
            }

            public void DrawDebug(float serverTime)
            {
                if (_snapshots.Count == 0)
                {
                    return;
                }

                HitboxSnapshot snapshot = _snapshots[_snapshots.Count - 1];
                Color color = Color.Lerp(Color.yellow, Color.red, Mathf.PingPong(serverTime, 1f));
                for (int i = 0; i < snapshot.Poses.Length; i++)
                {
                    if (snapshot.Poses[i].Collider != null)
                    {
                        Debug.DrawRay(snapshot.Poses[i].Position, Vector3.up * 0.1f, color, 0.1f);
                    }
                }
            }

            public static void ApplyPoses(HitboxPose[] poses)
            {
                if (poses == null)
                {
                    return;
                }

                for (int i = 0; i < poses.Length; i++)
                {
                    Collider collider = poses[i].Collider;
                    if (!IsColliderValid(collider))
                    {
                        continue;
                    }

                    Transform transform = collider.transform;
                    transform.SetPositionAndRotation(poses[i].Position, poses[i].Rotation);
                }
            }

            private void Prune(float serverTime, float historyDurationSeconds)
            {
                float minTime = serverTime - Mathf.Max(0.05f, historyDurationSeconds);
                int removeCount = 0;
                for (int i = 0; i < _snapshots.Count; i++)
                {
                    if (_snapshots[i].ServerTime >= minTime)
                    {
                        break;
                    }

                    removeCount++;
                }

                if (removeCount > 0)
                {
                    // Keep one older snapshot for interpolation across the window edge when possible.
                    int startRemove = removeCount > 1 ? removeCount - 1 : 0;
                    int count = removeCount > 1 ? removeCount - 1 : 0;
                    if (count > 0)
                    {
                        for (int i = 0; i < count; i++) _recycled.Push(_snapshots[i]);
                        _snapshots.RemoveRange(0, count);
                    }
                }
            }

            private void TrimToMax()
            {
                int max = Mathf.Max(8, MaxSnapshots);
                int excess = _snapshots.Count - max;
                if (excess > 0)
                {
                    for (int i = 0; i < excess; i++) _recycled.Push(_snapshots[i]);
                    _snapshots.RemoveRange(0, excess);
                }
            }

            private static bool IsColliderValid(Collider collider)
            {
                return collider != null && collider.transform != null;
            }

            private static HitboxPose[] ClonePoses(HitboxPose[] source)
            {
                if (source == null || source.Length == 0)
                {
                    return Array.Empty<HitboxPose>();
                }

                HitboxPose[] clone = new HitboxPose[source.Length];
                Array.Copy(source, clone, source.Length);
                return clone;
            }

            private static HitboxPose[] InterpolatePoses(HitboxPose[] from, HitboxPose[] to, float t)
            {
                if (from == null || from.Length == 0)
                {
                    return ClonePoses(to);
                }

                if (to == null || to.Length == 0)
                {
                    return ClonePoses(from);
                }

                HitboxPose[] result = new HitboxPose[from.Length];
                int count = 0;

                for (int i = 0; i < from.Length; i++)
                {
                    Collider collider = from[i].Collider;
                    if (collider == null)
                    {
                        continue;
                    }

                    int toIndex = FindPoseIndex(to, collider);
                    if (toIndex < 0)
                    {
                        result[count++] = from[i];
                        continue;
                    }

                    Vector3 position = Vector3.Lerp(from[i].Position, to[toIndex].Position, t);
                    Quaternion rotation = Quaternion.Slerp(from[i].Rotation, to[toIndex].Rotation, t);
                    result[count++] = new HitboxPose(collider, position, rotation);
                }

                if (count == result.Length)
                {
                    return result;
                }

                HitboxPose[] trimmed = new HitboxPose[count];
                Array.Copy(result, trimmed, count);
                return trimmed;
            }

            private static int FindPoseIndex(HitboxPose[] poses, Collider collider)
            {
                for (int i = 0; i < poses.Length; i++)
                {
                    if (ReferenceEquals(poses[i].Collider, collider))
                    {
                        return i;
                    }
                }

                return -1;
            }
        }
    }
}
