using System;
using UnityEngine;
using Random = UnityEngine.Random;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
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
        private Vector3 _advanceCheckPos, _advanceSidestepDir;
        private float _advanceStuckTimer, _advanceSidestepUntil, _advanceSidestepSide = 1f;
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
        private enum FightMove { Advance, Hold, Retreat, Strafe, Peek }
        internal enum BotState { Patrol, Hold, Contact, Chase, Search, Retreat, Plant, Defuse, Rotate, Push, Retake }
        private FightMove _fightMove;
        private BotState _state = BotState.Patrol;
        private float _nextFightDecision;
        private bool _lowHealthRetreated;
        private float _nextRouteEvaluation;
        private PlantedBomb _objective;
        private BotNavigationGraph _navigation;
        private readonly System.Collections.Generic.List<Vector3> _plannedRoute = new System.Collections.Generic.List<Vector3>(32);
        private int _routeStep, _roundsInMagazine = 30, _burstRemaining;
        private Vector3 _routeGoal, _coverPoint;
        private float _reloadUntil, _nextBurst, _nextContactShare, _nextCoverSearch, _plantProgress;
        private bool _hasCover;
        // Items 102/107: this bot's own utility inventory and fake-plant state.
        private UtilityInventory _utility = new UtilityInventory();
        private bool _boughtThisSpawn, _wasFakePlanting;
        private float _utilityAimUntil;
        private int _fakePlantBeat;
        private float _nextOpportunisticUtility, _holdRotateAt, _peekReturnUntil, _nextPeekSwitch;
        private int _peekDir = 1;
        private bool _difficultySynced;
        private WeaponId _equippedWeaponId = WeaponId.AK47;
        private WeaponDefinition _equippedWeapon;
        private bool _hasArmor, _hasHelmet;
        private float _searchUntil, _nextSearchTurn, _searchYaw;
        private Vector3 _searchLookDir;
        private bool _ecoRoundPlanned;
        internal bool HasSmokeUtility => _utility != null && _utility.GetCount(UtilityType.Smoke) > 0;
        internal bool HasFlashUtility => _utility != null && _utility.GetCount(UtilityType.Flash) > 0;
        internal bool HasHeUtility => _utility != null && _utility.GetCount(UtilityType.HE) > 0;
        internal float CarrierPlantProgress => isBombCarrier && !_hasPlanted ? _plantProgress : 0f;
        internal BotState CurrentState => _state;

        // The project has no per-bot money or utility price table (GameManager
        // only tracks the human's PlayerMoney), so each local bot keeps a
        // small persistent economy keyed by its stable roster name: CS2
        // prices (smoke $300, flash $200), round win $3250 and the standard
        // loss-bonus ladder, credited on the bot's first buy of each round.
        public const int SmokePrice = 300, FlashPrice = 200;
        private sealed class BotEconomyState
        {
            public int Money, LossStreak, LastRound, LastCtScore, LastTScore, LastBuyRound = int.MinValue;
        }
        private static readonly System.Collections.Generic.Dictionary<string, BotEconomyState> BotEconomies =
            new System.Collections.Generic.Dictionary<string, BotEconomyState>(16);
        private BotEconomyState _economy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBotEconomies() => BotEconomies.Clear();
        private bool _initialized, _directRouteClear;
        private int _targetScanCursor;
        private float _nextDirectRouteCheck;
        private GameManager _game;
        private BotTeamDirector _teamDirector;
        private BotTeam _humanTeam;
        private readonly System.Collections.Generic.List<Vector3> _routeScratch = new System.Collections.Generic.List<Vector3>(32);
        public const int MaxTargetCandidatesPerScan = 8;
        public BotTeam Team { get; private set; }
        public BotTeamPlan TeamPlan { get; private set; }
        internal bool FreeForAll => _freeForAll;
        internal bool HasVisibleContact => _seesPlayer;
        internal bool HoldingDefuse => _holdingDefuse;
        internal Transform LegacyPlanSite => _defusePlanSite;
        internal bool LocalSimulationAllowed => BotTeamRules.AllowsLocalSimulation(_game != null && _game.IsOnlineMatch,
            OnlineMultiplayerManager.Instance != null && OnlineMultiplayerManager.Instance.IsOnlineActive);

        internal static float ReactionSeconds(float fireInterval, int profile)
        {
            float interval = float.IsNaN(fireInterval) || float.IsInfinity(fireInterval) ? .52f : fireInterval;
            float difficulty = Mathf.InverseLerp(.29f, .85f, interval);
            float variation = (Mathf.Abs(profile % 5) - 2) * .025f;
            return Mathf.Clamp(Mathf.Lerp(.21f, .65f, difficulty) + variation, .16f, .70f);
        }

        private float Difficulty01 => Mathf.Clamp01(Mathf.InverseLerp(.85f, .29f, fireInterval));
        private float Aggression01 => Mathf.Clamp01(Mathf.Lerp(.28f, .78f, Difficulty01) + (Team == BotTeam.Terrorists ? .06f : 0f));
        private float AimErrorDeg
        {
            get
            {
                float baseAim = Mathf.Max(.35f, aimInaccuracyDeg);
                return Mathf.Clamp(baseAim * Mathf.Lerp(1.25f, .85f, Difficulty01), .35f, 8f);
            }
        }

        private float GetAimErrorForShot(float distance)
        {
            float baseError = AimErrorDeg;
            float distFactor = Mathf.Lerp(.85f, 1.35f, Mathf.InverseLerp(6f, 35f, distance));
            float moving = _cc != null && _cc.velocity.sqrMagnitude > 2.2f ? 1.2f : 1f;
            float stateFactor = _state == BotState.Hold || _state == BotState.Retake ? .92f : 1f;
            return Mathf.Clamp(baseError * distFactor * moving * stateFactor, .25f, 9f);
        }

        private float GetReactionDelay()
        {
            // Holding an angle gives faster reaction; rotating/searching is slower.
            float baseDelay = _reactionSeconds;
            if (_state == BotState.Hold || TeamPlan.HoldPosition) baseDelay *= .78f;
            if (_state == BotState.Rotate || _state == BotState.Search) baseDelay *= 1.12f;
            if (_state == BotState.Retake) baseDelay *= .92f;
            return Mathf.Clamp(baseDelay, .12f, .85f);
        }

        private int GetStableProfile()
        {
            int profile = GetInstanceID();
            if (!string.IsNullOrEmpty(_botName))
            {
                profile = 17;
                unchecked { for (int i = 0; i < _botName.Length; i++) profile = profile * 31 + _botName[i]; }
            }
            return profile;
        }

        private void SyncDifficultyProfile()
        {
            int profile = GetStableProfile();
            _reactionSeconds = ReactionSeconds(fireInterval, profile);
            _scanSeconds = Mathf.Lerp(.085f, .16f, Mathf.InverseLerp(.20f, .57f, _reactionSeconds));
            _difficultySynced = true;
        }

        private void EquipWeapon(WeaponId id)
        {
            _equippedWeaponId = id;
            _equippedWeapon = WeaponDatabase.GetDefinition(id);
            botDamage = _equippedWeapon != null ? _equippedWeapon.baseDamage : botDamage;
            _roundsInMagazine = _equippedWeapon != null ? Mathf.Max(1, _equippedWeapon.magazineSize) : 30;
        }

        public void Initialize(string botName, Transform[] waypoints, Transform playerTarget, bool freeForAll = false,
            BotTeam team = BotTeam.Unknown, BotTeam humanTeam = BotTeam.Unknown)
        {
            _teamDirector?.Leave(this);
            _game = FindFirstObjectByType<GameManager>();
            Team = team != BotTeam.Unknown ? team : BotTeamRules.FromName(botName);
            _humanTeam = humanTeam != BotTeam.Unknown ? humanTeam : _game != null ?
                BotTeamRules.FromTeam(_game.LocalPlayerTeam) : BotTeamRules.Opposite(Team);
            _botName = botName;
            MirageOperatorModel.ReplaceBot(gameObject, Team == BotTeam.CounterTerrorists);
            gameObject.name = botName;
            _waypoints = waypoints;
            _navigation = BotNavigationGraph.For(waypoints);
            _plannedRoute.Clear(); _routeStep = 0;
            _nextRouteEvaluation = _nextDirectRouteCheck = 0f; _directRouteClear = false;
            LeaveDefuse();
            _isDead = false; _stuckTimer = _verticalVelocity = 0f;
            _lastCheckPos = _advanceCheckPos = transform.position;
            _advanceStuckTimer = _advanceSidestepUntil = 0f; _advanceSidestepDir = Vector3.zero;
            _defusePlanSite = _defusePost = null; _objective = null; _hasPlanted = false;
            TeamPlan = default; _initialized = true;
            _reloadUntil = _nextBurst = 0; _plantProgress = 0;
            _utility = new UtilityInventory(); _boughtThisSpawn = false;
            _utilityAimUntil = 0f; _wasFakePlanting = false; _fakePlantBeat = 0;
            _nextOpportunisticUtility = 0f; _holdRotateAt = 0f; _peekReturnUntil = 0f; _nextPeekSwitch = 0f;
            _searchUntil = _nextSearchTurn = 0f; _searchYaw = 0f; _searchLookDir = Vector3.zero;
            _ecoRoundPlanned = false;
            _hasArmor = _hasHelmet = false;
            EquipWeapon(Team == BotTeam.CounterTerrorists ? WeaponId.M4A4 : WeaponId.AK47);
            _state = BotState.Patrol;
            _difficultySynced = false;
            _economy = null;
            if (!string.IsNullOrEmpty(botName) && BotEconomies.TryGetValue(botName, out BotEconomyState saved))
                _economy = saved;
            if (_economy == null)
            {
                _economy = new BotEconomyState { Money = _game != null ?
                    EconomyManager.ClampMoney(_game.startingMoney) : 800 };
                if (!string.IsNullOrEmpty(botName)) BotEconomies[botName] = _economy;
            }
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
            _teamDirector = isActiveAndEnabled && !freeForAll && LocalSimulationAllowed ? BotTeamDirector.Join(this, waypoints, _game) : null;

            if (_waypoints != null && _waypoints.Length > 0)
            {
                _currentWaypointIndex = Random.Range(0, _waypoints.Length);
            }
        }

        internal void SetDefusePlan(Transform site, bool escort)
        {
            SetObjectiveRole(Team, site, escort);
        }

        /// <summary>Explicit team identity for offline roster/training callers; no name or scene dependency is required.</summary>
        public void SetObjectiveRole(BotTeam team, Transform site, bool escort = false)
        {
            if (Team != team)
            {
                LeaveDefuse();
                _teamDirector?.Leave(this);
                _teamDirector = null;
                Team = team; _seesPlayer = _hasLastKnown = false; _playerTarget = null; _playerHealth = null;
                TeamPlan = default;
                if (_initialized && !_freeForAll && LocalSimulationAllowed)
                    _teamDirector = BotTeamDirector.Join(this, _waypoints, _game);
            }
            _defusePlanSite = site;
            _defuseEscort = escort;
            if (_game != null && site != null) targetSiteName = site == _game.bombSiteB ? "B" : "A";
            float angle = ((uint)GetInstanceID() % 24u) * 15f;
            Vector3 spread = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            _defusePost = null;
            if (site == null || _waypoints == null) return;
            Vector3 offset = site.position + spread * (escort ? 4.5f : 6f);
            // Pick an authored nearby post once, never scan the map every frame.
            float best = 15f * 15f;
            for (int i = 0; i < Mathf.Min(_waypoints.Length, RoleAssignment.MaxAnchors); i++)
            {
                Transform point = _waypoints[i];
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
            if (_initialized && !_freeForAll && LocalSimulationAllowed) _teamDirector = BotTeamDirector.Join(this, _waypoints, _game);
        }

        private void OnDisable()
        {
            ActiveBots.Remove(this);
            _teamDirector?.Leave(this); _teamDirector = null;
            ProceduralAudio.LocalNoise -= OnLocalNoise;
            if (_holdingDefuse && _objective != null && !_objective.IsFinished)
                _objective.UpdateDefuse(false, 0f, GetInstanceID());
            _holdingDefuse = false;
        }

        private void OnDestroy()
        {
            ActiveBots.Remove(this);
            _teamDirector?.Leave(this); _teamDirector = null;
            if (_health != null) _health.OnDied -= HandleDied;
        }

        private float blindUntil;
        internal bool ApplyPracticeFlash(float amount)
        {
            if (!IsAliveForRadar || amount <= 0 || !LocalSimulationAllowed) return false;
            blindUntil = Mathf.Max(blindUntil, Time.time + amount * 2);
            return true;
        }

        private void Update()
        {
            if (_isDead || !_initialized) return;
            if (!LocalSimulationAllowed)
            {
                LeaveDefuse(); _plantProgress = 0; _seesPlayer = false;
                _teamDirector?.Leave(this); _teamDirector = null;
                return;
            }
            if (Time.time < blindUntil)
            {
                _seesPlayer = false; _burstRemaining = 0;
                ApplyGravityAndMove(Vector3.zero);
                return;
            }
            if (!_difficultySynced) SyncDifficultyProfile();
            if (_game != null && !_game.IsTrainingMode && _game.CurrentRoundPhase != GameManager.LocalRoundPhase.Live)
            {
                // Bots buy loadout/utility during buy freeze from their own economy.
                if (_game.CurrentRoundPhase == GameManager.LocalRoundPhase.BuyFreeze) TryBuyUtilities();
                LeaveDefuse(); _plantProgress = 0; _state = BotState.Hold;
                ApplyGravityAndMove(Vector3.zero);
                return;
            }
            if (_game != null && _game.IsTrainingMode) TryBuyUtilities();
            if (_teamDirector == null && !_freeForAll) _teamDirector = BotTeamDirector.Join(this, _waypoints, _game);
            _teamDirector?.Tick(Time.time, Time.frameCount);
            if (_teamDirector != null && _teamDirector.TryGetPlan(this, out BotTeamPlan plan)) TeamPlan = plan;
            SyncCarrierSiteFromPlan();

            if (_humanTarget == null && Time.time >= _nextTargetLookup)
            {
                _nextTargetLookup = Time.time + Random.Range(0.2f, 0.4f);
                GameObject playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null)
                {
                    _humanTarget = playerObj.transform;
                    _humanHealth = playerObj.GetComponent<HealthSystem>();
                }
            }

            float now = Time.time;
            if (_reloadUntil > 0f && now >= _reloadUntil)
            {
                _roundsInMagazine = _equippedWeapon != null ? Mathf.Max(1, _equippedWeapon.magazineSize) : 30;
                _reloadUntil = 0f; _burstRemaining = 0;
            }
            if (now >= _nextPerception)
            {
                _nextPerception = now + _scanSeconds;
                bool visible = SelectCombatTarget();
                if (visible)
                {
                    if (!_seesPlayer)
                    {
                        _visibleSince = now;
                        _nextFightDecision = 0f;
                    }
                    Remember(_playerTarget.position, 2.8f);
                }
                _seesPlayer = visible;
                if (visible) ShareObservedContact();
            }

            bool urgentDefuse = _objective != null && !_objective.IsFinished &&
                Team == BotTeam.CounterTerrorists && TeamPlan.Role == BotTeamRole.Defuser &&
                _objective.TimeRemaining <= _objective.defuseDuration + 1.2f;
            if (urgentDefuse && TryPlayObjective()) { _state = BotState.Defuse; return; }

            if (_reloadUntil > now && _hasLastKnown && TryMoveToCover())
            {
                _state = BotState.Retreat;
                return;
            }

            if (_seesPlayer && _playerTarget != null && (_playerHealth == null || !_playerHealth.IsDead))
            {
                _plantProgress = 0f;
                LeaveDefuse();
                _state = BotState.Contact;
                // Opportunistic utility in contact (simple, rare): flash/HE before or during fight.
                if (TryOpportunisticUtility()) return;
                EngagePlayer();
            }
            else if (!_freeForAll && TryPlayObjective())
            {
                if (Team == BotTeam.Terrorists && isBombCarrier && !_hasPlanted && targetBombsite != null) _state = BotState.Plant;
                else if (Team == BotTeam.CounterTerrorists && _objective != null && !_objective.IsFinished)
                    _state = (_game != null && _game.IsBombPlanted) ? BotState.Retake : BotState.Defuse;
                else
                    _state = TeamPlan.Phase == BotTeamPhase.Retake ? BotState.Retake :
                             TeamPlan.Phase == BotTeamPhase.Attack ? BotState.Push : BotState.Rotate;
                return;
            }
            else if (_hasLastKnown && now < _lastKnownUntil && !TeamPlan.HoldPosition)
            {
                Vector3 toClue = _lastKnown - transform.position;
                toClue.y = 0f;
                if (toClue.sqrMagnitude > 2.25f)
                {
                    _state = BotState.Chase;
                    AdvanceViaWaypoints(_lastKnown, chaseSpeed * Mathf.Lerp(.78f, .94f, Difficulty01));
                    _searching = true;
                    _searchUntil = 0f;
                }
                else
                {
                    // Arrived at last known: clear the corner with a short search sweep.
                    if (_searching)
                    {
                        _searching = false;
                        _searchUntil = now + Mathf.Lerp(.8f, 1.6f, Difficulty01);
                        _nextSearchTurn = 0f;
                        _searchLookDir = toClue.sqrMagnitude > .01f ? toClue.normalized : transform.forward;
                        _searchYaw = 0f;
                    }
                    if (now < _searchUntil)
                    {
                        _state = BotState.Search;
                        PerformSearchSweep();
                    }
                    else
                    {
                        _hasLastKnown = false;
                        _state = BotState.Hold;
                        ApplyGravityAndMove(Vector3.zero);
                    }
                }
            }
            else
            {
                _hasLastKnown = _searching = false;
                _searchUntil = 0f;
                if (!_freeForAll && (TryExecuteTeamPlan() || TryHoldDefusePost()))
                {
                    _state = ResolvePlanState();
                    return;
                }
                _state = BotState.Patrol;
                Patrol();
            }
        }

        private BotState ResolvePlanState()
        {
            if (!TeamPlan.HasDestination) return BotState.Hold;
            return TeamPlan.Phase switch
            {
                BotTeamPhase.Attack => BotState.Push,
                BotTeamPhase.Retake => BotState.Retake,
                BotTeamPhase.Recover => BotState.Rotate,
                BotTeamPhase.PostPlant => BotState.Hold,
                BotTeamPhase.Defend => BotState.Rotate,
                _ => BotState.Rotate
            };
        }

        private void PerformSearchSweep()
        {
            if (Time.time >= _nextSearchTurn)
            {
                _nextSearchTurn = Time.time + Random.Range(.25f, .45f);
                _searchYaw = Mathf.Clamp(_searchYaw + Random.Range(-70f, 70f), -110f, 110f);
                if (Mathf.Abs(_searchYaw) < 15f) _searchYaw = _searchYaw < 0 ? -35f : 35f;
            }
            Vector3 baseDir = _searchLookDir.sqrMagnitude > .01f ? _searchLookDir : transform.forward;
            Vector3 look = Quaternion.Euler(0f, _searchYaw, 0f) * baseDir;
            look = AvoidWallStare(look);
            RotateTowards(look, 5.5f);
            ApplyGravityAndMove(Vector3.zero);
        }

        private Vector3 AvoidWallStare(Vector3 desiredDir)
        {
            if (desiredDir.sqrMagnitude < .001f) return transform.forward;
            Vector3 dir = desiredDir.normalized;
            Vector3 origin = transform.position + Vector3.up * 1.45f;
            if (Physics.Raycast(origin, dir, out RaycastHit hit, 1.2f, sightMask, QueryTriggerInteraction.Ignore))
            {
                // Don't stare at a wall up close; bias toward open side.
                Vector3 right = Vector3.Cross(Vector3.up, dir);
                bool rightOpen = !Physics.Raycast(origin, right, 1.5f, sightMask, QueryTriggerInteraction.Ignore);
                bool leftOpen = !Physics.Raycast(origin, -right, 1.5f, sightMask, QueryTriggerInteraction.Ignore);
                if (rightOpen && !leftOpen) return Vector3.Slerp(dir, right, .6f).normalized;
                if (leftOpen && !rightOpen) return Vector3.Slerp(dir, -right, .6f).normalized;
                return Vector3.Slerp(dir, (_routeOffset % 2 == 0 ? right : -right), .5f).normalized;
            }
            return dir;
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
            _teamDirector?.ObserveContact(this, _lastKnown, Time.time);
            for (int i = 0; i < Mathf.Min(ActiveBots.Count, BotTeamDirector.MaxRegisteredBots); i++)
            {
                BotAI ally = ActiveBots[i];
                if (ally == null || ally == this || ally._isDead || ally._seesPlayer ||
                    ally._freeForAll || Team == BotTeam.Unknown || ally.Team != Team || !ally.LocalSimulationAllowed ||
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
                for (int i = 0; i < Mathf.Min(_waypoints.Length, RoleAssignment.MaxAnchors); i++)
                {
                    Transform point = _waypoints[i];
                    if (point == null || Mathf.Abs(point.position.y - transform.position.y) > 1.5f) continue;
                    float distance = (point.position - transform.position).sqrMagnitude;
                    if (distance < 1 || distance > 13f * 13f) continue;
                    if (!BotNavigationGraph.TryWorldClearForAgent(point.position + Vector3.up * 1.35f,
                        _lastKnown + Vector3.up * 1.35f, 0, out bool exposed)) break;
                    if (exposed) continue;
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
            if (_isDead || !_initialized || !LocalSimulationAllowed || _seesPlayer || radius <= 0f ||
                !BotTeamRules.Finite(position) || !BotTeamRules.Finite(radius)) return;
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

        // Runs once per spawn, during BuyFreeze (or training warmup). The
        // round income is settled on the first buy attempt of a new round by
        // comparing the public scoreboard against the last settled round.
        private void TryBuyUtilities()
        {
            if (!LocalSimulationAllowed || _isDead || _boughtThisSpawn || _economy == null || _game == null) return;
            SyncDifficultyProfile();
            int round = _game.RoundNumber;
            if (_economy.LastBuyRound != round)
            {
                if (_economy.LastRound > 0 && round > _economy.LastRound)
                {
                    bool won = Team == BotTeam.CounterTerrorists ?
                        _game.CtScore > _economy.LastCtScore : _game.TScore > _economy.LastTScore;
                    if (won)
                    {
                        _economy.Money = EconomyManager.ClampMoney(_economy.Money + EconomyManager.RewardRoundWin());
                        _economy.LossStreak = 0;
                    }
                    else
                    {
                        int[] bonus = { 1400, 1900, 2400, 2900, 3400 };
                        _economy.Money = EconomyManager.ClampMoney(
                            _economy.Money + bonus[Mathf.Min(_economy.LossStreak, bonus.Length - 1)]);
                        _economy.LossStreak++;
                    }
                }
                else if (round < _economy.LastRound)
                {
                    _economy.Money = EconomyManager.ClampMoney(_game.startingMoney);
                    _economy.LossStreak = 0;
                }
                _economy.LastRound = round;
                _economy.LastCtScore = _game.CtScore; _economy.LastTScore = _game.TScore;
                _economy.LastBuyRound = round;
                _ecoRoundPlanned = ShouldEcoRound(round);
            }
            _boughtThisSpawn = true;
            BuyLoadoutForRound();
            // Deterministic per-seat buy order (even seat: smoke first).
            int seat = GetSeat();
            bool fullBuy = !_ecoRoundPlanned && _economy.Money >= 2500;
            if (fullBuy)
            {
                if (seat % 2 == 0) { TryBuyUtility(UtilityType.Smoke, SmokePrice); TryBuyUtility(UtilityType.Flash, FlashPrice); TryBuyUtility(UtilityType.HE, 300); }
                else { TryBuyUtility(UtilityType.Flash, FlashPrice); TryBuyUtility(UtilityType.Smoke, SmokePrice); TryBuyUtility(UtilityType.HE, 300); }
            }
            else if (_economy.Money >= 600)
            {
                // Force/eco: prioritize one flash or HE over smoke.
                if (seat % 2 == 0) TryBuyUtility(UtilityType.Flash, FlashPrice);
                else TryBuyUtility(UtilityType.HE, 300);
            }
        }

        private void TryBuyUtility(UtilityType type, int price)
        {
            if (_utility == null || _economy.Money < price || !_utility.CanAdd(type)) return;
            if (!_utility.Add(type)) return;
            _economy.Money = EconomyManager.ClampMoney(_economy.Money - price);
            _audio?.PlaySoundAtPoint(SoundType.BuySuccess, transform.position, .3f);
        }

        private void BuyLoadoutForRound()
        {
            if (_economy == null) return;

            bool ct = Team == BotTeam.CounterTerrorists;
            int money = _economy.Money;
            int half = _game != null && _game.MatchRules != null ? _game.MatchRules.HalfRounds : 12;
            bool pistolRound = _game != null && (_game.RoundNumber == 1 || _game.RoundNumber == (half + 1));
            bool fullBuyMoney = money >= (ct ? 4200 : 3700);
            bool forceBuy = !fullBuyMoney && money >= 2000 && _economy.LossStreak >= 2;
            bool eco = _ecoRoundPlanned && !pistolRound && !forceBuy && !fullBuyMoney;

            // Armor/helmet: buy with full/force buys; on eco skip unless rich enough to keep save.
            if (!eco)
            {
                if (!_hasArmor && money >= 650)
                {
                    _economy.Money = EconomyManager.ClampMoney(_economy.Money - 650);
                    money = _economy.Money;
                    _hasArmor = true;
                }
                if (_hasArmor && !_hasHelmet && money >= 350 && (fullBuyMoney || forceBuy))
                {
                    _economy.Money = EconomyManager.ClampMoney(_economy.Money - 350);
                    money = _economy.Money;
                    _hasHelmet = true;
                }
            }
            else if (!_hasArmor && money >= 650 && money < 1400)
            {
                // Light eco armor if it doesn't ruin next round.
                _economy.Money = EconomyManager.ClampMoney(_economy.Money - 650);
                money = _economy.Money;
                _hasArmor = true;
            }

            if (_health != null && (_hasArmor || _hasHelmet))
            {
                var armor = new ArmorSystem();
                if (_hasArmor) armor.BuyBodyArmor();
                if (_hasHelmet) armor.BuyHelmet();
                _health.EquipArmor(armor);
            }

            WeaponId desired = ChooseWeaponForBudget(money, pistolRound, eco, forceBuy);
            WeaponDefinition def = WeaponDatabase.GetDefinition(desired);
            int price = def != null ? def.price : 0;

            if (def != null && price > 0 && money >= price)
            {
                _economy.Money = EconomyManager.ClampMoney(_economy.Money - price);
                EquipWeapon(desired);
            }
            else
            {
                WeaponId affordable = ChooseAffordableWeapon(_economy.Money, eco);
                WeaponDefinition affordableDef = WeaponDatabase.GetDefinition(affordable);
                if (affordableDef != null && affordableDef.price > 0 && _economy.Money >= affordableDef.price)
                {
                    _economy.Money = EconomyManager.ClampMoney(_economy.Money - affordableDef.price);
                    EquipWeapon(affordable);
                }
                else
                {
                    EquipWeapon(ct ? WeaponId.SilencedPistol : WeaponId.Glock);
                }
            }

            _economy.Money = EconomyManager.ClampMoney(_economy.Money);
        }

        private bool ShouldEcoRound(int round)
        {
            if (_game == null || _economy == null) return false;
            int half = _game.MatchRules != null ? _game.MatchRules.HalfRounds : 12;
            if (round == 1 || round == (half + 1)) return false; // pistol round
            int money = _economy.Money;
            bool ct = Team == BotTeam.CounterTerrorists;
            int minFull = ct ? 4200 : 3700;
            if (money >= minFull) return false;
            // Save if close to a proper buy next round (loss bonus will help).
            int[] bonus = { 1400, 1900, 2400, 2900, 3400 };
            int nextBonus = bonus[Mathf.Min(_economy.LossStreak, bonus.Length - 1)];
            int projected = money + nextBonus;
            if (projected >= minFull + 800 && money < 2000) return true;
            // Force if team is on bad loss streak and we have some money.
            if (_economy.LossStreak >= 2 && money >= 2000) return false;
            return money < 2000;
        }

        private WeaponId ChooseWeaponForBudget(int money, bool pistolRound, bool eco, bool forceBuy)
        {
            bool ct = Team == BotTeam.CounterTerrorists;
            int seat = GetSeat();

            if (pistolRound)
            {
                if (money >= 700 && seat % 3 == 0) return WeaponId.Deagle;
                if (money >= 500 && seat % 2 == 0) return WeaponId.AutoPistol;
                return ct ? WeaponId.SilencedPistol : WeaponId.Glock;
            }

            if (eco)
            {
                if (money >= 1050 && seat % 4 == 0) return WeaponId.Shotgun;
                if (money >= 700 && seat % 2 == 0) return WeaponId.Deagle;
                if (money >= 500) return WeaponId.AutoPistol;
                return ct ? WeaponId.SilencedPistol : WeaponId.Glock;
            }

            // Full/force buys.
            if (money >= 5200 && Difficulty01 >= 0.55f && seat % 5 == 0 && !forceBuy)
                return WeaponId.AWP;
            if (money >= (ct ? 3100 : 2700))
                return ct ? WeaponId.M4A4 : WeaponId.AK47;
            if (forceBuy)
            {
                if (money >= 1700) return seat % 2 == 0 ? WeaponId.Scout : WeaponId.SilencedSMG;
                if (money >= 1500) return WeaponId.SilencedSMG;
                if (money >= 1050) return WeaponId.Shotgun;
                if (money >= 700) return WeaponId.Deagle;
            }
            if (money >= 1700)
                return seat % 2 == 0 ? WeaponId.Scout : WeaponId.LMG;
            if (money >= 1500)
                return WeaponId.SilencedSMG;
            if (money >= 1050)
                return WeaponId.Shotgun;
            if (money >= 700)
                return WeaponId.Deagle;
            return ct ? WeaponId.SilencedPistol : WeaponId.Glock;
        }

        private WeaponId ChooseAffordableWeapon(int money, bool eco)
        {
            bool ct = Team == BotTeam.CounterTerrorists;
            if (!eco)
            {
                if (money >= (ct ? 3100 : 2700)) return ct ? WeaponId.M4A4 : WeaponId.AK47;
                if (money >= 1700) return WeaponId.Scout;
                if (money >= 1500) return WeaponId.SilencedSMG;
            }
            if (money >= 1050) return WeaponId.Shotgun;
            if (money >= 700) return WeaponId.Deagle;
            if (money >= 500) return WeaponId.AutoPistol;
            return ct ? WeaponId.SilencedPistol : WeaponId.Glock;
        }

        private int GetSeat()
        {
            if (!string.IsNullOrEmpty(_botName))
            {
                for (int i = _botName.Length - 1; i >= 0; i--)
                    if (char.IsDigit(_botName[i])) return _botName[i] - '0';
            }
            return Mathf.Abs(GetInstanceID() % 10);
        }

        // Item 107 rotation sync: the planner may flip the attacked site
        // (fake-plant abort); the carrier must retarget its plant site, and a
        // fake plant interrupted by that flip plays its abort cue exactly once.
        private void SyncCarrierSiteFromPlan()
        {
            if (!isBombCarrier || _hasPlanted || _game == null || targetBombsite == null ||
                TeamPlan.Role != BotTeamRole.Carrier || !TeamPlan.HasDestination) return;
            Transform wanted = TeamPlan.Site == 1 && _game.CurrentGameMode != GameMode.Wingman &&
                _game.bombSiteB != null ? _game.bombSiteB : _game.bombSiteA;
            if (wanted == null || wanted == targetBombsite) return;
            targetBombsite = wanted;
            targetSiteName = TeamPlan.Site == 1 ? "B" : "A";
            _plantProgress = 0f; _fakePlantBeat = 0;
            if (_wasFakePlanting)
            {
                _wasFakePlanting = false;
                _audio?.PlaySoundAtPoint(SoundType.BombDefuseStart, transform.position, .8f);
            }
        }

        private bool TryPlayObjective()
        {
            if (Team == BotTeam.Terrorists && !isBombCarrier && TeamPlan.Role == BotTeamRole.RecoverBomb &&
                _game != null && _game.TryGetRadarDroppedC4(out Vector3 dropped) &&
                CanObservePosition(dropped, 18f) && (transform.position - dropped).sqrMagnitude <= 2.25f)
            {
                targetBombsite = _defusePlanSite;
                if (targetBombsite != null)
                {
                    targetSiteName = targetBombsite == _game.bombSiteB ? "B" : "A";
                    isBombCarrier = true;
                    if (OnBombPlantedByBot == null) OnBombPlantedByBot = CreateGamePlantCallback();
                }
                return true;
            }
            if (Team == BotTeam.Terrorists && isBombCarrier && !_hasPlanted && targetBombsite != null && _objective == null &&
                (_game == null || _game.CurrentGameMode != GameMode.Deathmatch))
            {
                Transform plantSite = _game != null && _game.CurrentGameMode == GameMode.Wingman ? _game.bombSiteA : targetBombsite;
                if (plantSite == null) return false;
                Vector3 destination = TeamPlan.Role == BotTeamRole.Carrier && TeamPlan.HasDestination
                    ? TeamPlan.Destination : plantSite.position;
                bool lineChecked = BotNavigationGraph.TryWorldClearForAgent(transform.position + Vector3.up * .65f,
                    plantSite.position + Vector3.up * .15f, 0, out bool lineOpen);
                if (BombInteractionRules.InSite(transform.position, plantSite.position, 2.6f) && _cc.isGrounded &&
                    lineChecked && lineOpen)
                {
                    _plantProgress = BombInteractionRules.Advance(_plantProgress, true, Time.deltaTime, BombInteractionRules.PlantSeconds);
                    // Item 107: a fake plant ticks like a real one (audible to
                    // the human and fed to the CT side as plant-sound contact)
                    // but never completes; the planner aborts it at partial
                    // progress and rotates the side to the other site.
                    if (TeamPlan.FakePlant)
                    {
                        _wasFakePlanting = true;
                        int beat = Mathf.FloorToInt(_plantProgress * 6f);
                        if (beat != _fakePlantBeat)
                        {
                            _fakePlantBeat = beat;
                            _audio?.PlaySoundAtPoint(SoundType.ScopeClick, transform.position, .65f);
                            _teamDirector?.ObservePlantSound(transform.position);
                        }
                    }
                    else _wasFakePlanting = false;
                    ApplyGravityAndMove(Vector3.zero);
                    if (_plantProgress >= 1)
                    {
                        // Mark planted even without a callback so a RecoverBomb carrier never soft-locks on the site.
                        _hasPlanted = true; isBombCarrier = false;
                        OnBombPlantedByBot?.Invoke(transform.position,
                            _game != null && _game.CurrentGameMode == GameMode.Wingman ? "A" : targetSiteName);
                    }
                }
                else { _plantProgress = 0; _fakePlantBeat = 0; AdvanceViaWaypoints(destination, chaseSpeed * .9f); }
                return true;
            }

            if (_objective == null || _objective.IsFinished || !_objective.isAuthoritative)
            {
                LeaveDefuse();
                return false;
            }

            if (Team == BotTeam.CounterTerrorists && TeamPlan.Role == BotTeamRole.Defuser &&
                _teamDirector != null && _teamDirector.TryGetKnownBombPosition(this, out Vector3 objectivePosition))
            {
                bool lineChecked = BotNavigationGraph.TryWorldClearForAgent(transform.position + Vector3.up * .65f,
                    objectivePosition + Vector3.up * .15f, 0, out bool lineOpen);
                if (BombInteractionRules.InSite(transform.position,objectivePosition,BombInteractionRules.DefuseRadius) &&
                    _cc.isGrounded && lineChecked && lineOpen)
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
            return TryExecuteTeamPlan();
        }

        // Mirrors the carrier assignment in GameManager (HandleBombPlanted is private there);
        // the completion branch above still marks planted if this cannot be created.
        private Action<Vector3, string> CreateGamePlantCallback()
        {
            if (_game == null) return null;
            try
            {
                var method = typeof(GameManager).GetMethod("HandleBombPlanted",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                    null, new[] { typeof(Vector3), typeof(string) }, null);
                return method != null ? (Action<Vector3, string>)Delegate.CreateDelegate(
                    typeof(Action<Vector3, string>), _game, method) : null;
            }
            catch (Exception) { return null; }
        }

        internal void SetTeamObjective(PlantedBomb objective)
        {
            if (_objective != objective) LeaveDefuse();
            _objective = objective;
        }

        internal bool CanObservePosition(Vector3 position, float range)
        {
            if (!BotTeamRules.Finite(position)) return false;
            Vector3 eye = transform.position + Vector3.up * 1.55f;
            Vector3 point = position + Vector3.up * .2f;
            Vector3 delta = point - eye;
            float distance = delta.magnitude;
            if (distance > range || distance < .01f || distance > 5f && Vector3.Dot(transform.forward, delta / distance) <
                Mathf.Cos(Mathf.Clamp(sightFov * .5f, 0f, 180f) * Mathf.Deg2Rad)) return false;
            if (GrenadeSmoke.BlocksSight(eye, point)) return false;
            if (!TryNearestOtherHit(eye, delta / distance, distance + .05f, out RaycastHit hit)) return true;
            // The observed objective itself is allowed as the terminal hit; world geometry is not.
            return _objective != null && (hit.collider.transform == _objective.transform ||
                hit.collider.transform.IsChildOf(_objective.transform));
        }

        private bool TryExecuteTeamPlan()
        {
            if (!TeamPlan.HasDestination || TeamPlan.Role == BotTeamRole.None) return false;
            Vector3 delta = TeamPlan.Destination - transform.position;
            if (delta.sqrMagnitude > 2.25f)
            {
                _utilityAimUntil = 0f;
                _holdRotateAt = 0f;
                float speed = patrolSpeed;
                bool urgent = TeamPlan.Role == BotTeamRole.Entry || TeamPlan.Role == BotTeamRole.Defuser ||
                    TeamPlan.Role == BotTeamRole.RecoverBomb || TeamPlan.Phase == BotTeamPhase.Retake;
                bool push = TeamPlan.Phase == BotTeamPhase.Attack || TeamPlan.Phase == BotTeamPhase.Retake;
                if (urgent) speed = chaseSpeed;
                else if (push) speed = Mathf.Lerp(patrolSpeed, chaseSpeed, .75f);
                else if (TeamPlan.Phase == BotTeamPhase.Defend) speed = patrolSpeed * .95f;
                AdvanceViaWaypoints(TeamPlan.Destination, speed);
            }
            else
            {
                // Item 102: at the plan's execution point a designated thrower
                // throws its registered lineup before the entry proceeds.
                if (TryThrowPlannedUtility()) return true;
                Vector3 look = TeamPlan.LookAt - transform.position; look.y = 0;
                float scanAmp = TeamPlan.HoldPosition ? 38f : 24f;
                float scan = Mathf.Sin(Time.time * .7f + TeamPlan.Lane) * scanAmp;
                Vector3 desired = look.sqrMagnitude > .01f ? look.normalized : transform.forward;
                desired = Quaternion.Euler(0, scan, 0) * desired;
                desired = AvoidWallStare(desired);
                RotateTowards(desired, 4.5f);
                ApplyGravityAndMove(Vector3.zero);

                // Rotate by timer/objective: if held here too long with no contact, refresh route so the bot can reposition.
                if (_holdRotateAt <= 0f) _holdRotateAt = Time.time + Random.Range(4.0f, 8.0f);
                if (Time.time >= _holdRotateAt && !_seesPlayer && !TeamPlan.HoldPosition)
                {
                    _holdRotateAt = 0f;
                    _plannedRoute.Clear();
                    _nextRouteEvaluation = 0f;
                }
            }
            return true;
        }

        // Item 102: grounded lineup throw from the plan execution point. The
        // launch velocity is ballistic-solved to the registered target and
        // the grenade then flies/bounces under GrenadeBehavior physics like
        // a human throw (no jumpthrow bonus: the bot stays grounded).
        private bool TryThrowPlannedUtility()
        {
            if (!TeamPlan.HasUtilityTarget || _seesPlayer || _utility == null ||
                _utility.GetCount(TeamPlan.UtilityKind) <= 0) return false;
            Vector3 toTarget = TeamPlan.UtilityTarget - transform.position;
            if (toTarget.sqrMagnitude < .25f) return false;
            Vector3 flat = toTarget; flat.y = 0f;
            if (flat.sqrMagnitude > .01f) RotateTowards(flat.normalized, 8f);
            if (_utilityAimUntil <= 0f)
            {
                _utilityAimUntil = Time.time + .35f;
                ApplyGravityAndMove(Vector3.zero);
                return true;
            }
            if (Time.time < _utilityAimUntil) { ApplyGravityAndMove(Vector3.zero); return true; }
            _utilityAimUntil = 0f;
            Vector3 origin = transform.position + Vector3.up * 1.55f + transform.forward * .45f;
            float gravity = Mathf.Abs(Physics.gravity.y) > .01f ? Mathf.Abs(Physics.gravity.y) : 9.81f;
            if (!BotBallistics.TrySolve(origin, TeamPlan.UtilityTarget, 14f, gravity, out Vector3 velocity, out _))
                return false;
            if (!_utility.Use(TeamPlan.UtilityKind)) return false;
            SpawnBotGrenade(TeamPlan.UtilityKind, origin, velocity);
            _audio?.PlaySoundAtPoint(SoundType.WeaponDropPickup, origin, .6f);
            return true;
        }

        private bool TryOpportunisticUtility()
        {
            if (_utility == null || Time.time < _nextOpportunisticUtility || _reloadUntil > Time.time) return false;
            if (!_hasLastKnown || _playerTarget == null) return false;
            float dist = Vector3.Distance(transform.position, _lastKnown);
            if (dist < 4f || dist > 30f) return false;

            // Situational chance: harder bots use utility more, push/retake increases chance.
            float chance = Mathf.Lerp(.03f, .14f, Difficulty01);
            if (TeamPlan.Phase == BotTeamPhase.Attack || TeamPlan.Phase == BotTeamPhase.Retake) chance += .04f;
            if (_fightMove == FightMove.Retreat) chance -= .03f;
            if (Random.value > Mathf.Clamp01(chance)) { _nextOpportunisticUtility = Time.time + 1.8f; return false; }

            UtilityType type;
            if (HasFlashUtility && dist > 7f && (TeamPlan.Role == BotTeamRole.Entry || _fightMove == FightMove.Advance || TeamPlan.Phase == BotTeamPhase.Attack))
                type = UtilityType.Flash;
            else if (HasHeUtility && dist < 16f)
                type = UtilityType.HE;
            else if (HasFlashUtility)
                type = UtilityType.Flash;
            else if (HasSmokeUtility && (TeamPlan.Phase == BotTeamPhase.Retake || _state == BotState.Retreat) && dist > 10f)
                type = UtilityType.Smoke;
            else if (HasHeUtility)
                type = UtilityType.HE;
            else return false;

            if (_utility.GetCount(type) <= 0) return false;

            Vector3 target = _lastKnown + Vector3.up * (type == UtilityType.HE ? .2f : 1.1f);
            if (type == UtilityType.Smoke) target = _lastKnown + Vector3.up * .15f;
            // Don't throw blindly through a wall right in front of us.
            Vector3 origin = transform.position + Vector3.up * 1.55f + transform.forward * .45f;
            Vector3 toTarget = target - origin;
            if (toTarget.sqrMagnitude < .25f) return false;
            if (Physics.Raycast(origin, toTarget.normalized, out RaycastHit wallHit, Mathf.Min(6f, toTarget.magnitude), sightMask, QueryTriggerInteraction.Ignore))
            {
                if (_playerTarget == null || (wallHit.collider.transform != _playerTarget && !wallHit.collider.transform.IsChildOf(_playerTarget)))
                    return false;
            }

            // Avoid flashing teammate right in front.
            if (type == UtilityType.Flash)
            {
                for (int i = 0; i < Mathf.Min(ActiveBots.Count, BotTeamDirector.MaxRegisteredBots); i++)
                {
                    BotAI ally = ActiveBots[i];
                    if (!IsFriendlyBot(ally)) continue;
                    Vector3 toAlly = ally.transform.position - transform.position;
                    float d = toAlly.magnitude;
                    if (d < 5f && d > .1f && Vector3.Dot(transform.forward, toAlly / d) > .55f)
                        return false;
                }
            }

            float gravity = Mathf.Abs(Physics.gravity.y) > .01f ? Mathf.Abs(Physics.gravity.y) : 9.81f;
            float throwSpeed = type == UtilityType.HE ? 16f : 14f;
            if (!BotBallistics.TrySolve(origin, target, throwSpeed, gravity, out Vector3 velocity, out _))
                return false;
            if (!_utility.Use(type)) return false;

            SpawnBotGrenade(type, origin, velocity);
            _audio?.PlaySoundAtPoint(SoundType.WeaponDropPickup, origin, .55f);
            _nextOpportunisticUtility = Time.time + Random.Range(7f, 13f) * Mathf.Lerp(1.2f, .8f, Difficulty01);
            _nextBurst = Mathf.Max(_nextBurst, Time.time + .35f);
            return false; // throw is instant; keep fighting same tick
        }

        // Same offline projectile GrenadeThrowController spawns for the human
        // (SpawnProjectile is private there); bot throws stay local/offline.
        private void SpawnBotGrenade(UtilityType type, Vector3 position, Vector3 velocity)
        {
            GameObject grenade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            grenade.name = $"BotGrenade_{type}";
            grenade.transform.position = position;
            grenade.transform.localScale = Vector3.one * GrenadeBehavior.CollisionRadius * 2f;
            grenade.GetComponent<Collider>().enabled = false;
            var renderer = grenade.GetComponent<Renderer>();
            var props = new MaterialPropertyBlock();
            Color color = type switch
            {
                UtilityType.Smoke => Color.gray,
                UtilityType.Flash => Color.white,
                UtilityType.HE => new Color(.35f, .42f, .28f),
                UtilityType.Molotov or UtilityType.Incendiary => new Color(1f, .45f, .1f),
                _ => Color.white
            };
            props.SetColor("_Color", color);
            renderer.SetPropertyBlock(props);
            grenade.AddComponent<GrenadeBehavior>().Launch(type, gameObject, velocity);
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
                Vector3 desired = towardSite.sqrMagnitude > .1f ? towardSite.normalized : transform.forward;
                desired = AvoidWallStare(Quaternion.Euler(0f, scan, 0f) * desired);
                RotateTowards(desired, 4.2f);
                ApplyGravityAndMove(Vector3.zero);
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
            return TryRouteOpen(target, range, out bool clear) && clear;
        }

        private bool TryRouteOpen(Vector3 target, float range, out bool clear)
        {
            clear = false;
            var rayOrigin = transform.position + Vector3.up * 1.05f;
            var ray = target + Vector3.up * 1.05f - rayOrigin;
            float length = Mathf.Min(ray.magnitude, range);
            if (length <= .35f) { clear = true; return true; }
            return BotNavigationGraph.TryWorldClearForAgent(rayOrigin,
                rayOrigin + ray.normalized * Mathf.Max(0, length - .28f), 0, out clear);
        }

        private void AdvanceViaWaypoints(Vector3 target, float speed)
        {
            if (!BotTeamRules.Finite(target)) { ApplyGravityAndMove(Vector3.zero); return; }
            // Stuck recovery outside Patrol (deferred/blocked plans return without moving):
            // invalidate the route, force a replan and sidestep alternately.
            _advanceStuckTimer += Time.deltaTime;
            if (_advanceStuckTimer >= 1.6f)
            {
                _advanceStuckTimer = 0f;
                Vector3 toTarget = target - transform.position; toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 2.25f &&
                    (transform.position - _advanceCheckPos).sqrMagnitude < .1225f)
                {
                    _plannedRoute.Clear(); _routeStep = 0;
                    _nextRouteEvaluation = _nextDirectRouteCheck = 0f; _directRouteClear = false;
                    _routingWaypoint = null;
                    _advanceSidestepSide = -_advanceSidestepSide;
                    _advanceSidestepDir = Vector3.Cross(Vector3.up, toTarget.normalized) * _advanceSidestepSide;
                    _advanceSidestepUntil = Time.time + .6f;
                }
                _advanceCheckPos = transform.position;
            }
            if (Time.time < _advanceSidestepUntil && _advanceSidestepDir.sqrMagnitude > .001f)
            {
                RotateTowards(_advanceSidestepDir, 7f);
                ApplyGravityAndMove(_advanceSidestepDir * speed);
                return;
            }
            Vector3 destination = target;
            if (Time.time >= _nextDirectRouteCheck)
            {
                _nextDirectRouteCheck = Time.time + .4f + _routeOffset * .03f;
                if (!BotNavigationGraph.TryWalkableForAgent(transform.position, target, out _directRouteClear))
                    _directRouteClear = false;
            }
            if (_navigation != null && !_directRouteClear)
            {
                // Goal changes may invalidate a route, but cannot bypass the path/physics budget.
                if (!BotTeamRules.Finite(_routeGoal) || (_routeGoal - target).sqrMagnitude > 4f)
                {
                    _plannedRoute.Clear();
                    _routeStep = 0;
                    _routeGoal = target;
                    _nextRouteEvaluation = 0f;
                }
                if (Time.time >= _nextRouteEvaluation)
                {
                    _nextRouteEvaluation = Time.time + .8f + _routeOffset * .07f;
                    int lane = TeamPlan.Role != BotTeamRole.None ? TeamPlan.Lane : _routeOffset;
                    if (_navigation.PlanForAgent(transform.position, target, _routeScratch, FriendlyRoutePressure, lane))
                    {
                        _routeGoal = target; _routeStep = 0;
                        _plannedRoute.Clear(); _plannedRoute.AddRange(_routeScratch);
                    }
                    else if (!_navigation.LastPlanDeferred) { _plannedRoute.Clear(); _routeStep = 0; }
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
                // A deferred plan is a deliberate bounded-cost outcome. Do not fall through
                // into a second waypoint/raycast search in the same decision.
                if (_navigation.LastPlanDeferred)
                {
                    ApplyGravityAndMove(Vector3.zero);
                    return;
                }
            }
            bool routeAvailable = TryRouteOpen(target, 24f, out bool routeClear);
            if (!routeAvailable)
            {
                ApplyGravityAndMove(Vector3.zero);
                return;
            }
            if (_waypoints != null && _waypoints.Length > 0 && !routeClear)
            {
                Vector3 here = transform.position;
                if (Time.time >= _nextRouteEvaluation)
                {
                    _nextRouteEvaluation = Time.time + .48f;
                    _routingWaypoint = null;
                    float best = float.PositiveInfinity;
                    int count = _waypoints.Length;
                    for (int step = 0; step < Mathf.Min(count, 16); step++)
                    {
                        int i = (_currentWaypointIndex + step) % count;
                        Transform point = _waypoints[i];
                        if (point == null || (point.position - here).sqrMagnitude < 1.8f) continue;
                        if (!TryRouteOpen(point.position, 22f, out bool clear)) break;
                        if (!clear) continue;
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
            for (int i = 0; i < Mathf.Min(ActiveBots.Count, BotTeamDirector.MaxRegisteredBots); i++)
            {
                BotAI bot = ActiveBots[i];
                if (!IsFriendlyBot(bot)) continue;
                if (bot._routingWaypoint == waypoint || (bot.transform.position - waypoint.position).sqrMagnitude < 8f)
                    penalty += 7f;
            }
            return penalty;
        }

        private bool IsFriendlyBot(BotAI bot) => bot != null && bot != this && !bot._isDead && !_freeForAll &&
            !bot._freeForAll && Team != BotTeam.Unknown && bot.Team == Team;

        private float FriendlyRoutePressure(Vector3 position)
        {
            float pressure = 0;
            for (int i = 0; i < Mathf.Min(ActiveBots.Count, BotTeamDirector.MaxRegisteredBots); i++)
            {
                BotAI ally = ActiveBots[i];
                if (!IsFriendlyBot(ally)) continue;
                if ((ally.transform.position - position).sqrMagnitude < 9f) pressure += 4f;
                if (ally.TeamPlan.HasDestination && (ally.TeamPlan.Destination - position).sqrMagnitude < 9f) pressure += 6f;
            }
            // Distinct route corridors through the authored graph, using only friendly reservations.
            return pressure;
        }

        private bool SelectCombatTarget()
        {
            // Keep an observable opponent while tracking; replace dead/lost
            // targets only at the existing staggered perception interval.
            if (CanSeePlayer()) return true;
            Transform old = _playerTarget;
            Transform best = null;
            HealthSystem bestHealth = null;
            float closest = float.PositiveInfinity;
            if (_game != null) _humanTeam = BotTeamRules.FromTeam(_game.LocalPlayerTeam);
            if (_humanTarget != null && BotTeamRules.AreOpponents(Team, _humanTeam, _freeForAll, GetInstanceID(), _humanTarget.GetInstanceID()))
                Consider(_humanTarget, _humanHealth);
            int count = ActiveBots.Count;
            for (int scan = 0; scan < Mathf.Min(count, MaxTargetCandidatesPerScan); scan++)
            {
                BotAI other = ActiveBots[(_targetScanCursor + scan) % count];
                if (other != null && other.IsAliveForRadar && other.gameObject.activeInHierarchy &&
                    BotTeamRules.AreOpponents(Team, other.Team, _freeForAll, GetInstanceID(), other.GetInstanceID()))
                    Consider(other.transform, other._health);
            }
            if (count > 0) _targetScanCursor = (_targetScanCursor + MaxTargetCandidatesPerScan) % count;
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
            if (_playerTarget == null || !_playerTarget.gameObject.activeInHierarchy ||
                _playerHealth == null || _playerHealth.IsDead) return false;
            BotAI other = _playerTarget.GetComponent<BotAI>();
            BotTeam candidateTeam = other != null ? other.Team : _game != null ? BotTeamRules.FromTeam(_game.LocalPlayerTeam) : _humanTeam;
            if (!BotTeamRules.AreOpponents(Team, candidateTeam, _freeForAll, GetInstanceID(),
                other != null ? other.GetInstanceID() : _playerTarget.GetInstanceID())) return false;

            Vector3 eyePos = transform.position + Vector3.up * 1.55f;
            // This is an active perception query. Use the candidate's current pose only
            // after FOV + smoke + physics LOS; movement after this tick uses _lastKnown.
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
                float reloadTime = _equippedWeapon != null ? Mathf.Clamp(_equippedWeapon.reloadTime, 1.4f, 3.2f) : 2.2f;
                _reloadUntil = Time.time + reloadTime;
                _burstRemaining = 0; _hasCover = false; _nextCoverSearch = 0;
            }
            if (_reloadUntil > Time.time)
            {
                _state = BotState.Retreat;
                if (!TryMoveToCover())
                {
                    Vector3 away = _hasLastKnown ? (transform.position - _lastKnown) : -transform.forward;
                    away.y = 0f;
                    if (away.sqrMagnitude > .01f) ApplyGravityAndMove(ApplyObstacleAvoidance(away.normalized) * patrolSpeed);
                    else ApplyGravityAndMove(Vector3.zero);
                }
                return;
            }

            // Tracking between perception ticks uses the last observed point, not a hidden live pose.
            Vector3 toPlayer = _lastKnown - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;
            Vector3 dirToPlayer = dist > .001f ? toPlayer / dist : transform.forward;

            RotateTowards(dirToPlayer, Mathf.Lerp(9f, 15f, Difficulty01));
            if (Time.time - _visibleSince < GetReactionDelay())
            {
                // Reaction delay: hold/peek a bit instead of snapping shots.
                ApplyGravityAndMove(Vector3.zero);
                return;
            }

            if (Time.time >= _nextStrafeSwitchTime)
            {
                _strafeDir = Random.value > 0.5f ? 1f : -1f;
                _nextStrafeSwitchTime = Time.time + Random.Range(.7f, 1.6f) * Mathf.Lerp(1.2f, .85f, Difficulty01);
            }

            float preferred = GetPreferredCombatDistance();
            bool low = _health != null && _health.CurrentHealth < 32f;
            bool shouldPush = TeamPlan.Phase == BotTeamPhase.Attack || TeamPlan.Phase == BotTeamPhase.Retake || TeamPlan.Role == BotTeamRole.Entry;
            bool shouldHold = TeamPlan.HoldPosition || TeamPlan.Role == BotTeamRole.Support || TeamPlan.Role == BotTeamRole.Defender;
            if (Time.time >= _nextFightDecision)
            {
                // Retreat once per contact as a deliberate reposition, not permanent kiting.
                if (dist < preferred * .45f || (low && !_lowHealthRetreated && dist < preferred * 1.2f))
                {
                    _fightMove = FightMove.Retreat;
                    _lowHealthRetreated |= low;
                    _nextFightDecision = Time.time + Random.Range(.45f, .9f);
                }
                else if (dist > preferred * 1.35f && !shouldHold)
                {
                    float pushChance = Aggression01 + (shouldPush ? .18f : 0f);
                    _fightMove = (Random.value < pushChance) ? FightMove.Advance : FightMove.Peek;
                    _nextFightDecision = Time.time + Random.Range(.32f, .72f);
                }
                else
                {
                    float roll = Random.value;
                    float holdWeight = shouldHold ? .45f : .28f;
                    float strafeWeight = shouldHold ? .30f : .34f;
                    if (roll < holdWeight) _fightMove = FightMove.Hold;
                    else if (roll < holdWeight + strafeWeight) _fightMove = FightMove.Strafe;
                    else _fightMove = FightMove.Peek;
                    _nextFightDecision = Time.time + Random.Range(.25f, .65f);
                }
            }

            if (_fightMove == FightMove.Peek && Time.time >= _nextPeekSwitch)
            {
                _peekDir = -_peekDir;
                _peekReturnUntil = Time.time + Random.Range(.18f, .32f);
                _nextPeekSwitch = Time.time + Random.Range(.35f, .7f);
            }

            if (_fightMove == FightMove.Retreat) _state = BotState.Retreat;

            Vector3 strafeVec = Vector3.Cross(Vector3.up, dirToPlayer) * _strafeDir;
            Vector3 peekVec = Vector3.Cross(Vector3.up, dirToPlayer) * _peekDir;
            Vector3 intent = _fightMove switch
            {
                FightMove.Retreat => (-dirToPlayer + strafeVec * .55f).normalized,
                FightMove.Advance => (dirToPlayer + strafeVec * .35f).normalized,
                FightMove.Strafe => strafeVec.normalized,
                FightMove.Peek => (peekVec + (Time.time < _peekReturnUntil ? Vector3.zero : -peekVec * .15f)).normalized,
                _ => Vector3.zero
            };

            float pace = _fightMove switch
            {
                FightMove.Advance => chaseSpeed * Mathf.Lerp(.85f, 1f, Aggression01),
                FightMove.Retreat => chaseSpeed * .95f,
                FightMove.Peek => patrolSpeed * 1.05f,
                FightMove.Strafe => patrolSpeed * .9f,
                _ => 0f
            };

            if (intent.sqrMagnitude > .001f)
            {
                Vector3 moved = ApplyObstacleAvoidance(intent);
                if (moved.sqrMagnitude < .01f)
                {
                    _strafeDir = -_strafeDir; // blocked while strafing/peeking: flip
                    moved = ApplyObstacleAvoidance(-intent);
                }
                ApplyGravityAndMove(moved.sqrMagnitude > .001f ? moved * pace : Vector3.zero);
            }
            else ApplyGravityAndMove(Vector3.zero);

            if (_burstRemaining == 0 && Time.time >= _nextBurst)
            {
                int minBurst = _equippedWeapon != null && _equippedWeapon.isAutomatic ? 2 : 1;
                int maxBurst = _equippedWeapon != null && _equippedWeapon.isAutomatic ? (Difficulty01 > .6f ? 4 : 3) : 2;
                _burstRemaining = Random.Range(minBurst, maxBurst + 1);
            }

            if (_burstRemaining > 0 && Time.time >= _nextFireTime && CanSeePlayer())
            {
                FireAtPlayer();
                _roundsInMagazine = Mathf.Max(0, _roundsInMagazine - 1);
                _burstRemaining--;
                float weaponCadence = _equippedWeapon != null && _equippedWeapon.fireRate > 0.01f ? (1f / _equippedWeapon.fireRate) : fireInterval;
                float cadence = Mathf.Max(weaponCadence, fireInterval * .22f);
                _nextFireTime = Time.time + Mathf.Clamp(cadence * Random.Range(.95f, 1.15f), .07f, .35f);
                if (_burstRemaining == 0)
                    _nextBurst = Time.time + fireInterval * Random.Range(1.2f, 2.4f) * Mathf.Lerp(1.25f, .85f, Difficulty01);
            }
        }

        private float GetPreferredCombatDistance()
        {
            float preferred = Mathf.Max(3f, preferredCombatDistance);
            if (_equippedWeapon == null) return preferred;
            if (_equippedWeapon.id == WeaponId.AWP || _equippedWeapon.id == WeaponId.Scout) return Mathf.Max(preferred, 18f);
            if (_equippedWeapon.slot == WeaponSlot.Secondary) return Mathf.Max(5f, preferred * .75f);
            if (_equippedWeapon.id == WeaponId.Shotgun) return Mathf.Min(preferred, 7f);
            return preferred;
        }

        private void FireAtPlayer()
        {
            Vector3 eyePos = transform.position + Vector3.up * 1.5f;
            // Aim at last observed point (perception owns visibility); no live hidden pose.
            Vector3 targetPos = _lastKnown + Vector3.up * 1.25f;
            Vector3 dir = (targetPos - eyePos);
            float distance = dir.magnitude;
            if (distance < .0001f) return;
            dir /= distance;

            float settling = Mathf.Lerp(1.4f, .72f, Mathf.Clamp01((Time.time - _visibleSince) / Mathf.Lerp(1.8f, 1.0f, Difficulty01)));
            float movementPenalty = _cc != null && _cc.velocity.sqrMagnitude > 2.2f ? 1.35f : 1f;
            float stancePenalty = _fightMove == FightMove.Advance ? 1.15f : (_fightMove == FightMove.Hold ? .9f : 1f);
            float firstShotBonus = Time.time - _visibleSince < .35f ? .95f : 1f;
            float error = GetAimErrorForShot(distance) * settling * movementPenalty * stancePenalty * firstShotBonus;
            // Small vertical bias control so bots don't dump mags into the floor/wall forever.
            float yaw = Random.Range(-error, error);
            float pitch = Random.Range(-error * .75f, error * .75f);
            Vector3 spreadDir = Quaternion.Euler(pitch, yaw, 0f) * dir;

            SoundType sound = _equippedWeapon != null ? _equippedWeapon.fireSound : SoundType.BotShot;
            _audio?.PlaySoundAtPoint(sound, eyePos, 0.55f);
            GetComponentInChildren<MirageOperatorModel>()?.PulseShot(.55f);

            float range = _equippedWeapon != null ? Mathf.Max(sightRange, _equippedWeapon.range) : sightRange;
            if (!TryNearestOtherHit(eyePos, spreadDir, range, out RaycastHit hit))
                return;

            bool hitPlayer = IsPlayer(hit.collider.transform);
            if (hitPlayer && _playerHealth != null)
            {
                var region = HitboxMultipliers.RegionFromCapsule(hit.collider, hit.point);
                bool hs = region == HitboxRegion.Head;
                float damage = (_equippedWeapon != null ? _equippedWeapon.baseDamage : botDamage) * HitboxMultipliers.GetMultiplier(region);
                float pen = _equippedWeapon != null ? _equippedWeapon.armorPenetration : 0.72f;
                string weaponName = _equippedWeapon != null ? _equippedWeapon.displayName : (Team == BotTeam.CounterTerrorists ? "M4A4" : "AK-47");
                _playerHealth.TakeDamage(damage, _botName, weaponName, hs, pen);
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
                for (int i = 0; i < Mathf.Min(ActiveBots.Count, BotTeamDirector.MaxRegisteredBots); i++)
                {
                    BotAI other = ActiveBots[i];
                    if (!IsFriendlyBot(other)) continue;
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
            if (_isDead) return;
            // Kill reward for the killer bot's own economy (bot kills credit
            // the shooter's roster name, see FireAtPlayer).
            if (LocalSimulationAllowed && !string.IsNullOrEmpty(attacker) && attacker != _botName &&
                BotEconomies.TryGetValue(attacker, out BotEconomyState killerEconomy))
                killerEconomy.Money = EconomyManager.ClampMoney(killerEconomy.Money + 300);
            _teamDirector?.CarrierLost(this, transform.position);
            _isDead = true;
            GetComponentInChildren<MirageOperatorModel>()?.Freeze();
            LeaveDefuse();
            if (!LocalSimulationAllowed) return;
            if (_cc != null) _cc.enabled = false;
            foreach (Collider col in GetComponentsInChildren<Collider>())
            {
                col.enabled = false;
            }
            transform.Rotate(Vector3.right * 85f);

            // Drop the bot's actual equipped weapon for pickup.
            WeaponId dropId = _equippedWeaponId;
            if (_equippedWeapon == null || _equippedWeapon.isMelee) dropId = Team == BotTeam.CounterTerrorists ? WeaponId.M4A4 : WeaponId.AK47;
            int dropMag = _equippedWeapon != null ? Mathf.Clamp(_roundsInMagazine, 0, _equippedWeapon.magazineSize) : 30;
            int dropReserve = _equippedWeapon != null ? _equippedWeapon.maxReserveAmmo : 90;
            _audio?.PlaySoundAtPoint(SoundType.WeaponDrop, transform.position, .55f);
            DroppedWeapon.Spawn(dropId, dropMag, dropReserve, transform.position + Vector3.up * 0.9f,
                new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), 2.2f, UnityEngine.Random.Range(-1.5f, 1.5f)));
        }
    }
}
