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
        private enum FightMove { Advance, Hold, Retreat, Strafe }
        private FightMove _fightMove;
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
        internal bool HasSmokeUtility => _utility != null && _utility.GetCount(UtilityType.Smoke) > 0;
        internal bool HasFlashUtility => _utility != null && _utility.GetCount(UtilityType.Flash) > 0;
        internal float CarrierPlantProgress => isBombCarrier && !_hasPlanted ? _plantProgress : 0f;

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
            _roundsInMagazine = 30; _reloadUntil = _nextBurst = 0; _plantProgress = 0;
            _utility = new UtilityInventory(); _boughtThisSpawn = false;
            _utilityAimUntil = 0f; _wasFakePlanting = false; _fakePlantBeat = 0;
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
            if (Time.time < blindUntil) return;
            if (_isDead || !_initialized) return;
            if (!LocalSimulationAllowed)
            {
                LeaveDefuse(); _plantProgress = 0; _seesPlayer = false;
                _teamDirector?.Leave(this); _teamDirector = null;
                return;
            }
            if (_game != null && !_game.IsTrainingMode && _game.CurrentRoundPhase != GameManager.LocalRoundPhase.Live)
            {
                // Item 102: bots buy their own smoke/flash during buy freeze,
                // from their own persistent economy (see BotEconomyState).
                if (_game.CurrentRoundPhase == GameManager.LocalRoundPhase.BuyFreeze) TryBuyUtilities();
                LeaveDefuse(); _plantProgress = 0; return;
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
                _roundsInMagazine = 30; _reloadUntil = 0f; _burstRemaining = 0;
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
            if (urgentDefuse && TryPlayObjective()) return;
            if (_reloadUntil > now && _hasLastKnown && TryMoveToCover()) return;
            if (_seesPlayer && _playerTarget != null && (_playerHealth == null || !_playerHealth.IsDead))
            {
                _plantProgress = 0f;
                LeaveDefuse();
                EngagePlayer();
            }
            else if (!_freeForAll && TryPlayObjective()) return;
            else if (_hasLastKnown && now < _lastKnownUntil && !TeamPlan.HoldPosition)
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
                if (!_freeForAll && (TryExecuteTeamPlan() || TryHoldDefusePost())) return;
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
            }
            _boughtThisSpawn = true;
            // Deterministic per-seat buy order (even seat: smoke first).
            int seat = !string.IsNullOrEmpty(_botName) && char.IsDigit(_botName[_botName.Length - 1]) ?
                _botName[_botName.Length - 1] - '0' : 0;
            if (seat % 2 == 0) { TryBuyUtility(UtilityType.Smoke, SmokePrice); TryBuyUtility(UtilityType.Flash, FlashPrice); }
            else { TryBuyUtility(UtilityType.Flash, FlashPrice); TryBuyUtility(UtilityType.Smoke, SmokePrice); }
        }

        private void TryBuyUtility(UtilityType type, int price)
        {
            if (_utility == null || _economy.Money < price || !_utility.CanAdd(type)) return;
            if (!_utility.Add(type)) return;
            _economy.Money = EconomyManager.ClampMoney(_economy.Money - price);
            _audio?.PlaySoundAtPoint(SoundType.BuySuccess, transform.position, .3f);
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
                float speed = TeamPlan.Role == BotTeamRole.Entry || TeamPlan.Role == BotTeamRole.Defuser ||
                    TeamPlan.Role == BotTeamRole.RecoverBomb ? chaseSpeed : patrolSpeed;
                AdvanceViaWaypoints(TeamPlan.Destination, speed);
            }
            else
            {
                // Item 102: at the plan's execution point a designated thrower
                // throws its registered lineup before the entry proceeds.
                if (TryThrowPlannedUtility()) return true;
                Vector3 look = TeamPlan.LookAt - transform.position; look.y = 0;
                float scan = Mathf.Sin(Time.time * .65f + TeamPlan.Lane) * 30f;
                RotateTowards(Quaternion.Euler(0, scan, 0) * look.normalized, 4f);
                ApplyGravityAndMove(Vector3.zero);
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
            props.SetColor("_Color", type == UtilityType.Smoke ? Color.gray : Color.white);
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
                if (towardSite.sqrMagnitude > .1f)
                    RotateTowards(Quaternion.Euler(0f, scan, 0f) * towardSite.normalized, 4f);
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
                _reloadUntil = Time.time + 2.2f; _burstRemaining = 0; _hasCover = false; _nextCoverSearch = 0;
            }
            if (_reloadUntil > Time.time)
            {
                if (!TryMoveToCover()) ApplyGravityAndMove(Vector3.zero);
                return;
            }
            // Tracking between perception ticks uses the last observed point, not a hidden live pose.
            Vector3 toPlayer = _lastKnown - transform.position;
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
                else if (dist > preference * 1.27f && !TeamPlan.HoldPosition && TeamPlan.Role != BotTeamRole.Support)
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
                    Team == BotTeam.CounterTerrorists ? "M4A4" : "AK-47", hs, 0.72f);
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

            // Drop M4A4 for CT bots, AK-47 for T bots
            WeaponId dropId = Team == BotTeam.CounterTerrorists ? WeaponId.M4A4 : WeaponId.AK47;
            _audio?.PlaySoundAtPoint(SoundType.WeaponDrop, transform.position, .55f);
            DroppedWeapon.Spawn(dropId, 30, 90, transform.position + Vector3.up * 0.9f,
                new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), 2.2f, UnityEngine.Random.Range(-1.5f, 1.5f)));
        }
    }
}
