using System;
using UnityEngine;
using Random = UnityEngine.Random;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Weapons;

namespace CS2Prototype.AI
{
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(HealthSystem))]
    public class BotAI : MonoBehaviour
    {
        public static readonly System.Collections.Generic.List<BotAI> ActiveBots = new System.Collections.Generic.List<BotAI>(16);

        [Header("Navigation & Sight")]
        public float patrolSpeed = 3.2f;
        public float chaseSpeed = 4.4f;
        public float sightRange = 55f;
        public float sightFov = 120f;
        public float preferredCombatDistance = 12f;
        public LayerMask sightMask = ~0;

        [Header("Combat")]
        public float fireInterval = 0.52f;
        public float botDamage = 14f;
        public float aimInaccuracyDeg = 3.5f;

        [Header("Defuse Gamemode")]
        public bool isBombCarrier;
        public Transform targetBombsite;
        public string targetSiteName = "A";
        public Action<Vector3, string> OnBombPlantedByBot;
        private bool _hasPlanted;

        private CharacterController _cc;
        private HealthSystem _health;
        private Transform _playerTarget;
        private HealthSystem _playerHealth;
        private ProceduralAudio _audio;
        private Transform[] _waypoints;

        private int _currentWaypointIndex;
        private float _nextFireTime;
        private float _strafeDir = 1f;
        private float _nextStrafeSwitchTime;
        private float _verticalVelocity;
        private bool _isDead;
        private string _botName;
        private Vector3 _lastCheckPos;
        private float _stuckTimer;
        private float _nextTargetLookup;
        private RaycastHit[] _raycastHits = new RaycastHit[24];

        public void Initialize(string botName, Transform[] waypoints, Transform playerTarget)
        {
            _botName = botName;
            gameObject.name = botName;
            _waypoints = waypoints;
            _playerTarget = playerTarget;
            _playerHealth = _playerTarget != null ? _playerTarget.GetComponent<HealthSystem>() : null;
            _nextTargetLookup = Time.time;

            if (_waypoints != null && _waypoints.Length > 0)
            {
                _currentWaypointIndex = Random.Range(0, _waypoints.Length);
            }
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _health = GetComponent<HealthSystem>();
            _audio = FindFirstObjectByType<ProceduralAudio>();
            _health.OnDied += HandleDied;
        }

        private void OnEnable()
        {
            if (!ActiveBots.Contains(this)) ActiveBots.Add(this);
        }

        private void OnDisable()
        {
            ActiveBots.Remove(this);
        }

        private void OnDestroy()
        {
            ActiveBots.Remove(this);
            if (_health != null) _health.OnDied -= HandleDied;
        }

        private void Update()
        {
            if (_isDead) return;

            if (_playerTarget == null && Time.time >= _nextTargetLookup)
            {
                _nextTargetLookup = Time.time + Random.Range(0.2f, 0.4f);
                GameObject playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null)
                {
                    _playerTarget = playerObj.transform;
                    _playerHealth = playerObj.GetComponent<HealthSystem>();
                }
            }

            bool seesPlayer = CanSeePlayer();
            if (seesPlayer)
            {
                EngagePlayer();
            }
            else if (isBombCarrier && !_hasPlanted && targetBombsite != null)
            {
                MoveToPlantSite();
            }
            else
            {
                Patrol();
            }
        }

        private void MoveToPlantSite()
        {
            Vector3 toSite = targetBombsite.position - transform.position;
            toSite.y = 0f;
            if (toSite.magnitude < 3.0f)
            {
                _hasPlanted = true;
                isBombCarrier = false;
                OnBombPlantedByBot?.Invoke(transform.position, targetSiteName);
                return;
            }

            Vector3 dir = ApplyObstacleAvoidance(toSite.normalized);
            RotateTowards(dir, 8f);
            ApplyGravityAndMove(dir * chaseSpeed);
        }

        private bool CanSeePlayer()
        {
            if (_playerTarget == null || (_playerHealth != null && _playerHealth.IsDead)) return false;

            Vector3 eyePos = transform.position + Vector3.up * 1.55f;
            Vector3 targetPos = _playerTarget.position + Vector3.up * 1.35f;
            Vector3 toPlayer = targetPos - eyePos;
            float sqDistance = toPlayer.sqrMagnitude;
            if (sqDistance > sightRange * sightRange || sqDistance <= 1e-8f) return false;
            float dist = Mathf.Sqrt(sqDistance);
            Vector3 direction = toPlayer / dist;
            if (dist > 5f && Vector3.Dot(transform.forward, direction) <
                Mathf.Cos(Mathf.Clamp(sightFov * .5f, 0f, 180f) * Mathf.Deg2Rad))
                return false;
            return TryNearestOtherHit(eyePos, direction, dist, out RaycastHit hit) &&
                IsPlayer(hit.collider.transform);
        }

        private bool IsPlayer(Transform candidate) =>
            candidate == _playerTarget || candidate.IsChildOf(_playerTarget);

        private bool TryNearestOtherHit(Vector3 origin, Vector3 direction, float maxDistance, out RaycastHit nearest)
        {
            var hits = _raycastHits;
            int count = Physics.RaycastNonAlloc(origin, direction, hits, maxDistance, sightMask, QueryTriggerInteraction.Ignore);
            // Grow once for a dense scene. Keep the exact fallback for truly
            // saturated queries; silently dropping colliders changes occlusion.
            while (count == hits.Length && hits.Length < 128)
            {
                _raycastHits = hits = new RaycastHit[Mathf.Min(128, hits.Length * 2)];
                count = Physics.RaycastNonAlloc(origin, direction, hits, maxDistance, sightMask, QueryTriggerInteraction.Ignore);
            }
            // A full buffer can omit the closest collider. Keep exact occlusion in that rare case.
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(origin, direction, maxDistance, sightMask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            nearest = default;
            float bestDistance = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                var collider = hit.collider;
                if (collider == null || hit.distance >= bestDistance) continue;
                Transform candidate = collider.transform;
                if (candidate == transform || candidate.IsChildOf(transform)) continue;
                nearest = hit;
                bestDistance = hit.distance;
                found = true;
            }
            return found;
        }

        private void Patrol()
        {
            if (_waypoints == null || _waypoints.Length == 0)
            {
                ApplyGravityAndMove(Vector3.zero);
                return;
            }

            // Anti-stuck recovery so bots never get wedged on spawn/wall corners
            _stuckTimer += Time.deltaTime;
            if (_stuckTimer >= 1.2f)
            {
                if (Vector3.Distance(transform.position, _lastCheckPos) < 0.35f)
                {
                    _currentWaypointIndex = (_currentWaypointIndex + 1) % _waypoints.Length;
                }
                _lastCheckPos = transform.position;
                _stuckTimer = 0f;
            }

            Transform wp = _waypoints[_currentWaypointIndex];
            if (wp == null)
            {
                _currentWaypointIndex = (_currentWaypointIndex + 1) % _waypoints.Length;
                ApplyGravityAndMove(Vector3.zero);
                return;
            }
            Vector3 toWp = wp.position - transform.position;
            toWp.y = 0f;

            if (toWp.magnitude < 1.3f)
            {
                _currentWaypointIndex = (_currentWaypointIndex + Random.Range(1, _waypoints.Length)) % _waypoints.Length;
                wp = _waypoints[_currentWaypointIndex];
                toWp = wp != null ? wp.position - transform.position : Vector3.zero;
                toWp.y = 0f;
            }

            Vector3 moveDir = toWp.normalized;
            moveDir = ApplyObstacleAvoidance(moveDir);
            RotateTowards(moveDir, 7f);
            ApplyGravityAndMove(moveDir * patrolSpeed);
        }

        private void EngagePlayer()
        {
            Vector3 toPlayer = _playerTarget.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;
            Vector3 dirToPlayer = toPlayer.normalized;

            RotateTowards(dirToPlayer, 12f);

            if (Time.time >= _nextStrafeSwitchTime)
            {
                _strafeDir = Random.value > 0.5f ? 1f : -1f;
                _nextStrafeSwitchTime = Time.time + Random.Range(0.8f, 1.8f);
            }

            Vector3 strafeVec = Vector3.Cross(Vector3.up, dirToPlayer) * (_strafeDir * 0.65f);
            Vector3 moveVec = dist > preferredCombatDistance
                ? (dirToPlayer + strafeVec).normalized * chaseSpeed
                : strafeVec.normalized * (patrolSpeed * 0.8f);

            ApplyGravityAndMove(moveVec);

            if (Time.time >= _nextFireTime)
            {
                FireAtPlayer();
                _nextFireTime = Time.time + fireInterval * Random.Range(0.8f, 1.3f);
            }
        }

        private void FireAtPlayer()
        {
            Vector3 eyePos = transform.position + Vector3.up * 1.5f;
            Vector3 targetPos = _playerTarget.position + Vector3.up * 1.25f;
            Vector3 dir = (targetPos - eyePos).normalized;

            float yaw = Random.Range(-aimInaccuracyDeg, aimInaccuracyDeg);
            float pitch = Random.Range(-aimInaccuracyDeg, aimInaccuracyDeg);
            Vector3 spreadDir = Quaternion.Euler(pitch, yaw, 0f) * dir;

            _audio?.PlaySoundAtPoint(SoundType.BotShot, eyePos, 0.55f);

            if (!TryNearestOtherHit(eyePos, spreadDir, sightRange, out RaycastHit hit))
                return;

            bool hitPlayer = IsPlayer(hit.collider.transform);
            if (hitPlayer && _playerHealth != null)
            {
                bool hs = Random.value < 0.12f;
                _playerHealth.TakeDamage(hs ? botDamage * 2f : botDamage, _botName,
                    _botName?.StartsWith("CT_") == true ? "M4A4" : "AK-47", hs, 0.72f);
            }
            BulletImpact.Spawn(hit.point, hit.normal, hitPlayer);
        }

        private Vector3 ApplyObstacleAvoidance(Vector3 desiredDir)
        {
            Vector3 origin = transform.position + Vector3.up * 0.9f;
            if (Physics.Raycast(origin, desiredDir, 1.6f, sightMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 right = Vector3.Cross(Vector3.up, desiredDir);
                bool rightClear = !Physics.Raycast(origin, (desiredDir + right).normalized, 1.8f, sightMask, QueryTriggerInteraction.Ignore);
                return rightClear ? (desiredDir + right).normalized : (desiredDir - right).normalized;
            }
            return desiredDir;
        }

        private void RotateTowards(Vector3 dir, float speed)
        {
            if (dir.sqrMagnitude < 0.001f) return;
            Quaternion targetRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, speed * Time.deltaTime);
        }

        private void ApplyGravityAndMove(Vector3 horizontalMove)
        {
            if (_cc.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += -19.5f * Time.deltaTime;
            _cc.Move((horizontalMove + Vector3.up * _verticalVelocity) * Time.deltaTime);
        }

        private void HandleDied(HealthSystem health, string attacker, string weapon, bool isHeadshot)
        {
            _isDead = true;
            if (_cc != null) _cc.enabled = false;
            foreach (Collider col in GetComponentsInChildren<Collider>())
            {
                col.enabled = false;
            }
            transform.Rotate(Vector3.right * 85f);

            // Drop M4A4 for CT bots, AK-47 for T bots
            WeaponId dropId = (!string.IsNullOrEmpty(_botName) && _botName.StartsWith("CT_")) ? WeaponId.M4A4 : WeaponId.AK47;
            DroppedWeapon.Spawn(dropId, 30, 90, transform.position + Vector3.up * 0.9f,
                new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), 2.2f, UnityEngine.Random.Range(-1.5f, 1.5f)));
        }
    }
}
