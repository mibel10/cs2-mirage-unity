using System;
using UnityEngine;
using Random = UnityEngine.Random;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Player;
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
        private Transform _playerTarget, _humanTarget;
        private HealthSystem _humanHealth;
        private bool _freeForAll;
        internal bool IsAliveForRadar => !_isDead && _health != null && !_health.IsDead;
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
        private bool _seesPlayer, _hasLastKnown, _searching, _holdingDefuse;
        private Vector3 _lastKnown;
        private float _lastKnownUntil, _nextPerception, _visibleSince, _nextStep;
        private float _reactionSeconds = .35f, _scanSeconds = .12f;
        private int _routeOffset = 1;
        private Transform _routingWaypoint;
        private int _previousWaypointIndex = -1;
        private Transform _defusePlanSite;
        private bool _defuseEscort;
        private Transform _defusePost;
        private enum FightMove { Advance, Hold, Retreat, Strafe }
        private FightMove _fightMove;
        private float _nextFightDecision;
        private bool _lowHealthRetreated;
        private float _nextRouteEvaluation;
        private PlantedBomb _objective;
        private float _nextObjectiveLookup;
        private BotNavigationGraph _navigation;
        private readonly System.Collections.Generic.List<Vector3> _plannedRoute = new System.Collections.Generic.List<Vector3>(32);
        private int _routeStep, _roundsInMagazine = 30, _burstRemaining;
        private Vector3 _routeGoal, _coverPoint;
        private float _reloadUntil, _nextBurst, _nextContactShare, _nextCoverSearch, _plantProgress;
        private bool _hasCover;

        internal static float ReactionSeconds(float fireInterval, int profile)
        {
            float interval = float.IsNaN(fireInterval) || float.IsInfinity(fireInterval) ? .52f : fireInterval;
            float difficulty = Mathf.InverseLerp(.29f, .85f, interval);
            float variation = (Mathf.Abs(profile % 5) - 2) * .025f;
            return Mathf.Clamp(Mathf.Lerp(.21f, .65f, difficulty) + variation, .16f, .70f);
        }

        public void Initialize(string botName, Transform[] waypoints, Transform playerTarget, bool freeForAll = false)
        {
            _botName = botName;
            MirageOperatorModel.ReplaceBot(gameObject, botName?.StartsWith("CT_", StringComparison.Ordinal) == true);
            gameObject.name = botName;
            _waypoints = waypoints;
            _navigation = BotNavigationGraph.For(waypoints);
            _plannedRoute.Clear(); _routeStep = 0;
            _roundsInMagazine = 30; _reloadUntil = _nextBurst = 0; _plantProgress = 0;
            _playerTarget = playerTarget;
            _playerHealth = _playerTarget != null ? _playerTarget.GetComponent<HealthSystem>() : null;
            _humanTarget = _playerTarget;
            _humanHealth = _playerHealth;
            _freeForAll = freeForAll;
            _nextTargetLookup = Time.time;
            _hasLastKnown = _seesPlayer = _searching = false;
            _previousWaypointIndex = -1;
            _fightMove = FightMove.Hold;
            _nextFightDecision = 0f;
            _lowHealthRetreated = false;
            int profile = GetInstanceID();
            if (!string.IsNullOrEmpty(botName))
            {
                profile = 17;
                unchecked
                {
                    for (int i = 0; i < botName.Length; i++) profile = profile * 31 + botName[i];
                }
            }
            _reactionSeconds = ReactionSeconds(fireInterval, profile);
            _scanSeconds = Mathf.Lerp(.085f, .16f, Mathf.InverseLerp(.20f, .57f, _reactionSeconds));
            _routeOffset = Mathf.Abs(profile % 3) + 1;
            _nextPerception = Time.time + _scanSeconds * Mathf.Abs(profile % 7) / 7f;

            if (_waypoints != null && _waypoints.Length > 0)
            {
                _currentWaypointIndex = Random.Range(0, _waypoints.Length);
            }
        }

        internal void SetDefusePlan(Transform site, bool escort)
        {
            _defusePlanSite = site;
            _defuseEscort = escort;
            float angle = ((uint)GetInstanceID() % 24u) * 15f;
            Vector3 spread = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            _defusePost = null;
            if (site == null || _waypoints == null) return;
            Vector3 offset = site.position + spread * (escort ? 4.5f : 6f);
            // Pick an authored nearby post once, never scan the map every frame.
            float best = 15f * 15f;
            foreach (Transform point in _waypoints)
            {
                if (point == null || Mathf.Abs(point.position.y - site.position.y) > 3f) continue;
                float cost = (point.position - offset).sqrMagnitude;
                if (cost >= best) continue;
                _defusePost = point;
                best = cost;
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
            ProceduralAudio.LocalNoise += OnLocalNoise;
        }

        private void OnDisable()
        {
            ActiveBots.Remove(this);
            ProceduralAudio.LocalNoise -= OnLocalNoise;
            if (_holdingDefuse && _objective != null && !_objective.IsFinished)
                _objective.UpdateDefuse(false, 0f, GetInstanceID());
            _holdingDefuse = false;
        }

        private void OnDestroy()
        {
            ActiveBots.Remove(this);
            if (_health != null) _health.OnDied -= HandleDied;
        }

        private void Update()
        {
            if (_isDead) return;

            if (!_freeForAll && _playerTarget == null && Time.time >= _nextTargetLookup)
            {
                _nextTargetLookup = Time.time + Random.Range(0.2f, 0.4f);
                GameObject playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null)
                {
                    _playerTarget = playerObj.transform;
                    _playerHealth = playerObj.GetComponent<HealthSystem>();
                }
            }

            float now = Time.time;
            if (_reloadUntil > 0f && now >= _reloadUntil)
            {
                _roundsInMagazine = 30; _reloadUntil = 0f; _burstRemaining = 0;
            }
            if (now >= _nextPerception)
            {
                _nextPerception = now + _scanSeconds;
                bool visible = _freeForAll ? SelectFreeForAllTarget() : CanSeePlayer();
                if (visible)
                {
                    if (!_seesPlayer)
                    {
                        _visibleSince = now;
                        _nextFightDecision = 0f;
                    }
                    Remember(_playerTarget.position, 2.8f);
                    ShareObservedContact();
                }
                _seesPlayer = visible;
            }

            bool urgentDefuse = _objective != null && !_objective.IsFinished &&
                _botName?.StartsWith("CT_", StringComparison.Ordinal) == true &&
                _objective.TimeRemaining <= _objective.defuseDuration + 1.2f;
            if (urgentDefuse && TryPlayObjective()) return;
            if (_reloadUntil > now && _hasLastKnown && TryMoveToCover()) return;
            if (_seesPlayer && _playerTarget != null && (_playerHealth == null || !_playerHealth.IsDead))
            {
                _plantProgress = 0f;
                LeaveDefuse();
                EngagePlayer();
            }
            else if (!_freeForAll && TryPlayObjective()) return;
            else if (_hasLastKnown && now < _lastKnownUntil)
            {
                Vector3 toClue = _lastKnown - transform.position;
                toClue.y = 0f;
                if (toClue.sqrMagnitude > 2.25f)
                {
                    AdvanceViaWaypoints(_lastKnown, chaseSpeed * .84f);
                    _searching = true;
                }
                else
                {
                    // Pause to clear the corner, rather than snap to the invisible player's current position.
                    if (_searching) _lastKnownUntil = Mathf.Min(_lastKnownUntil, now + .7f);
                    _searching = false;
                    if (toClue.sqrMagnitude > .01f) RotateTowards(toClue.normalized, 4f);
                    ApplyGravityAndMove(Vector3.zero);
                }
            }
            else
            {
                _hasLastKnown = _searching = false;
                if (!_freeForAll && TryHoldDefusePost()) return;
                Patrol();
            }
        }

        private void Remember(Vector3 position, float seconds)
        {
            _lastKnown = position;
            _hasLastKnown = true;
            _lastKnownUntil = Time.time + seconds;
        }

        private void ShareObservedContact()
        {
            if (Time.time < _nextContactShare || _freeForAll) return;
            _nextContactShare = Time.time + .9f;
            bool ct = _botName?.StartsWith("CT_", StringComparison.Ordinal) == true;
            foreach (BotAI ally in ActiveBots)
            {
                if (ally == null || ally == this || ally._isDead || ally._seesPlayer ||
                    (ally._botName?.StartsWith("CT_", StringComparison.Ordinal) == true) != ct ||
                    (ally.transform.position - transform.position).sqrMagnitude > 18f * 18f) continue;
                // Communicate the observed contact, not the opponent's future/live hidden pose.
                ally.Remember(_lastKnown, 2.1f);
            }
        }

        private bool TryMoveToCover()
        {
            if (!_hasLastKnown || _waypoints == null) return false;
            if (Time.time >= _nextCoverSearch)
            {
                _nextCoverSearch = Time.time + 2.3f;
                _hasCover = false;
                float best = float.PositiveInfinity;
                foreach (Transform point in _waypoints)
                {
                    if (point == null || Mathf.Abs(point.position.y - transform.position.y) > 1.5f) continue;
                    float distance = (point.position - transform.position).sqrMagnitude;
                    if (distance < 1 || distance > 13f * 13f ||
                        BotNavigationGraph.WorldClear(point.position + Vector3.up * 1.35f, _lastKnown + Vector3.up * 1.35f)) continue;
                    float score = distance + RoutePressure(point) * 3;
                    if (score >= best) continue;
                    best = score; _coverPoint = point.position; _hasCover = true;
                }
            }
            if (!_hasCover) return false;
            if ((transform.position - _coverPoint).sqrMagnitude > 1.1f)
                AdvanceViaWaypoints(_coverPoint, chaseSpeed);
            else
            {
                RotateTowards((_lastKnown - transform.position).normalized, 5);
                ApplyGravityAndMove(Vector3.zero);
            }
            return true;
        }

        private void OnLocalNoise(Vector3 position, float radius)
        {
            if (_isDead || _seesPlayer || radius <= 0f || _playerTarget == null ||
                (_playerHealth != null && _playerHealth.IsDead)) return;
            Vector3 eye = transform.position + Vector3.up * 1.4f;
            Vector3 toNoise = position - eye;
            float distance = toNoise.magnitude;
            if (distance >= radius || distance <= .01f) return;
            bool blocked = TryNearestOtherHit(eye, toNoise / distance,
                Mathf.Max(.01f, distance - .55f), out var hit) && !IsPlayer(hit.collider.transform);
            if (blocked && distance >= radius * .37f) return;
            // A sound gives an approximate lead, never geometric vision.
            Remember(position + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)),
                blocked ? 1.5f : 2.3f);
        }

        private bool TryPlayObjective()
        {
            if (isBombCarrier && !_hasPlanted && targetBombsite != null)
            {
                Vector3 toSite = targetBombsite.position - transform.position;
                if (BombInteractionRules.InSite(transform.position, targetBombsite.position, 2.6f) && _cc.isGrounded)
                {
                    _plantProgress = BombInteractionRules.Advance(_plantProgress, true, Time.deltaTime, BombInteractionRules.PlantSeconds);
                    ApplyGravityAndMove(Vector3.zero);
                    if (_plantProgress >= 1)
                    {
                        _hasPlanted = true; isBombCarrier = false;
                        OnBombPlantedByBot?.Invoke(transform.position, targetSiteName);
                    }
                }
                else { _plantProgress = 0; AdvanceViaWaypoints(targetBombsite.position, chaseSpeed); }
                return true;
            }

            if (Time.time >= _nextObjectiveLookup)
            {
                _nextObjectiveLookup = Time.time + .9f + .1f * _routeOffset;
                if (_objective == null || _objective.IsFinished)
                    _objective = FindFirstObjectByType<PlantedBomb>();
            }
            if (_objective == null || _objective.IsFinished || !_objective.isAuthoritative)
            {
                LeaveDefuse();
                return false;
            }

            Vector3 objectivePosition = _objective.transform.position;
            bool ct = _botName?.StartsWith("CT_", StringComparison.Ordinal) == true;
            if (ct && ClosestDefender(objectivePosition, _objective))
            {
                Vector3 difference = objectivePosition - transform.position;
                if (BombInteractionRules.InSite(transform.position,objectivePosition,BombInteractionRules.DefuseRadius) &&
                    RouteOpen(objectivePosition, 2.6f))
                {
                    _holdingDefuse = true;
                    ApplyGravityAndMove(Vector3.zero);
                    _objective.UpdateDefuse(true, Time.deltaTime, GetInstanceID());
                }
                else
                {
                    LeaveDefuse();
                    AdvanceViaWaypoints(objectivePosition, chaseSpeed);
                }
                return true;
            }

            LeaveDefuse();
            // Stagger defenders and supporters over several lanes, not one stack on the device.
            float angle = (GetInstanceID() * 137.508f) % 360f;
            Vector3 arc = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Vector3 perimeter = objectivePosition + arc * (ct ? 5.5f : 7.5f);
            Vector3 toPerimeter = perimeter - transform.position;
            toPerimeter.y = 0f;
            if (toPerimeter.sqrMagnitude > 4f)
                AdvanceViaWaypoints(perimeter, patrolSpeed);
            else
            {
                RotateTowards(-arc, 4f);
                ApplyGravityAndMove(Vector3.zero);
            }
            return true;
        }

        private bool TryHoldDefusePost()
        {
            var post = _defusePost;
            if (_defusePlanSite == null || post == null) return false;
            // Escorts work towards the site; defenders pause near the post and
            // scan the approaches instead of orbiting the hidden player.
            Vector3 toPost = post.position - transform.position;
            if (toPost.sqrMagnitude > 2.6f)
                AdvanceViaWaypoints(post.position, _defuseEscort ? chaseSpeed * .84f : patrolSpeed);
            else
            {
                Vector3 towardSite = _defusePlanSite.position - transform.position;
                towardSite.y = 0f;
                float scan = Mathf.Sin(Time.time * .8f + _routeOffset) * 45f;
                if (towardSite.sqrMagnitude > .1f)
                    RotateTowards(Quaternion.Euler(0f, scan, 0f) * towardSite.normalized, 4f);
                ApplyGravityAndMove(Vector3.zero);
            }
            return true;
        }

        private bool ClosestDefender(Vector3 objective, PlantedBomb bomb)
        {
            float distance = (transform.position - objective).sqrMagnitude;
            foreach (BotAI other in ActiveBots)
            {
                if (other == null || other == this || other._isDead || other._seesPlayer ||
                    other._objective != bomb || other._botName?.StartsWith("CT_", StringComparison.Ordinal) != true)
                    continue;
                float otherDistance = (other.transform.position - objective).sqrMagnitude;
                if (other._holdingDefuse || otherDistance < distance - .01f ||
                    (Mathf.Abs(otherDistance - distance) <= .01f && other.GetInstanceID() < GetInstanceID()))
                    return false;
            }
            return true;
        }

        private void LeaveDefuse()
        {
            if (!_holdingDefuse) return;
            _holdingDefuse = false;
            if (_objective != null && !_objective.IsFinished)
                _objective.UpdateDefuse(false, 0f, GetInstanceID());
        }

        private bool RouteOpen(Vector3 target, float range)
        {
            var rayOrigin = transform.position + Vector3.up * 1.05f;
            var ray = target + Vector3.up * 1.05f - rayOrigin;
            float length = Mathf.Min(ray.magnitude, range);
            if (length <= .35f) return true;
            return !TryNearestOtherHit(rayOrigin, ray.normalized, length - .28f, out _);
        }

        private void AdvanceViaWaypoints(Vector3 target, float speed)
        {
            Vector3 destination = target;
            if (_navigation != null && !BotNavigationGraph.Walkable(transform.position, target))
            {
                if (Time.time >= _nextRouteEvaluation || (_routeGoal - target).sqrMagnitude > 9f)
                {
                    _nextRouteEvaluation = Time.time + .8f + _routeOffset * .07f;
                    _routeGoal = target; _routeStep = 0;
                    _navigation.Plan(transform.position, target, _plannedRoute, position =>
                    {
                        float pressure = 0;
                        foreach (BotAI ally in ActiveBots)
                            if (ally != null && ally != this && !ally._isDead &&
                                (ally.transform.position - position).sqrMagnitude < 6f) pressure += 2.5f;
                        return pressure;
                    });
                }
                while (_routeStep < _plannedRoute.Count &&
                    (_plannedRoute[_routeStep] - transform.position).sqrMagnitude < 1.2f) _routeStep++;
                if (_routeStep < _plannedRoute.Count)
                {
                    Vector3 planned = _plannedRoute[_routeStep] - transform.position;
                    planned.y = 0;
                    Vector3 steer = ApplyObstacleAvoidance(planned.normalized);
                    RotateTowards(steer, 7);
                    ApplyGravityAndMove(steer * speed);
                    return;
                }
            }
            if (_waypoints != null && _waypoints.Length > 0 && !RouteOpen(target, 24f))
            {
                Vector3 here = transform.position;
                if (Time.time >= _nextRouteEvaluation || _routingWaypoint == null)
                {
                    _nextRouteEvaluation = Time.time + .48f;
                    _routingWaypoint = null;
                    float best = float.PositiveInfinity;
                    int count = _waypoints.Length;
                    for (int step = 0; step < Mathf.Min(count, 64); step++)
                    {
                        int i = (_currentWaypointIndex + step) % count;
                        Transform point = _waypoints[i];
                        if (point == null || (point.position - here).sqrMagnitude < 1.8f ||
                            !RouteOpen(point.position, 22f)) continue;
                        float cost = Vector3.Distance(point.position, target) +
                            .45f * Vector3.Distance(point.position, here) + RoutePressure(point) +
                            (i == _previousWaypointIndex ? 4f : 0f);
                        if (cost >= best) continue;
                        best = cost;
                        _routingWaypoint = point;
                    }
                }
                if (_routingWaypoint != null) destination = _routingWaypoint.position;
            }
            else _routingWaypoint = null;
            Vector3 direction = destination - transform.position;
            direction.y = 0f;
            direction = ApplyObstacleAvoidance(direction.normalized);
            RotateTowards(direction, 7f);
            ApplyGravityAndMove(direction * speed);
        }

        private float RoutePressure(Transform waypoint)
        {
            float penalty = 0f;
            foreach (BotAI bot in ActiveBots)
            {
                if (bot == null || bot == this || bot._isDead) continue;
                if (bot._routingWaypoint == waypoint || (bot.transform.position - waypoint.position).sqrMagnitude < 8f)
                    penalty += 7f;
            }
            return penalty;
        }

        private bool SelectFreeForAllTarget()
        {
            // Keep an observable opponent while tracking; replace dead/lost
            // targets only at the existing staggered perception interval.
            if (CanSeePlayer()) return true;
            Transform old = _playerTarget;
            Transform best = null;
            HealthSystem bestHealth = null;
            float closest = float.PositiveInfinity;
            Consider(_humanTarget, _humanHealth);
            foreach (BotAI other in ActiveBots)
                if (other != null && other != this && other.IsAliveForRadar) Consider(other.transform, other._health);
            _playerTarget = best;
            _playerHealth = bestHealth;
            if (best != old) _seesPlayer = false;
            return best != null;

            void Consider(Transform candidate, HealthSystem health)
            {
                if (candidate == null || health == null || health.IsDead) return;
                float distance = (candidate.position - transform.position).sqrMagnitude;
                if (distance >= closest || distance > sightRange * sightRange) return;
                _playerTarget = candidate;
                _playerHealth = health;
                if (!CanSeePlayer()) return;
                best = candidate;
                bestHealth = health;
                closest = distance;
            }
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
            if (GrenadeSmoke.BlocksSight(eyePos, targetPos)) return false;
            return TryNearestOtherHit(eyePos, direction, dist, out RaycastHit hit) &&
                IsPlayer(hit.collider.transform);
        }

        private bool IsPlayer(Transform candidate) =>
            candidate != null && _playerTarget != null &&
                (candidate == _playerTarget || candidate.IsChildOf(_playerTarget));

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
                    SelectPatrolWaypoint();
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
                SelectPatrolWaypoint();
                wp = _waypoints[_currentWaypointIndex];
                toWp = wp != null ? wp.position - transform.position : Vector3.zero;
                toWp.y = 0f;
            }

            AdvanceViaWaypoints(wp != null ? wp.position : transform.position, patrolSpeed);
        }

        private void SelectPatrolWaypoint()
        {
            int count = _waypoints.Length;
            if (count < 2) return;
            int bestIndex = _currentWaypointIndex;
            float bestCost = float.PositiveInfinity;
            for (int step = 0; step < Mathf.Min(count - 1, 6); step++)
            {
                int i = (_currentWaypointIndex + _routeOffset + step) % count;
                Transform candidate = _waypoints[i];
                if (i == _currentWaypointIndex || candidate == null) continue;
                float cost = Vector3.Distance(transform.position, candidate.position) * .25f +
                    RoutePressure(candidate) + (i == _previousWaypointIndex ? 7f : 0f) + Random.Range(0f, 4.5f);
                if (cost >= bestCost) continue;
                bestIndex = i;
                bestCost = cost;
            }
            if (bestIndex == _currentWaypointIndex)
                bestIndex = (_currentWaypointIndex + 1) % count;
            _previousWaypointIndex = _currentWaypointIndex;
            _currentWaypointIndex = bestIndex;
        }

        private void EngagePlayer()
        {
            if (_roundsInMagazine <= 0 && _reloadUntil <= 0)
            {
                _reloadUntil = Time.time + 2.2f; _burstRemaining = 0; _hasCover = false; _nextCoverSearch = 0;
            }
            if (_reloadUntil > Time.time)
            {
                if (!TryMoveToCover()) ApplyGravityAndMove(Vector3.zero);
                return;
            }
            Vector3 toPlayer = _playerTarget.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;
            Vector3 dirToPlayer = toPlayer.normalized;

            RotateTowards(dirToPlayer, 12f);
            if (Time.time - _visibleSince < _reactionSeconds)
            {
                ApplyGravityAndMove(Vector3.zero);
                return;
            }

            if (Time.time >= _nextStrafeSwitchTime)
            {
                _strafeDir = Random.value > 0.5f ? 1f : -1f;
                _nextStrafeSwitchTime = Time.time + Random.Range(0.8f, 1.8f);
            }

            if (Time.time >= _nextFightDecision)
            {
                float preference = Mathf.Max(3f, preferredCombatDistance);
                bool low = _health != null && _health.CurrentHealth < 32f;
                // Retreat once per contact as a deliberate reposition, not permanent kiting.
                if (dist < preference * .45f || (low && !_lowHealthRetreated && dist < preference * 1.2f))
                {
                    _fightMove = FightMove.Retreat;
                    _lowHealthRetreated |= low;
                    _nextFightDecision = Time.time + Random.Range(.40f, .75f);
                }
                else if (dist > preference * 1.27f)
                {
                    _fightMove = FightMove.Advance;
                    _nextFightDecision = Time.time + Random.Range(.45f, .90f);
                }
                else
                {
                    _fightMove = Random.value < .43f ? FightMove.Hold : FightMove.Strafe;
                    _nextFightDecision = Time.time + Random.Range(.38f, .72f);
                }
            }

            Vector3 strafeVec = Vector3.Cross(Vector3.up, dirToPlayer) * (_strafeDir * 0.65f);
            Vector3 intent = _fightMove switch
            {
                FightMove.Retreat => (-dirToPlayer + strafeVec).normalized,
                FightMove.Advance => (dirToPlayer + strafeVec).normalized,
                FightMove.Strafe => strafeVec.normalized,
                _ => Vector3.zero
            };
            float pace = _fightMove == FightMove.Advance ? chaseSpeed : patrolSpeed * .82f;
            ApplyGravityAndMove(intent.sqrMagnitude > .001f ? ApplyObstacleAvoidance(intent) * pace : Vector3.zero);

            if (_burstRemaining == 0 && Time.time >= _nextBurst)
                _burstRemaining = fireInterval > .65f ? 2 : 3;
            if (_burstRemaining > 0 && Time.time >= _nextFireTime && CanSeePlayer())
            {
                FireAtPlayer();
                _roundsInMagazine--; _burstRemaining--;
                _nextFireTime = Time.time + Mathf.Clamp(fireInterval * .28f, .09f, .18f);
                if (_burstRemaining == 0)
                    _nextBurst = Time.time + fireInterval * Random.Range(1.6f, 2.2f);
            }
        }

        private void FireAtPlayer()
        {
            Vector3 eyePos = transform.position + Vector3.up * 1.5f;
            Vector3 targetPos = _playerTarget.position + Vector3.up * 1.25f;
            Vector3 dir = (targetPos - eyePos).normalized;

            float settling = Mathf.Lerp(1.25f, .67f, Mathf.Clamp01((Time.time - _visibleSince) / 1.5f));
            float movementPenalty = _cc.velocity.sqrMagnitude > 3f ? 1.3f : 1f;
            float error = aimInaccuracyDeg * settling * movementPenalty;
            float yaw = Random.Range(-error, error);
            float pitch = Random.Range(-error, error);
            Vector3 spreadDir = Quaternion.Euler(pitch, yaw, 0f) * dir;

            _audio?.PlaySoundAtPoint(SoundType.BotShot, eyePos, 0.55f);
            GetComponentInChildren<MirageOperatorModel>()?.PulseShot(.55f);

            if (!TryNearestOtherHit(eyePos, spreadDir, sightRange, out RaycastHit hit))
                return;

            bool hitPlayer = IsPlayer(hit.collider.transform);
            if (hitPlayer && _playerHealth != null)
            {
                var region = HitboxMultipliers.RegionFromCapsule(hit.collider, hit.point);
                bool hs = region == HitboxRegion.Head;
                _playerHealth.TakeDamage(botDamage * HitboxMultipliers.GetMultiplier(region), _botName,
                    _botName?.StartsWith("CT_") == true ? "M4A4" : "AK-47", hs, 0.72f);
            }
            BulletImpact.Spawn(hit.point, hit.normal, hitPlayer);
        }

        private Vector3 ApplyObstacleAvoidance(Vector3 desiredDir)
        {
            if (desiredDir.sqrMagnitude < .001f) return Vector3.zero;
            Vector3 origin = transform.position + Vector3.up * 0.9f;
            if (TryNearestOtherHit(origin, desiredDir, 1.6f, out _))
            {
                Vector3 right = Vector3.Cross(Vector3.up, desiredDir);
                Vector3 first = (desiredDir + right * (_routeOffset % 2 == 0 ? 1f : -1f)).normalized;
                Vector3 second = (desiredDir * 2f - first).normalized;
                if (!TryNearestOtherHit(origin, first, 1.8f, out _)) return first;
                if (!TryNearestOtherHit(origin, second, 1.8f, out _)) return second;
                return Vector3.zero;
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
            Vector3 crowd = Vector3.zero;
            if (horizontalMove.sqrMagnitude > .01f)
            {
                foreach (BotAI other in ActiveBots)
                {
                    if (other == null || other == this || other._isDead) continue;
                    Vector3 away = transform.position - other.transform.position;
                    if (Mathf.Abs(away.y) > 1.5f) continue;
                    away.y = 0f;
                    float sqr = away.sqrMagnitude;
                    if (sqr > .005f && sqr < 2.9f) crowd += away.normalized * (1f - sqr / 2.9f);
                }
                horizontalMove += Vector3.ClampMagnitude(crowd, 1f) * 1.6f;
            }
            _cc.Move((horizontalMove + Vector3.up * _verticalVelocity) * Time.deltaTime);
            Vector3 groundedVelocity = _cc.velocity;
            groundedVelocity.y = 0f;
            if (_cc.isGrounded && groundedVelocity.sqrMagnitude > 1f && Time.time >= _nextStep)
            {
                _nextStep = Time.time + Mathf.Clamp(1.35f / groundedVelocity.magnitude, .24f, .58f);
                _audio?.PlayFootstep(SurfaceType.Concrete, transform.position, .58f);
            }
        }

        private void HandleDied(HealthSystem health, string attacker, string weapon, bool isHeadshot)
        {
            _isDead = true;
            GetComponentInChildren<MirageOperatorModel>()?.Freeze();
            LeaveDefuse();
            if (_cc != null) _cc.enabled = false;
            foreach (Collider col in GetComponentsInChildren<Collider>())
            {
                col.enabled = false;
            }
            transform.Rotate(Vector3.right * 85f);

            // Drop M4A4 for CT bots, AK-47 for T bots
            WeaponId dropId = (!string.IsNullOrEmpty(_botName) && _botName.StartsWith("CT_")) ? WeaponId.M4A4 : WeaponId.AK47;
            _audio?.PlaySoundAtPoint(SoundType.WeaponDrop, transform.position, .55f);
            DroppedWeapon.Spawn(dropId, 30, 90, transform.position + Vector3.up * 0.9f,
                new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), 2.2f, UnityEngine.Random.Range(-1.5f, 1.5f)));
        }
    }
}
