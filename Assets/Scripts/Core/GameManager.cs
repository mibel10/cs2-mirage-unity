using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using CS2Prototype.AI;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;

namespace CS2Prototype.Core
{
    public partial class GameManager : MonoBehaviour
    {
        [Header("Maps & Atmosphere")]
        public MapDefinition[] maps;
        public Light directionalSun;
        public int ActiveMapIndex { get; private set; }
        public MapDefinition ActiveMap => (maps != null && ActiveMapIndex >= 0 && ActiveMapIndex < maps.Length) ? maps[ActiveMapIndex] : null;

        [Header("Prefabs & Spawn Points")]
        public GameObject botPrefab;
        public Transform playerSpawnPoint;
        public Transform tSpawnPoint;
        public Transform[] botSpawnPoints;
        public Transform[] ctBotSpawnPoints;
        public Transform[] waypoints;

        [Header("Defuse Gamemode Sites")]
        public Transform bombSiteA;
        public Transform bombSiteB;

        [Header("Match Settings")]
        public int startingMoney = 800;
        public int maxMoney = 16000;
        public int killReward = 300;
        public int roundWinReward = 3250;
        public int roundLossReward = 1400;
        public float roundDuration = 115f;
        public int botsPerRound = 5;
        public bool startInMainMenu = true;
        public bool useUgsNetworking;

        #region UGS Integration / Fallback Selection
        [Header("UGS Fallback")]
        [SerializeField] private bool useLegacyNetworkingFallback = true;

        private INetworkGameService _ugsNetworkService;

        /// <summary>Optional UGS network backend. When set and enabled, it is preferred over legacy.</summary>
        public INetworkGameService UgsNetworkService
        {
            get => _ugsNetworkService;
            set => _ugsNetworkService = value;
        }

        public bool ShouldUseUgsNetworking => MirageMatchPoolSelection.Current == MirageMatchPool.Open && useUgsNetworking && _ugsNetworkService != null;

        public INetworkGameService GetActiveNetworkService()
        {
            if (ShouldUseUgsNetworking)
                return _ugsNetworkService;

            if (MirageMatchPoolSelection.Current == MirageMatchPool.Open && useUgsNetworking && !useLegacyNetworkingFallback)
                return _ugsNetworkService; // may be null; caller must handle unavailable UGS with no fallback

            return OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
        }

        public bool TryGetActiveNetworkService(out INetworkGameService service)
        {
            service = GetActiveNetworkService();
            if (service != null)
                return true;

            if (useUgsNetworking && !useLegacyNetworkingFallback)
                Debug.LogWarning("[GameManager] UGS networking selected but no UGS service is available and legacy fallback is disabled.");
            return false;
        }

        private void ResolveUgsNetworkServiceIfNeeded()
        {
            if (!useUgsNetworking || _ugsNetworkService != null) return;

            MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] is INetworkGameService svc && !(behaviours[i] is OnlineMultiplayerManager))
                {
                    _ugsNetworkService = svc;
                    break;
                }
            }

            OnlineMultiplayerManager legacy = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (legacy != null)
            {
                legacy.PreferUgsBackend = useUgsNetworking && _ugsNetworkService != null;
                legacy.UgsFallbackToLegacy = useLegacyNetworkingFallback;
                if (_ugsNetworkService != null)
                    legacy.UgsService = _ugsNetworkService;
            }
        }
        #endregion

        private float _botInaccuracyDeg = 3.5f;
        private float _botFireInterval = 0.52f;

        public int PlayerMoney { get; private set; }
        public bool HasDefuseKit { get; private set; }
        public ArmorSystem PlayerArmor => _playerHealth?.EquippedArmor;
        private bool _resolvingBombBlast;
        private bool _localDefuseHeld;
        private bool _lastDefuseByLocalPlayer;
        private string _lastDefuseByName;
        public PlantedBomb ActiveBomb => _plantedBomb;
        public bool IsBombPlanted => _plantedBomb != null && !_plantedBomb.IsFinished;
        private MainMenuController _menuInput;
        private BuyMenuController _buyInput;
        public int RoundNumber { get; private set; }
        public int CtScore { get; private set; }
        public int TScore { get; private set; }
        public bool IsOnlineMatch { get; private set; }
        public bool IsTrainingMode { get; private set; }
        public readonly CompetitiveMatchRules MatchRules = new CompetitiveMatchRules();
        private readonly LossBonusTracker _lossBonus = new LossBonusTracker();
        public GameMode CurrentGameMode = GameMode.Competitive;
        public GameModeRules ActiveModeRules = GameModeRules.ForMode(GameMode.Competitive);
        private string _currentMatchId = "";
        private int _playerDefusesThisMatch;
        private float _scoreboardRefreshTimer;
        private readonly StringBuilder _sbCt = new StringBuilder(512);
        private readonly StringBuilder _sbT = new StringBuilder(512);
        private SpectatorController _spectator;
        private TrainingArenaController _trainingArena;
        private string _onlineTeam = "CT";
        private string _playerTeam = "CT";
        public string LocalPlayerTeam => _playerTeam;
        private float _playerPlantProgress;
        private bool _onlineIsWarmup;
        private bool _onlineIsFreeze;
        private bool _onlineRoundEnded;
        private int _lastOnlineRewardedRound;
        private bool _allTsEliminatedToasted;
        private int _onlineBombCarrierPeerId = -1;
        private bool _wasDeadAtRoundEnd;

        private int _playerKills;
        private int _playerDeaths;
        private int _playerHeadshots;
        private readonly Dictionary<string, int> _botKills = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _botDeaths = new Dictionary<string, int>();

        private float _roundTimer;
        private bool _roundActive;
        private bool _matchSessionRunning;
        private readonly List<GameObject> _activeBots = new List<GameObject>();
        private int _aliveBots;
        private int _botRoundEpoch;
        private readonly Collider[] _respawnObstacles = new Collider[24];
        private int _killsThisRound;
        private float _lastPlayerHealth = 100f;
        private PlantedBomb _plantedBomb;

        private PlayerMovement _playerMovement;
        private HealthSystem _playerHealth;
        private WeaponController _weaponController;
        private HUDController _hud;
        private ProceduralAudio _audio;
        private MapSoundscape _mapAmbience;
        private bool _mapAmbienceInMatch;

        private void SyncMapSoundscape()
        {
            if (_mapAmbience != null)
                _mapAmbience.Select(_mapAmbienceInMatch && ActiveMap != null ? ActiveMap.mapId : null);
        }

        private void Start()
        {
            _playerMovement = FindFirstObjectByType<PlayerMovement>();
            _weaponController = FindFirstObjectByType<WeaponController>();
            _hud = FindFirstObjectByType<HUDController>();
            _hud?.BindRadar(this);
            _audio = FindFirstObjectByType<ProceduralAudio>();
            if (_audio != null)
            {
                _mapAmbience = gameObject.AddComponent<MapSoundscape>();
                _mapAmbience.SetMixer(_audio.EffectsMixer);
                _audio.MapAmbience = _mapAmbience;
            }
            _spectator = FindFirstObjectByType<SpectatorController>();
            _trainingArena = FindFirstObjectByType<TrainingArenaController>();

            if (_playerMovement != null)
            {
                _playerHealth = _playerMovement.GetComponent<HealthSystem>();
                if (_playerHealth != null)
                {
                    _playerHealth.OnHealthChanged += HandlePlayerHealthChanged;
                    _playerHealth.OnDied += HandlePlayerDied;
                }

                if (_playerMovement.GetComponent<PingController>() == null)
                    _playerMovement.gameObject.AddComponent<PingController>();
                var throwCtrl = _playerMovement.GetComponent<CS2Prototype.Combat.GrenadeThrowController>();
                if (throwCtrl == null) throwCtrl = _playerMovement.gameObject.AddComponent<CS2Prototype.Combat.GrenadeThrowController>();
                if (throwCtrl.inventory == null) throwCtrl.inventory = new UtilityInventory();
            }

            _menuInput = FindFirstObjectByType<MainMenuController>();
            _buyInput = FindFirstObjectByType<BuyMenuController>();

            PlayerMoney = startingMoney;
            _hud?.UpdateMoney(PlayerMoney);

            if (maps != null && maps.Length > 0)
            {
                maps = MirageReactorMap.Append(MirageArenaCatalog.Extend(maps, maps[0] != null ? maps[0].transform.parent : null));
                SelectMap(0);
            }

            BindOnlineManager(OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>());

            if (useUgsNetworking)
            {
                TryInitializeUgsRuntime();
                ResolveUgsNetworkServiceIfNeeded();
            }

            InstallPracticeTraining();

            if (!startInMainMenu)
            {
                StartMatch(botsPerRound, _botInaccuracyDeg, _botFireInterval);
            }
        }

        private static void TryInitializeUgsRuntime()
        {
            try
            {
                System.Type installerType = System.Type.GetType("CS2Prototype.Network.UGS.Core.UgsRuntimeInstaller");
                if (installerType == null)
                {
                    foreach (System.Reflection.Assembly assembly in System.AppDomain.CurrentDomain.GetAssemblies())
                    {
                        installerType = assembly.GetType("CS2Prototype.Network.UGS.Core.UgsRuntimeInstaller");
                        if (installerType != null) break;
                    }
                }

                if (installerType == null)
                    return;

                System.Reflection.MethodInfo method = installerType.GetMethod(
                    "TryInitializeIfEnabled",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (method == null)
                {
                    method = installerType.GetMethod(
                        "TryBootstrap",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                }

                method?.Invoke(null, null);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[GameManager] UGS runtime initialization skipped: {ex.Message}");
            }
        }

        public void SelectMapById(string mapId)
        {
            if (maps == null || maps.Length == 0 || string.IsNullOrWhiteSpace(mapId)) return;
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i] != null && string.Equals(maps[i].mapId, mapId.Trim(), System.StringComparison.OrdinalIgnoreCase))
                {
                    SelectMap(i);
                    return;
                }
            }
            SelectMap(0);
        }

        public void SetGameMode(GameMode mode)
        {
            CurrentGameMode = mode;
            ActiveModeRules = GameModeRules.ForMode(mode);
            if (mode == GameMode.Wingman) botsPerRound = 1;
            else if (mode == GameMode.Deathmatch) botsPerRound = 5;
        }

        public void SelectMap(int index)
        {
            if (maps == null || maps.Length == 0) return;
            MapDefinition previous = ActiveMap;
            ActiveMapIndex = Mathf.Clamp(index, 0, maps.Length - 1);
            MirageArenaCatalog.EnsureBuilt(ActiveMap);
            if (ActiveMap != null) MirageArenaCatalog.TrimInactive(maps, ActiveMap, previous);
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i] != null) maps[i].gameObject.SetActive(i == ActiveMapIndex);
            }

            SyncMapSoundscape();
            MapDefinition active = ActiveMap;
            if (active == null) return;

            playerSpawnPoint = active.ctSpawnPoint;
            tSpawnPoint = active.tSpawnPoint;
            botSpawnPoints = active.tBotSpawnPoints;
            ctBotSpawnPoints = active.ctBotSpawnPoints;
            waypoints = active.waypoints;
            bombSiteA = active.bombSiteA;
            bombSiteB = active.bombSiteB;

            ApplyMapAtmosphere(active);
        }

        private void ApplyMapAtmosphere(MapDefinition map)
        {
            if (map == null) return;
            if (directionalSun == null)
            {
                foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (l.type == LightType.Directional) { directionalSun = l; break; }
                }
            }
            if (directionalSun != null)
            {
                directionalSun.color = map.sunColor;
                directionalSun.intensity = map.sunIntensity;
                directionalSun.transform.rotation = Quaternion.Euler(map.sunEuler);
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = MapDefinition.AmbientReadability(map.ambientSky, .35f);
            RenderSettings.ambientEquatorColor = MapDefinition.AmbientReadability(map.ambientEquator, .34f);
            RenderSettings.ambientGroundColor = MapDefinition.AmbientReadability(map.ambientGround, .235f);
            RenderSettings.fog = GameSettingsManager.QualityLevel >= 1;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = map.fogColor;
            RenderSettings.fogDensity = map.fogDensity;

            foreach (Camera cam in FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = map.skyColor;
            }

            // Graphics 1/2: apply runtime profile + per-map color grading/post-fx.
            GraphicsPostFxController.ApplyForMap(map);
        }

        public void StartTrainingMode()
        {
            EndPracticeTraining();
            _matchSessionRunning = true;
            StopAllCoroutines();
            IsOnlineMatch = false;
            IsTrainingMode = true;
            _roundActive = false;
            _spectator?.StopSpectating();
            OnlineMultiplayerManager.Instance?.Disconnect();
            ClearRoundEntities();

            _mapAmbienceInMatch = true;
            SelectMapById("training");
            _playerTeam = "CT";
            PlayerMoney = 16000;
            HasDefuseKit = false;
            _hud?.UpdateMoney(PlayerMoney);

            if (_playerMovement != null && playerSpawnPoint != null)
            {
                _playerMovement.TeleportTo(playerSpawnPoint.position, playerSpawnPoint.rotation);
                _playerMovement.SetInputEnabled(true);
                _playerMovement.SetMovementFrozen(false);
            }
            if (_playerHealth != null) _playerHealth.ResetWithEquippedArmor(false, equipFull: true);
            if (_weaponController != null)
            {
                _weaponController.SetCanShoot(true);
                _weaponController.GiveWeapon(WeaponId.AK47, true);
            }

            if (_trainingArena == null) _trainingArena = FindFirstObjectByType<TrainingArenaController>();
            InstallPracticeTraining();
            _practiceTraining.Enter();
            _trainingArena?.BeginTraining(TrainingChallengeType.Reflex30s, 1);
        }

        public void StartMatch(int botCount, float botInaccuracyDeg, float botFireInterval, string playerTeam = "CT")
        {
            EndPracticeTraining();
            _matchSessionRunning = true;
            _mapAmbienceInMatch = true;
            SyncMapSoundscape();
            StopAllCoroutines();
            IsOnlineMatch = false;
            IsTrainingMode = false;
            _trainingArena?.StopTraining();
            _spectator?.StopSpectating();
            _playerTeam = playerTeam == "T" ? "T" : "CT";
            _currentMatchId = System.Guid.NewGuid().ToString("N");
            _playerDefusesThisMatch = 0;
            HasDefuseKit = false;
            ActiveModeRules = GameModeRules.ForMode(CurrentGameMode);
            int halfRounds = CurrentGameMode == GameMode.Wingman ? 8 : 12;
            localSpent = 0; localPause = 0;
            MatchRules.ResetMatch(halfRounds, CurrentGameMode != GameMode.Deathmatch);
            _lossBonus.Reset();
            OnlineMultiplayerManager.Instance?.Disconnect();
            botsPerRound = botCount;
            if (CurrentGameMode == GameMode.Wingman) botsPerRound = Mathf.Min(botCount, 1);
            if (CurrentGameMode == GameMode.Deathmatch) botsPerRound = Mathf.Max(1, botCount);
            _botInaccuracyDeg = botInaccuracyDeg;
            _botFireInterval = botFireInterval;
            roundDuration = ActiveModeRules.roundTimeSeconds > 0 ? ActiveModeRules.roundTimeSeconds : roundDuration;
            RoundNumber = 0;
            CtScore = 0;
            TScore = 0;
            _playerKills = 0;
            _playerDeaths = 0;
            _playerHeadshots = 0;
            _botKills.Clear();
            _botDeaths.Clear();
            PlayerMoney = CurrentGameMode == GameMode.Deathmatch ? 16000 : startingMoney;
            _hud?.UpdateMoney(PlayerMoney);
            if (CurrentGameMode == GameMode.Deathmatch) StartDeathmatch();
            else StartRound(true);
        }

        public void StartOnlineMatch(string team)
        {
            EndPracticeTraining();
            _matchSessionRunning = true;
            _mapAmbienceInMatch = true;
            SyncMapSoundscape();
            StopAllCoroutines();
            IsOnlineMatch = true;
            IsTrainingMode = false;
            _trainingArena?.StopTraining();
            _spectator?.StopSpectating();
            _onlineTeam = team == "T" ? "T" : "CT";
            _playerTeam = _onlineTeam;
            RoundNumber = 0;
            CtScore = 0;
            TScore = 0;
            _playerKills = 0;
            _playerDeaths = 0;
            _playerHeadshots = 0;
            _playerDefusesThisMatch = 0;
            HasDefuseKit = false;
            _lossBonus.Reset();
            _lastOnlineRewardedRound = 0;
            _onlineRoundEnded = false;
            _allTsEliminatedToasted = false;
            _onlineBombCarrierPeerId = -1;
            _c4Revision = 0;
            _c4GroundCacheRound = -1;
            _wasDeadAtRoundEnd = false;
            ClearRoundEntities();

            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net != null && net.IsHost)
            {
                if (HasBothOnlineTeams())
                {
                    StartOnlineDefuseRound(true);
                }
                else
                {
                    StartOnlineWarmup();
                }
            }
            else
            {
                // Client waits for ROUND_SYNC / ROUND_START from host
                _onlineIsWarmup = true;
                _onlineIsFreeze = false;
                _roundTimer = 600f;
                _roundActive = true;
                PlayerMoney = 16000;
                RespawnLocalOnlinePlayer(true, true);
                _hud?.UpdateMoney(PlayerMoney);
                _hud?.ShowRoundBanner("CONECTADO — SINCRONIZANDO ROUND DEFUSE...", new Color(0.35f, 0.85f, 1f));
                StartCoroutine(ClearBannerAfter(2.5f));
            }
        }

        private void StartOnlineWarmup()
        {
            StopAllCoroutines();
            _onlineIsWarmup = true;
            _onlineIsFreeze = false;
            _onlineRoundEnded = false;
            _onlineBombCarrierPeerId = -1;
            RoundNumber = 0;
            _lastOnlineRewardedRound = 0;
            _lossBonus.Reset();
            _roundTimer = 600f;
            _roundActive = true;
            PlayerMoney = 16000;
            ClearRoundEntities();
            RespawnLocalOnlinePlayer(true, true);
            _hud?.UpdateMoney(PlayerMoney);
            _hud?.ShowRoundBanner("AQUECIMENTO — AGUARDANDO TIME ADVERSÁRIO (ESC: COPIAR CÓDIGO)", new Color(0.35f, 0.85f, 1f));
            OnlineMultiplayerManager.Instance?.BroadcastRoundStart(0, CtScore, TScore, 0f, 600f, -1, true);
        }

        private bool HasBothOnlineTeams()
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null) return false;
            bool hasCt = net.LocalTeam == "CT";
            bool hasT = net.LocalTeam == "T";
            foreach (var kv in net.RemotePlayers)
            {
                if (kv.Value == null) continue;
                if (kv.Value.team == "CT") hasCt = true;
                else hasT = true;
            }
            return hasCt && hasT;
        }

        private int PickOnlineBombCarrierPeerId()
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null) return -1;
            List<int> tPeers = new List<int>();
            if (net.LocalTeam == "T") tPeers.Add(net.LocalPeerId);
            foreach (var kv in net.RemotePlayers)
            {
                if (kv.Value != null && kv.Value.team == "T") tPeers.Add(kv.Key);
            }
            if (tPeers.Count == 0) return -1;
            return tPeers[Random.Range(0, tPeers.Count)];
        }

        private void StartOnlineDefuseRound(bool isFirstRound)
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsHost) return;

            int nextRound = isFirstRound ? 1 : RoundNumber + 1;
            int carrierId = PickOnlineBombCarrierPeerId();
            float freezeSecs = ReadBuyTiming().FreezeSeconds;

            net.BroadcastRoundStart(nextRound, CtScore, TScore, freezeSecs, roundDuration, carrierId, false);
            ApplyOnlineRoundStart(nextRound, CtScore, TScore, freezeSecs, roundDuration, carrierId, false);
        }

        private void ApplyOnlineRoundStart(int roundNum, int ctScore, int tScore, float freezeSecs, float roundSecs, int carrierId, bool isWarmup)
        {
            StopLocalObjective();
            _hostObjectiveHolds.Clear(); _hostDefuserPeer = _serverCompletedDefuser = 0;
            _localDefusePrediction = _playerPlantProgress = 0;
            _wasPublishingDefuse = false;
            if (OnlineMultiplayerManager.Instance?.IsHost == true &&
                ActiveMap != null && ActiveMap.TryGetComponent<MirageArenaMechanism>(out var arena))
                arena.Restart();
            StopAllCoroutines();
            RoundNumber = roundNum;
            CtScore = ctScore;
            TScore = tScore;
            _roundTimer = roundSecs;
            _onlineBombCarrierPeerId = carrierId;
            _onlineIsWarmup = isWarmup;
            _onlineIsFreeze = !isWarmup && freezeSecs > 0f;
            _onlineRoundEnded = false;
            _allTsEliminatedToasted = false;
            _roundActive = true;
            ClearRoundEntities();

            if (!isWarmup) OpenBuyWindow(freezeSecs);
            if (isWarmup)
            {
                _lastOnlineRewardedRound = 0;
                _lossBonus.Reset();
                PlayerMoney = 16000;
                RespawnLocalOnlinePlayer(true, true);
                _hud?.UpdateMoney(PlayerMoney);
                _hud?.ShowRoundBanner("AQUECIMENTO — AGUARDANDO TIME ADVERSÁRIO", new Color(0.35f, 0.85f, 1f));
                return;
            }

            bool isFirstRound = roundNum <= 1;
            if (isFirstRound)
            {
                PlayerMoney = startingMoney;
                _wasDeadAtRoundEnd = true;
            }

            RespawnLocalOnlinePlayer(isFirstRound || _wasDeadAtRoundEnd, false);
            _wasDeadAtRoundEnd = false;
            _hud?.UpdateMoney(PlayerMoney);
            RefreshScoreboards(_roundTimer, false);

            if (freezeSecs > 0f)
            {
                StartCoroutine(OnlineFreezeTimeRoutine(freezeSecs));
            }
        }

        private IEnumerator OnlineFreezeTimeRoutine(float freezeSecs)
        {
            _onlineIsFreeze = true;
            _playerMovement?.SetMovementFrozen(true);
            _weaponController?.SetCanShoot(false);

            yield return RunBuyFreezeCountdown(freezeSecs);

            _onlineIsFreeze = false;
            _playerMovement?.SetMovementFrozen(false);
            ResumeWeaponInputAfterFreeze();
            RefreshScoreboards(_roundTimer, false);

            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            bool isCarrier = net != null && net.LocalPeerId == _onlineBombCarrierPeerId;
            string startMsg = _playerTeam == "T"
                ? (isCarrier ? "VOCÊ ESTÁ COM A C4 — PLANTE NO SITE A OU B!" : "ATAQUE OS SITES A E B COM SEU TIME!")
                : "DEFENDA OS BOMBSITES A & B!";
            _hud?.ShowRoundBanner(startMsg, _playerTeam == "T" ? new Color(0.95f, 0.65f, 0.20f) : new Color(0.35f, 0.78f, 1f));

            yield return new WaitForSeconds(2.0f);
            if (_roundActive && _plantedBomb == null) _hud?.ShowRoundBanner("", Color.white);
        }

        private void RespawnLocalOnlinePlayer(bool resetToPistol, bool fullArmor)
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            int slotOffset = net != null ? ((net.LocalPeerId % 5) - 2) : 0;
            string team = string.IsNullOrWhiteSpace(_playerTeam) ? _onlineTeam : _playerTeam;
            Vector3 basePos = team == "T"
                ? (tSpawnPoint != null ? tSpawnPoint.position : new Vector3(16f, 0.15f, 31f))
                : (playerSpawnPoint != null ? playerSpawnPoint.position : new Vector3(16f, 0.15f, -31f));
            Vector3 spawnPos = basePos + new Vector3(slotOffset * 1.5f, 0f, 0f);
            Quaternion spawnRot = team == "T" ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;

            if (_playerMovement != null)
            {
                _spectator?.StopSpectating();
                _playerMovement.TeleportTo(spawnPos, spawnRot);
                _playerMovement.SetInputEnabled(true);
                _playerMovement.SetMovementFrozen(_onlineIsFreeze);
                if (_playerMovement.cameraTransform != null)
                {
                    _playerMovement.cameraTransform.localPosition = new Vector3(0f, _playerMovement.standingCamY, 0f);
                    _playerMovement.cameraTransform.localRotation = Quaternion.identity;
                }
            }

            if (_playerHealth != null)
            {
                bool preserve = !resetToPistol && !_playerHealth.IsDead && !fullArmor;
                _lastPlayerHealth = _playerHealth.maxHealth;
                _playerHealth.ResetWithEquippedArmor(preserve, fullArmor);
            }

            if (_weaponController != null)
            {
                _weaponController.SetCanShoot(!_onlineIsFreeze);
                if (resetToPistol)
                {
                    _weaponController.ResetToPistolOnly();
                }
                else
                {
                    _weaponController.EnsureDefaultLoadout();
                    _weaponController.RefillAllAmmo();
                }
            }
            var throwCtrl = _playerMovement != null ? _playerMovement.GetComponent<CS2Prototype.Combat.GrenadeThrowController>() : null;
            if (throwCtrl != null)
            {
                if (throwCtrl.inventory == null) throwCtrl.inventory = new UtilityInventory();
                throwCtrl.inventory.Clear();
                // Sem granadas grátis no spawn; compre no menu.
            }
        }

        private IEnumerator OnlineRespawnRoutine()
        {
            _hud?.ShowRoundBanner("VOCÊ MORREU - RENASCENDO EM 3s...", new Color(1f, 0.35f, 0.35f));
            yield return new WaitForSeconds(3.0f);
            if (IsOnlineMatch && _roundActive && _onlineIsWarmup)
            {
                RespawnLocalOnlinePlayer(false, true);
                _hud?.ShowRoundBanner("", Color.white);
            }
        }

        private IEnumerator DeathmatchRespawnPlayerRoutine()
        {
            yield return new WaitForSeconds(2.0f);
            if (!_roundActive || CurrentGameMode != GameMode.Deathmatch) yield break;
            RespawnLocalOnlinePlayer(true, true);
            _hud?.ShowRoundBanner("", Color.white);
        }

        private IEnumerator RespawnBotRoutine(GameObject oldBot)
        {
            int epoch = _botRoundEpoch;
            string name = oldBot != null ? oldBot.name : null;
            yield return new WaitForSeconds(2.0f);
            if (!_roundActive || CurrentGameMode != GameMode.Deathmatch || epoch != _botRoundEpoch) yield break;
            _activeBots.Remove(oldBot);
            if (oldBot != null) Destroy(oldBot);
            for (int attempt = 0; attempt < 8 && _roundActive && epoch == _botRoundEpoch; attempt++)
            {
                if (SpawnBots(1, name)) yield break;
                yield return new WaitForSeconds(.25f);
            }
        }

        private void HandleOnlinePeerJoined(int peerId, string playerName, string team)
        {
            if (!IsOnlineMatch) return;
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsHost) return;

            if (_onlineIsWarmup && HasBothOnlineTeams())
            {
                _hud?.ShowWarningToast("AMBOS OS TIMES PRONTOS — INICIANDO MODO DEFUSE!", new Color(0.35f, 0.95f, 0.55f), 3f);
                StartOnlineDefuseRound(true);
                return;
            }

            bool bombPlanted = _plantedBomb != null && !_plantedBomb.IsFinished;
            Vector3 bPos = bombPlanted ? _plantedBomb.transform.position : Vector3.zero;
            string bSite = bombPlanted ? _plantedBomb.siteName : "A";
            float bTime = bombPlanted ? _plantedBomb.TimeRemaining : 0f;
            // bombTimeRem is unused when !bombPlanted; carry the freeze remaining
            // there during freeze so a late joiner waits only the host's remainder.
            float syncBombTime = bombPlanted ? bTime : _onlineIsFreeze ? _freezeRemaining : 0f;
            net.SendRoundSyncToPeer(peerId, RoundNumber, CtScore, TScore, _roundTimer, _onlineIsFreeze, _onlineIsWarmup, _onlineBombCarrierPeerId, bombPlanted, bPos, bSite, syncBombTime);
            if (!bombPlanted && !_onlineIsWarmup && !_onlineRoundEnded) PublishOnlineC4(net, peerId);
        }

        private void HandleOnlinePeerLeft(int peerId)
        {
            if (!IsOnlineMatch) return;
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsHost) return;

            if (peerId == _onlineBombCarrierPeerId) TickHostOnlineC4(net, peerId);
            if (!_onlineIsWarmup && !HasBothOnlineTeams())
            {
                _hud?.ShowWarningToast("TIME ADVERSÁRIO VAZIO — VOLTANDO AO AQUECIMENTO", new Color(1f, 0.72f, 0.25f), 3.5f);
                StartOnlineWarmup();
            }
        }

        private void HandleOnlineRoundStartReceived(int roundNum, int ctScore, int tScore, float freezeSecs, float roundSecs, int carrierId, bool isWarmup)
        {
            if (!IsOnlineMatch) return;
            ApplyOnlineRoundStart(roundNum, ctScore, tScore, freezeSecs, roundSecs, carrierId, isWarmup);
        }

        private void HandleOnlineRoundSyncReceived(int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int carrierId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem)
        {
            if (!IsOnlineMatch) return;
            var net = OnlineMultiplayerManager.Instance;
            // This flag is only set after the reserved EAC identity or the
            // previous open-room peer's one-use DTLS credential was verified.
            // Reuse the original local scene state instead of granting a refill,
            // reading guest-reported money or trusting a display name.
            if (net != null && (net.HasRevalidatedRoundReservation || net.HasVerifiedOpenRoundReservation) &&
                roundNum == RoundNumber && ctScore == CtScore && tScore == TScore &&
                isFreeze == _onlineIsFreeze && isWarmup == _onlineIsWarmup && _roundActive && !_onlineRoundEnded)
            {
                _roundTimer = Mathf.Max(0f, timeRem);
                _onlineBombCarrierPeerId = carrierId;
                bool localBomb = _plantedBomb != null && !_plantedBomb.IsFinished;
                if (bombPlanted && (!localBomb || Mathf.Abs(_plantedBomb.TimeRemaining - bombTimeRem) > .15f))
                {
                    if (_plantedBomb != null) Destroy(_plantedBomb.gameObject);
                    _plantedBomb = null;
                    SpawnOnlinePlantedBomb(bombPos, bombSite, bombTimeRem);
                }
                else if (!bombPlanted && _plantedBomb != null)
                {
                    Destroy(_plantedBomb.gameObject);
                    _plantedBomb = null;
                }
                _hud?.UpdateMoney(PlayerMoney);
                RefreshScoreboards(isFreeze ? Mathf.CeilToInt(_freezeRemaining) : bombPlanted ? bombTimeRem : _roundTimer, bombPlanted);
                return;
            }
            StopAllCoroutines();
            RoundNumber = roundNum;
            CtScore = ctScore;
            TScore = tScore;
            _roundTimer = timeRem;
            _onlineIsFreeze = isFreeze;
            _onlineIsWarmup = isWarmup;
            _onlineBombCarrierPeerId = carrierId;
            _onlineRoundEnded = false;
            _roundActive = true;
            ClearRoundEntities();

            if (isWarmup || isFreeze)
            {
                PlayerMoney = isWarmup ? 16000 : startingMoney;
                RespawnLocalOnlinePlayer(true, isWarmup);
                _hud?.UpdateMoney(PlayerMoney);
                if (isWarmup) _hud?.ShowRoundBanner("AQUECIMENTO — AGUARDANDO TIME ADVERSÁRIO", new Color(0.35f, 0.85f, 1f));
                else
                {
                    float briefFreeze = !bombPlanted && bombTimeRem > 0f
                        ? Mathf.Clamp(bombTimeRem, 0f, ReadBuyTiming().FreezeSeconds)
                        : Mathf.Clamp(timeRem, 0f, ReadBuyTiming().FreezeSeconds);
                    OpenBuyWindow(briefFreeze);
                    StartCoroutine(OnlineFreezeTimeRoutine(briefFreeze));
                }
            }
            else
            {
                // Joined mid-round: stay dead until next round starts
                PlayerMoney = startingMoney;
                _hud?.UpdateMoney(PlayerMoney);
                if (_playerHealth != null && !_playerHealth.IsDead)
                {
                    _playerHealth.TakeDamage(9999f, "Match", "Late Join", false);
                }
                _hud?.ShowRoundBanner("ROUND EM ANDAMENTO — AGUARDANDO PRÓXIMO ROUND...", new Color(0.95f, 0.72f, 0.22f));
            }

            if (bombPlanted)
            {
                SpawnOnlinePlantedBomb(bombPos, bombSite, bombTimeRem);
            }
        }

        private void HandleOnlineRoundEndReceived(bool ctWon, int ctScore, int tScore, string bannerMsg)
        {
            if (!IsOnlineMatch) return;
            ApplyOnlineRoundEnd(ctWon, ctScore, tScore, bannerMsg);
        }

        private void HandleOnlineBombPlantedReceived(Vector3 pos, string siteName, int planterPeerId)
        {
            if (!IsOnlineMatch || !_roundActive || _plantedBomb != null) return;
            SpawnOnlinePlantedBomb(pos, siteName, -1f);
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net != null && planterPeerId == net.LocalPeerId)
            {
                AddMoney(300);
            }
        }

        private void HandleOnlineBombDefuseRequested(int defuserPeerId, string defuserName)
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (!IsOnlineMatch || net == null || !net.IsHost || _onlineRoundEnded || _plantedBomb == null ||
                !_plantedBomb.IsFinished || defuserPeerId != _serverCompletedDefuser || defuserPeerId <= 0) return;
            // The $300 bonus is credited in ApplyOnlineRoundEnd from this marker,
            // so the remote defuser (not only this host) is paid exactly once.
            HostEndOnlineRound(true, $"BOMBA DESARMADA POR {defuserName.ToUpper()} — CTs VENCEM! [DEFUSE:{defuserPeerId}]");
        }

        private void HandleOnlineBombExplodedReceived(Vector3 blastPos)
        {
            if (!IsOnlineMatch) return;
            _audio?.PlaySound(SoundType.BombExplode, 1.0f);
            ApplyLocalBombBlastDamage(blastPos);
        }

        private static int ParseDefuseBonusPeer(string bannerMsg, out string cleanBanner)
        {
            cleanBanner = bannerMsg;
            if (string.IsNullOrEmpty(bannerMsg)) return 0;
            const string marker = "[DEFUSE:";
            int start = bannerMsg.LastIndexOf(marker, System.StringComparison.Ordinal);
            if (start < 0) return 0;
            int end = bannerMsg.IndexOf(']', start + marker.Length);
            if (end < 0 || !int.TryParse(bannerMsg.Substring(start + marker.Length, end - start - marker.Length), out int peer) || peer <= 0) return 0;
            cleanBanner = bannerMsg.Substring(0, start).TrimEnd();
            return peer;
        }

        private void SpawnOnlinePlantedBomb(Vector3 plantPos, string siteName, float remainingTime)
        {
            _serverCompletedDefuser = _hostDefuserPeer = 0;
            _localDefuseOwnsBomb = false;
            _localDefusePrediction = 0;
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            bool isHost = net != null && net.IsHost;
            ClearLooseRadarC4();
            _onlineBombCarrierPeerId = -1;
            _plantedBomb = PlantedBomb.Spawn(plantPos, siteName, remainingTime, isHost);
            _plantedBomb.OnExploded += HandleBombExploded;
            _plantedBomb.OnDefused += HandleBombDefused;

            _hud?.ShowRoundBanner($"A BOMBA FOI PLANTADA NO SITE {siteName}!", new Color(1f, 0.25f, 0.20f));
            _hud?.ShowWarningToast($"C4 PLANTADA NO SITE {siteName} — SEGURE [E] PARA DESARMAR!", new Color(1f, 0.35f, 0.25f), 4.5f);
            StartCoroutine(ClearBannerAfter(2.8f));
        }

        private void HostEndOnlineRound(bool ctWon, string bannerMsg)
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsHost || _onlineRoundEnded) return;
            _onlineRoundEnded = true;
            if (ctWon) CtScore++;
            else TScore++;

            net.BroadcastRoundEnd(ctWon, CtScore, TScore, bannerMsg);
            ApplyOnlineRoundEnd(ctWon, CtScore, TScore, bannerMsg);
            StartCoroutine(HostNextOnlineRoundRoutine());
        }

        private void ApplyOnlineRoundEnd(bool ctWon, int ctScore, int tScore, string bannerMsg)
        {
            if (RoundNumber <= 0 || RoundNumber == _lastOnlineRewardedRound) return;
            _lastOnlineRewardedRound = RoundNumber;
            int defuseBonusPeer = ParseDefuseBonusPeer(bannerMsg, out string cleanBanner);
            bannerMsg = cleanBanner;
            ClearLooseRadarC4();
            _onlineBombCarrierPeerId = -1;
            _weaponController?.SetCanShoot(false);
            ResetBuyWindow();
            _onlineRoundEnded = true;
            _roundActive = false;
            CtScore = ctScore;
            TScore = tScore;
            _wasDeadAtRoundEnd = _playerHealth != null && _playerHealth.IsDead;

            _hud?.SetDefuseProgress(false, 0f);
            _hud?.SetInteractionPrompt("");

            bool playerTeamWon = (ctWon && _playerTeam == "CT") || (!ctWon && _playerTeam == "T");
            if (playerTeamWon) _lossBonus.RecordWin(); else _lossBonus.RecordLoss();
            int lossBonus = _lossBonus.GetBonus();
            var bonusNet = OnlineMultiplayerManager.Instance;
            if (defuseBonusPeer > 0 && bonusNet != null && defuseBonusPeer == bonusNet.LocalPeerId) AddMoney(300);

            if (playerTeamWon)
            {
                AddMoney(roundWinReward);
                _hud?.ShowRoundBanner(bannerMsg, ctWon ? new Color(0.35f, 0.78f, 1f) : new Color(0.95f, 0.68f, 0.22f));
                _hud?.ShowWarningToast($"SEU TIME VENCEU O ROUND! (+${roundWinReward})", new Color(0.35f, 0.90f, 0.55f), 3.2f);
            }
            else
            {
                AddMoney(lossBonus);
                _hud?.ShowRoundBanner(bannerMsg, new Color(1f, 0.35f, 0.35f));
                _hud?.ShowWarningToast($"ROUND PERDIDO (+${lossBonus})", new Color(1f, 0.45f, 0.35f), 3.2f);
            }

            RefreshScoreboards(_roundTimer, _plantedBomb != null);
        }

        private IEnumerator HostNextOnlineRoundRoutine()
        {
            float remaining = 3.5f;
            while (remaining > 0f)
            {
                yield return null;
                if (!HoldForProtectedReconnect) remaining -= Time.deltaTime;
            }
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (!IsOnlineMatch || net == null || !net.IsHost) yield break;

            if (HasBothOnlineTeams())
            {
                StartOnlineDefuseRound(false);
            }
            else
            {
                StartOnlineWarmup();
            }
        }

        private bool CanLocalOnlineTerroristPlant()
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || _onlineIsWarmup || _onlineIsFreeze) return false;
            return net.LocalPeerId == _onlineBombCarrierPeerId;
        }

        private void CheckOnlineRoundWinConditions(bool bombPlanted)
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsHost || _onlineIsWarmup || _onlineIsFreeze || _onlineRoundEnded) return;

            int totalCt = 0, aliveCt = 0;
            int totalT = 0, aliveT = 0;

            bool localAlive = _playerHealth == null || !_playerHealth.IsDead;
            if (net.LocalTeam == "CT") { totalCt++; if (localAlive) aliveCt++; }
            else { totalT++; if (localAlive) aliveT++; }

            foreach (var kv in net.RemotePlayers)
            {
                RemotePlayerAvatar av = kv.Value;
                if (av == null) continue;
                if (av.team == "CT") { totalCt++; if (av.isAlive) aliveCt++; }
                else { totalT++; if (av.isAlive) aliveT++; }
            }

            if (totalCt > 0 && aliveCt == 0)
            {
                HostEndOnlineRound(false, "TODOS OS CTs ELIMINADOS — TERRORISTAS VENCEM!");
            }
            else if (totalT > 0 && aliveT == 0)
            {
                if (bombPlanted)
                {
                    if (!_allTsEliminatedToasted)
                    {
                        _allTsEliminatedToasted = true;
                        _hud?.ShowWarningToast("TODOS OS TERRORISTAS ELIMINADOS — DESARME A BOMBA!", new Color(1f, 0.75f, 0.22f), 4f);
                    }
                }
                else
                {
                    HostEndOnlineRound(true, "TODOS OS TERRORISTAS ELIMINADOS — CTs VENCEM!");
                }
            }
        }

        public void ReturnToMainMenu()
        {
            EndPracticeTraining();
            _matchSessionRunning = false;
            _mapAmbienceInMatch = false;
            SyncMapSoundscape();
            StopAllCoroutines();
            _roundActive = false;
            IsOnlineMatch = false;
            IsTrainingMode = false;
            _trainingArena?.StopTraining();
            _spectator?.StopSpectating();
            OnlineMultiplayerManager.Instance?.Disconnect();
            _playerMovement?.SetMovementFrozen(false);
            ClearRoundEntities();
        }

        private void ClearRoundEntities()
        {
            ClearLooseRadarC4();
            CancelLocalDefuse();
            _playerPlantProgress = 0f;
            ResetBuyWindow();
            FireArea.ClearRound();
            GrenadeBehavior.ClearRound();
            GrenadeSmoke.ClearRound();
            _botRoundEpoch++;
            foreach (GameObject bot in _activeBots)
            {
                if (bot == null) continue;
                // A practice retry checks the same spawn volumes before deferred destruction.
                if (IsOfflinePractice) bot.SetActive(false);
                Destroy(bot);
            }
            _activeBots.Clear();
            _aliveBots = 0;

            if (_plantedBomb != null)
            {
                Destroy(_plantedBomb.gameObject);
                _plantedBomb = null;
            }

            foreach (DroppedWeapon dw in FindObjectsByType<DroppedWeapon>(FindObjectsSortMode.None))
            {
                if (dw != null) Destroy(dw.gameObject);
            }

            _hud?.SetDefuseProgress(false, 0f);
            _hud?.SetInteractionPrompt("");
        }

        private void OnDestroy()
        {
            EndPracticeTraining();
            if (_playerHealth != null)
            {
                _playerHealth.OnHealthChanged -= HandlePlayerHealthChanged;
                _playerHealth.OnDied -= HandlePlayerDied;
            }
            UnbindOnlineManager();
        }

        private void BindOnlineManager(OnlineMultiplayerManager net)
        {
            if (net == null || ReferenceEquals(_boundOnlineManager, net)) return;
            UnbindOnlineManager();
            _boundOnlineManager = net;
            _boundOnlineManager.OnPeerJoined += HandleOnlinePeerJoined;
            _boundOnlineManager.OnPeerLeft += HandleOnlinePeerLeft;
            _boundOnlineManager.OnRoundStartReceived += HandleOnlineRoundStartReceived;
            _boundOnlineManager.OnRoundSyncReceived += HandleOnlineRoundSyncReceived;
            _boundOnlineManager.OnRoundEndReceived += HandleOnlineRoundEndReceived;
            _boundOnlineManager.OnBombPlantedReceived += HandleOnlineBombPlantedReceived;
            _boundOnlineManager.OnBombDefuseRequested += HandleOnlineBombDefuseRequested;
            _boundOnlineManager.OnBombExplodedReceived += HandleOnlineBombExplodedReceived;
        }

        private void UnbindOnlineManager()
        {
            if (_boundOnlineManager == null) return;
            _boundOnlineManager.OnPeerJoined -= HandleOnlinePeerJoined;
            _boundOnlineManager.OnPeerLeft -= HandleOnlinePeerLeft;
            _boundOnlineManager.OnRoundStartReceived -= HandleOnlineRoundStartReceived;
            _boundOnlineManager.OnRoundSyncReceived -= HandleOnlineRoundSyncReceived;
            _boundOnlineManager.OnRoundEndReceived -= HandleOnlineRoundEndReceived;
            _boundOnlineManager.OnBombPlantedReceived -= HandleOnlineBombPlantedReceived;
            _boundOnlineManager.OnBombDefuseRequested -= HandleOnlineBombDefuseRequested;
            _boundOnlineManager.OnBombExplodedReceived -= HandleOnlineBombExplodedReceived;
            _boundOnlineManager = null;
        }

        private OnlineMultiplayerManager _boundOnlineManager;
        private bool _protectedReconnectHold;
        private bool HoldForProtectedReconnect
        {
            get
            {
                if (!IsOnlineMatch) return false;
                var net = OnlineMultiplayerManager.Instance;
                return net != null && (net.IsProtectedReconnectGrace || net.IsProtectedReconnectInProgress || net.HoldsOpenClientForReconnect);
            }
        }

        private bool UpdateProtectedReconnectHold()
        {
            bool waiting = HoldForProtectedReconnect;
            if (_plantedBomb != null) _plantedBomb.IsPausedForReconnect = waiting;
            if (waiting)
            {
                // Preserve the existing buy budget, not just the displayed round clock.
                if (!float.IsNegativeInfinity(_buyEndsAt)) _buyEndsAt += Time.deltaTime;
                if (!_protectedReconnectHold)
                {
                    _protectedReconnectHold = true;
                    _playerMovement?.SetMovementFrozen(true);
                    _weaponController?.SetCanShoot(false);
                    _hud?.SetInteractionPrompt("");
                    _hud?.SetDefuseProgress(false, 0f);
                    _hud?.ShowWarningToast("Aguardando reconexão à rodada.", new Color(.95f, .72f, .22f), 4f);
                }
                return true;
            }

            if (_protectedReconnectHold)
            {
                _protectedReconnectHold = false;
                _playerMovement?.SetMovementFrozen(_onlineIsFreeze || (_playerHealth != null && _playerHealth.IsDead));
                var menu = FindFirstObjectByType<MainMenuController>();
                if (menu == null || !menu.IsInMenuOrPaused) ResumeWeaponInputAfterFreeze();
            }
            return false;
        }

        private void Update()
        {
            if (UpdateProtectedReconnectHold() || !_roundActive) { StopLocalObjective(); return; }

            if (!IsOnlineMatch && CurrentGameMode == GameMode.Deathmatch)
            {
                _roundTimer -= Time.deltaTime;
                _scoreboardRefreshTimer -= Time.deltaTime;
                if (_scoreboardRefreshTimer <= 0f || _roundTimer <= 0f)
                {
                    _scoreboardRefreshTimer = .1f;
                    RefreshScoreboards(Mathf.Max(0f, _roundTimer), false);
                }
                if (_roundTimer <= 0f)
                {
                    _roundActive = false;
                    ResetBuyWindow();
                    _weaponController?.SetCanShoot(false);
                    _playerMovement?.SetInputEnabled(false);
                    _playerMovement?.SetMovementFrozen(true);
                    foreach (GameObject bot in _activeBots)
                        if (bot != null && bot.TryGetComponent<BotAI>(out var ai)) ai.enabled = false;
                    GrenadeBehavior.ClearRound();
                    GrenadeSmoke.ClearRound();
                    FireArea.ClearRound();
                    _hud?.SetInteractionPrompt("");
                    _hud?.SetDefuseProgress(false, 0f);
                    _hud?.ShowRoundBanner($"DEATHMATCH FIM - KILLS: {_playerKills}", new Color(1f,0.8f,0.2f));
                }
                return;
            }

            bool bombPlanted = _plantedBomb != null && !_plantedBomb.IsFinished;

            if (!bombPlanted && !(IsOnlineMatch && _onlineIsFreeze))
            {
                _roundTimer -= Time.deltaTime;
                if (_roundTimer <= 0f)
                {
                    if (IsOnlineMatch)
                    {
                        if (_onlineIsWarmup)
                        {
                            _roundTimer = 600f;
                        }
                        else if (OnlineMultiplayerManager.Instance != null && OnlineMultiplayerManager.Instance.IsHost)
                        {
                            HostEndOnlineRound(true, "TEMPO ESGOTADO - CTs VENCEM!");
                            return;
                        }
                    }
                    else
                    {
                        EndRound(true, "TIME EXPIRED - COUNTER-TERRORISTS WIN!");
                        return;
                    }
                }
            }

            if (IsOnlineMatch)
            {
                CheckOnlineRoundWinConditions(bombPlanted);
            }

            if (!_roundActive || _onlineRoundEnded) return;
            if (IsOnlineMatch) TickHostOnlineC4(OnlineMultiplayerManager.Instance);
            else RecoverLooseRadarC4();
            UpdateInteractionAndDefuse();
            if (IsOnlineMatch) TickHostObjectiveHolds();
            _scoreboardRefreshTimer -= Time.deltaTime;
            if (_scoreboardRefreshTimer <= 0f)
            {
                _scoreboardRefreshTimer = 0.10f; // 10 Hz refresh; hidden detailed rows are not formatted.
                float displayTime = bombPlanted ? _plantedBomb.TimeRemaining :
                    _onlineIsFreeze ? Mathf.CeilToInt(_freezeRemaining) : Mathf.Max(0f, _roundTimer);
                RefreshScoreboards(displayTime, bombPlanted);
            }
        }

        internal bool HasObjectiveInteraction => CanInteractWithBomb();

        private void CancelLocalDefuse()
        {
            if (_localDefuseHeld && _plantedBomb != null && !IsOnlineMatch)
                _plantedBomb.UpdateDefuse(false, 0f);
            _localDefuseHeld = false;
            _localDefuseOwnsBomb = false;
            _localDefusePrediction = 0;
        }

        private bool ObjectiveInputBlocked => !Application.isFocused || HoldForProtectedReconnect ||
            (_menuInput != null && _menuInput.IsInMenuOrPaused) || (_buyInput != null && _buyInput.IsOpen) ||
            (IsOnlineMatch && (_onlineIsWarmup || _onlineIsFreeze || _onlineRoundEnded));

        private void UpdateInteractionAndDefuse() => UpdateBombInteraction();

        private void RefreshScoreboards(float displayTime, bool bombPlanted)
        {
            bool details = _hud != null && _hud.tabScoreboardRoot != null &&
                CrossPlatformInput.GetScoreboardHeld();
            bool narrow = details && (Application.isMobilePlatform || Screen.width < 1050);
            if (IsOnlineMatch && OnlineMultiplayerManager.Instance != null)
            {
                OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
                _sbCt.Clear();
                _sbT.Clear();
                StringBuilder oCt = _sbCt;
                StringBuilder oT = _sbT;
                int oCtAlive = 0, oTAlive = 0;

                bool localAlive = _playerHealth == null || !_playerHealth.IsDead;
                bool localHasC4 = !_onlineIsWarmup && !bombPlanted && net.LocalTeam == "T" && net.LocalPeerId == _onlineBombCarrierPeerId && localAlive;
                if (net.LocalTeam == "CT") { if (localAlive) oCtAlive++; }
                else { if (localAlive) oTAlive++; }
                if (details)
                {
                    var localRows = net.LocalTeam == "CT" ? oCt : oT;
                    localRows.AppendLine(CompetitiveScoreboardPresentation.Row("Você · " + net.LocalPlayerName,
                        net.LocalOnlineKills, net.LocalOnlineDeaths, localAlive, localHasC4, narrow));
                    localRows.AppendLine(LocalScoreboardLoadout(narrow));
                }

                foreach (var kv in net.RemotePlayers)
                {
                    RemotePlayerAvatar av = kv.Value;
                    if (av == null) continue;
                    if (av.isAlive) { if (av.team == "CT") oCtAlive++; else oTAlive++; }
                    if (!details) continue;
                    bool avHasC4 = !_onlineIsWarmup && !bombPlanted && av.team == "T" && av.peerId == _onlineBombCarrierPeerId && av.isAlive;
                    var remoteRows = av.team == "CT" ? oCt : oT;
                    remoteRows.AppendLine(CompetitiveScoreboardPresentation.Row(av.playerName,
                        av.kills, av.deaths, av.isAlive, avHasC4 &&
                        CompetitiveScoreboardPresentation.IsAlly(net.LocalTeam, av.team), narrow));
                }

                string activeMapTitle = ActiveMap != null ? ActiveMap.displayName : "DE_MIRAGE";
                _hud?.UpdateTopScoreboard(RoundNumber, displayTime, CtScore, TScore, oCtAlive, oTAlive, bombPlanted);
                if (details) _hud?.UpdateTabScoreboard(CtScore, TScore, oCt.ToString(), oT.ToString(), activeMapTitle, ScoreboardPhase(bombPlanted));
                return;
            }

            int playerAlive = (_playerHealth != null && !_playerHealth.IsDead) ? 1 : 0;
            bool playerIsCt = _playerTeam == "CT";
            int ctAlive = playerIsCt ? playerAlive : _aliveBots;
            int tAlive = playerIsCt ? _aliveBots : playerAlive;
            _hud?.UpdateTopScoreboard(RoundNumber, displayTime, CtScore, TScore, ctAlive, tAlive, bombPlanted);
            if (!details) return;

            _sbCt.Clear();
            _sbT.Clear();
            StringBuilder ctSb = _sbCt;
            StringBuilder tSb = _sbT;
            var localColumn = playerIsCt ? ctSb : tSb;
            localColumn.AppendLine(CompetitiveScoreboardPresentation.Row("Você", _playerKills, _playerDeaths,
                playerAlive == 1, false, narrow));
            localColumn.AppendLine(LocalScoreboardLoadout(narrow) + $" · HS {_playerHeadshots}");

            for (int i = 0; i < _activeBots.Count; i++)
            {
                GameObject bot = _activeBots[i];
                if (bot == null) continue;
                string bName = bot.name;
                int bk = _botKills.TryGetValue(bName, out int kv) ? kv : 0;
                int bd = _botDeaths.TryGetValue(bName, out int dv) ? dv : 0;
                HealthSystem bh = bot.GetComponent<HealthSystem>();
                BotAI ai = bot.GetComponent<BotAI>();
                bool alive = bh != null && !bh.IsDead;
                bool botIsCt = ai != null && ai.Team != BotTeam.Unknown
                    ? ai.Team == BotTeam.CounterTerrorists : !playerIsCt;
                string bRow = CompetitiveScoreboardPresentation.Row(bName, bk, bd, alive,
                    ai != null && ai.isBombCarrier && botIsCt == playerIsCt, narrow);
                if (botIsCt) ctSb.AppendLine(bRow);
                else tSb.AppendLine(bRow);
            }

            string mapTitle = ActiveMap != null ? ActiveMap.displayName : "DE_MIRAGE";
            _hud?.UpdateTabScoreboard(CtScore, TScore, ctSb.ToString(), tSb.ToString(), mapTitle, ScoreboardPhase(bombPlanted));
        }

        private string ScoreboardPhase(bool bombPlanted)
        {
            if (bombPlanted) return "C4 PLANTADA";
            return CurrentRoundPhase switch
            {
                LocalRoundPhase.Warmup => "AQUECIMENTO",
                LocalRoundPhase.BuyFreeze => "COMPRA",
                LocalRoundPhase.PostRound => "FIM DO ROUND",
                LocalRoundPhase.MatchOver => "FIM DA PARTIDA",
                LocalRoundPhase.ProtectedHold => "PAUSADO",
                _ => ""
            };
        }

        private string LocalScoreboardLoadout(bool narrow)
        {
            var utility = _playerMovement != null ? _playerMovement.GetComponent<GrenadeThrowController>() : null;
            return CompetitiveScoreboardPresentation.Loadout(_weaponController?.ActiveWeaponDisplayName,
                PlayerMoney, utility?.inventory?.Count, narrow);
        }

        public bool SpendMoney(int amount)
        {
            if (amount <= 0 || PlayerMoney < amount) return false;
            PlayerMoney -= amount;
            _lastPurchase = null;
            _hud?.UpdateMoney(PlayerMoney);
            return true;
        }

        public bool BuyBodyArmor() => TryPurchaseArmor(true, false);
        public bool BuyHelmet() => TryPurchaseArmor(false, true);
        public bool BuyFullArmor() => TryPurchaseArmor(true, true);

        public void AddMoney(int amount)
        {
            PlayerMoney = Mathf.Min(maxMoney, PlayerMoney + amount);
            _hud?.UpdateMoney(PlayerMoney);
        }

        private void StartDeathmatch()
        {
            IsTrainingMode = false;
            _trainingArena?.StopTraining();
            ClearRoundEntities();
            _roundTimer = ActiveModeRules.roundTimeSeconds > 0 ? ActiveModeRules.roundTimeSeconds : 600f;
            _roundActive = true;
            RoundNumber = 1;
            _playerKills = 0;
            _playerDeaths = 0;
            _playerHeadshots = 0;
            PlayerMoney = 16000;
            HasDefuseKit = false;
            _hud?.UpdateMoney(PlayerMoney);
            RespawnLocalOnlinePlayer(true, true);
            SpawnBots();
            _hud?.ShowRoundBanner("DEATHMATCH - FFA! MATE O MAIOR NÚMERO POSSÍVEL", new Color(1f, 0.7f, 0.2f));
            StartCoroutine(ClearBannerAfter(2.5f));
        }

        private void StartRound(bool isFirstRound)
        {
            MatchRules.StartNextRound();
            RoundNumber = MatchRules.RoundNumber;
            CtScore = MatchRules.CtScore;
            TScore = MatchRules.TScore;
            _roundTimer = roundDuration;
            _roundActive = false;
            _killsThisRound = 0;
            _hud?.UpdateRoundKills(0);

            if (ActiveMap != null && ActiveMap.TryGetComponent<MirageArenaMechanism>(out var mechanism))
                mechanism.Restart();

            // Reset Player at CT or T Spawn
            Transform activeSpawn = (_playerTeam == "T" && tSpawnPoint != null) ? tSpawnPoint : playerSpawnPoint;
            if (_playerMovement != null && activeSpawn != null)
            {
                _playerMovement.TeleportTo(activeSpawn.position, activeSpawn.rotation);
                _playerMovement.SetInputEnabled(true);
                _playerMovement.SetMovementFrozen(false);
                if (_playerMovement.cameraTransform != null)
                {
                    _playerMovement.cameraTransform.localPosition = new Vector3(0f, _playerMovement.standingCamY, 0f);
                    _playerMovement.cameraTransform.localRotation = Quaternion.identity;
                }
            }

            if (_weaponController != null)
            {
                _weaponController.SetCanShoot(true);
            }

            if (_playerHealth != null)
            {
                bool preserve = !isFirstRound && !_playerHealth.IsDead;
                _lastPlayerHealth = _playerHealth.maxHealth;
                _playerHealth.ResetWithEquippedArmor(preserve);
            }

            if (_weaponController != null)
            {
                if (isFirstRound)
                    _weaponController.ResetToPistolOnly();
                else
                    _weaponController.RefillAllAmmo();
            }

            ClearRoundEntities();
            RefreshScoreboards(_roundTimer, false);
            _hud?.UpdateMoney(PlayerMoney);

            bool preserveUtilities = !isFirstRound && _playerHealth != null && !_playerHealth.IsDead;
            SeedLocalUtilities(!preserveUtilities);
            float freezeSeconds = ReadBuyTiming().FreezeSeconds;
            OpenBuyWindow(freezeSeconds);
            StartCoroutine(FreezeTimeRoutine(freezeSeconds));
        }

        private IEnumerator FreezeTimeRoutine(float freezeSeconds)
        {
            _playerMovement?.SetMovementFrozen(true);
            _weaponController?.SetCanShoot(false);

            yield return RunBuyFreezeCountdown(freezeSeconds);

            string startMsg = _playerTeam == "T"
                ? "PLANT THE C4 AT SITE A OR B!"
                : "DEFEND BOMBSITES A & B!";
            _hud?.ShowRoundBanner(startMsg, _playerTeam == "T" ? new Color(0.95f, 0.65f, 0.20f) : new Color(0.35f, 0.78f, 1f));
            _playerMovement?.SetMovementFrozen(false);
            _roundActive = true;
            MatchRules.SetLive();
            RefreshScoreboards(_roundTimer, false);
            ResumeWeaponInputAfterFreeze();
            SpawnBots();

            yield return new WaitForSeconds(1.5f);
            if (_roundActive && _plantedBomb == null) _hud?.ShowRoundBanner("", Color.white);
        }

        private bool SpawnBots(int countOverride = -1, string respawnName = null)
        {
            Transform[] spawns = (_playerTeam == "T" && ctBotSpawnPoints != null && ctBotSpawnPoints.Length > 0)
                ? ctBotSpawnPoints
                : botSpawnPoints;

            if (botPrefab == null || spawns == null || spawns.Length == 0) return false;

            bool spawnTerroristBots = (_playerTeam == "CT");
            int count = countOverride > 0 ? countOverride : Mathf.Min(botsPerRound, spawns.Length);
            bool freeForAll = CurrentGameMode == GameMode.Deathmatch && !IsOnlineMatch;
            int carrierIdx = spawnTerroristBots && !freeForAll ? Random.Range(0, count) : -1;
            bool targetA = bombSiteB == null || CurrentGameMode == GameMode.Wingman || Random.value > 0.45f;
            Transform chosenSite = targetA ? bombSiteA : bombSiteB;
            string siteName = targetA ? "A" : "B";

            bool spawned = false;
            bool checkOccupancy = CurrentGameMode == GameMode.Deathmatch;
            var usedSpawns = checkOccupancy ? new HashSet<Transform>() : null;
            for (int i = 0; i < count; i++)
            {
                Transform sp = checkOccupancy ? FindFreeBotSpawn(spawns, usedSpawns) : spawns[i % spawns.Length];
                if (sp == null) continue;
                usedSpawns?.Add(sp);
                spawned = true;
                GameObject botObj = Instantiate(botPrefab, sp.position, sp.rotation);
                _activeBots.Add(botObj);
                _aliveBots++;

                string botName = respawnName ?? (spawnTerroristBots ? $"T_Bot_{i + 1}" : $"CT_Bot_{i + 1}");
                botObj.name = botName;
                BotAI ai = botObj.GetComponent<BotAI>();
                if (ai != null)
                {
                    ai.aimInaccuracyDeg = _botInaccuracyDeg;
                    ai.fireInterval = _botFireInterval;
                    ai.Initialize(botName, waypoints, _playerMovement != null ? _playerMovement.transform : null, freeForAll);

                    if (!freeForAll && i != carrierIdx)
                    {
                        Transform plan = spawnTerroristBots ? chosenSite :
                            (i % 2 == 0 || bombSiteB == null || CurrentGameMode == GameMode.Wingman ? bombSiteA : bombSiteB);
                        ai.SetDefusePlan(plan, spawnTerroristBots);
                    }

                    if (spawnTerroristBots && i == carrierIdx && chosenSite != null)
                    {
                        ai.isBombCarrier = true;
                        ai.targetBombsite = chosenSite;
                        ai.targetSiteName = siteName;
                        ai.OnBombPlantedByBot = HandleBombPlanted;
                    }
                }

                HealthSystem botHealth = botObj.GetComponent<HealthSystem>();
                if (botHealth != null)
                {
                    botHealth.ResetHealth(0f);
                    botHealth.OnDied += HandleBotDied;
                }
            }
            return spawned;
        }

        private Transform FindFreeBotSpawn(Transform[] spawns, HashSet<Transform> used)
        {
            int first = Random.Range(0, spawns.Length);
            for (int i = 0; i < spawns.Length; i++)
            {
                Transform point = spawns[(first + i) % spawns.Length];
                if (point == null || used.Contains(point)) continue;
                Vector3 feet = point.position;
                int hits = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * .48f,
                    feet + Vector3.up * 1.32f, .31f, _respawnObstacles,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (hits == 0) return point;
            }
            return null;
        }

        private void HandleBombPlanted(Vector3 plantPos, string siteName) => HandleBombPlanted(plantPos, siteName, false);

        private void HandleBombPlanted(Vector3 plantPos, string siteName, bool byLocalPlayer)
        {
            if (!_roundActive || _plantedBomb != null) return;

            ClearLooseRadarC4();
            _localDefuseOwnsBomb = false;
            GetComponent<MatchReviewCollector>()?.Objective(true, siteName);
            MatchRules.SetBombPlanted(byLocalPlayer ? "Você" : "Bot");
            _plantedBomb = PlantedBomb.Spawn(plantPos, siteName);
            _plantedBomb.OnExploded += HandleBombExploded;
            _plantedBomb.OnDefused += HandleBombDefused;
            if (byLocalPlayer) AddMoney(300);

            _hud?.ShowRoundBanner($"THE BOMB HAS BEEN PLANTED AT SITE {siteName}!", new Color(1f, 0.25f, 0.20f));
            _hud?.ShowWarningToast($"BOMB PLANTED AT SITE {siteName} — HOLD [E] TO DEFUSE!", new Color(1f, 0.35f, 0.25f), 4.5f);
            StartCoroutine(ClearBannerAfter(2.8f));
        }

        private IEnumerator ClearBannerAfter(float delay)
        {
            yield return new WaitForSeconds(delay);
            if (_roundActive) _hud?.ShowRoundBanner("", Color.white);
        }

        private void HandleBombDefused()
        {
            if (!_roundActive) return;
            if (IsOnlineMatch)
            {
                var net = OnlineMultiplayerManager.Instance;
                if (net != null && net.IsHost && _serverCompletedDefuser > 0)
                {
                    string name = _serverCompletedDefuser == net.LocalPeerId ? net.LocalPlayerName :
                        net.RemotePlayers.TryGetValue(_serverCompletedDefuser,out var avatar) && avatar != null ? avatar.playerName : "CT";
                    HandleOnlineBombDefuseRequested(_serverCompletedDefuser,name);
                }
                return;
            }
            _lastDefuseByLocalPlayer = _localDefuseOwnsBomb;
            _lastDefuseByName = _lastDefuseByLocalPlayer ? "Você" : FindDefusingBotName();
            GetComponent<MatchReviewCollector>()?.Objective(false, _lastDefuseByName);
            if (_lastDefuseByLocalPlayer) AddMoney(300);
            EndRound(true, "BOMB HAS BEEN DEFUSED — COUNTER-TERRORISTS WIN!");
        }

        private string FindDefusingBotName()
        {
            for (int i = 0; i < _activeBots.Count; i++)
            {
                GameObject bot = _activeBots[i];
                if (bot != null && bot.TryGetComponent<BotAI>(out var ai) && ai.HoldingDefuse) return bot.name;
            }
            return "Bot";
        }

        private void ApplyLocalBombBlastDamage(Vector3 blastPos)
        {
            const float blastRadius = 32f;
            if (_playerMovement != null && _playerHealth != null && !_playerHealth.IsDead)
            {
                float dist = Vector3.Distance(_playerMovement.transform.position, blastPos);
                if (dist <= blastRadius)
                {
                    float dmg = Mathf.Lerp(500f, 35f, dist / blastRadius);
                    _playerHealth.TakeDamage(dmg, "C4", "C4 Explosion", false);
                }
            }
            _hud?.TriggerDamageFlash();
        }

        private void HandleBombExploded()
        {
            if (!_roundActive || _resolvingBombBlast) return;

            Vector3 blastPos = _plantedBomb != null ? _plantedBomb.transform.position : Vector3.zero;
            if (IsOnlineMatch)
            {
                OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
                if (net != null && net.IsHost)
                {
                    net.BroadcastBombExploded(blastPos);
                    ApplyLocalBombBlastDamage(blastPos);
                    HostEndOnlineRound(false, "BOMBA EXPLODIU — TERRORISTAS VENCEM!");
                }
                return;
            }

            const float blastRadius = 32f;
            // Health callbacks may run synchronously; elimination cannot override the objective.
            _resolvingBombBlast = true;
            try
            {
                ApplyLocalBombBlastDamage(blastPos);
                for (int i = 0; i < _activeBots.Count; i++)
                {
                    GameObject bot = _activeBots[i];
                    if (bot == null || !bot.TryGetComponent<HealthSystem>(out var bh) || bh.IsDead) continue;
                    float d = Vector3.Distance(bot.transform.position, blastPos);
                    if (d <= blastRadius)
                        bh.TakeDamage(Mathf.Lerp(500f, 35f, d / blastRadius), "C4", "C4 Explosion", false);
                }
            }
            finally
            {
                _resolvingBombBlast = false;
                if (_roundActive) EndRound(false, "BOMB EXPLODED — TERRORISTS WIN!");
            }
        }

        private bool IsKnownBotName(string name)
        {
            foreach (GameObject bot in _activeBots)
                if (bot != null && string.Equals(bot.name, name, System.StringComparison.Ordinal)) return true;
            return false;
        }

        private void HandleBotDied(HealthSystem botHealth, string attacker, string weapon, bool isHeadshot)
        {
            botHealth.OnDied -= HandleBotDied;
            _aliveBots = Mathf.Max(0, _aliveBots - 1);
            if (!_roundActive) return;
            string bName = botHealth.gameObject.name;
            _botDeaths[bName] = (_botDeaths.TryGetValue(bName, out int d) ? d : 0) + 1;
            if (attacker == "Você")
            {
                _killsThisRound++;
                _playerKills++;
                if (isHeadshot) _playerHeadshots++;
                MatchRules.RecordKill(attacker, isHeadshot);
                AddMoney(killReward);
                if (CurrentGameMode == GameMode.ArmsRace)
                    AdvanceArmsRaceWeapon();
                _audio?.PlaySound(SoundType.KillChime, 0.75f);
                _hud?.UpdateRoundKills(_killsThisRound);
            }
            else if (!string.IsNullOrEmpty(attacker) && attacker != bName && IsKnownBotName(attacker))
            {
                _botKills[attacker] = (_botKills.TryGetValue(attacker, out int kills) ? kills : 0) + 1;
                MatchRules.RecordKill(attacker, isHeadshot);
            }

            BotAI ai = botHealth.GetComponent<BotAI>();
            if (ai != null && ai.isBombCarrier && _plantedBomb == null)
            {
                ai.isBombCarrier = false;
                if (!IsOnlineMatch && _roundActive && !_resolvingBombBlast)
                    SpawnLooseRadarC4(botHealth.transform.position);
                _hud?.ShowWarningToast("BOMB CARRIER ELIMINATED!", new Color(0.35f, 0.85f, 1f), 3.0f);
            }

            _hud?.AddKillfeedEntry(attacker, weapon, isHeadshot, bName);
            if (_resolvingBombBlast) return;

            if (CurrentGameMode == GameMode.Deathmatch)
            {
                StartCoroutine(RespawnBotRoutine(botHealth.gameObject));
                return;
            }

            if (_roundActive && _aliveBots == 0)
            {
                if (_playerTeam == "CT")
                {
                    if (_plantedBomb != null && !_plantedBomb.IsFinished)
                    {
                        _hud?.ShowWarningToast("ALL TERRORISTS ELIMINATED - DEFUSE THE BOMB!", new Color(1f, 0.75f, 0.22f), 4.0f);
                    }
                    else
                    {
                        EndRound(true, "COUNTER-TERRORISTS WIN!");
                    }
                }
                else
                {
                    EndRound(false, "ALL CTs ELIMINATED - TERRORISTS WIN!");
                }
            }
        }

        private void HandlePlayerDied(HealthSystem playerHealth, string attacker, string weapon, bool isHeadshot)
        {
            // Immediately freeze movement, disable input & shooting, and drop camera view!
            _playerMovement?.SetInputEnabled(false);
            _playerMovement?.SetMovementFrozen(true);
            _weaponController?.SetCanShoot(false);
            // HUD receives the health transition; avoid a second flash or rolling the spectator camera.

            if (IsOfflinePractice)
            {
                _practiceTraining?.NotifyDeath();
                _hud?.ShowRoundBanner("TREINO: VOCÊ MORREU — F8 OU REINICIAR PARA RECUPERAR", new Color(1f, .75f, .25f));
                return;
            }

            if (!_roundActive) return;

            if (IsOnlineMatch)
            {
                if (_onlineIsWarmup)
                {
                    StartCoroutine(OnlineRespawnRoutine());
                }
                else
                {
                    _hud?.ShowRoundBanner("VOCÊ MORREU - MODO ESPECTADOR ATIVADO", new Color(1f, 0.35f, 0.35f));
                    _spectator?.BeginSpectating(_onlineTeam);
                }
                return;
            }

            _playerDeaths++;
            if (!string.IsNullOrEmpty(attacker) && attacker != "C4")
            {
                _botKills[attacker] = (_botKills.TryGetValue(attacker, out int k) ? k : 0) + 1;
            }
            _hud?.AddKillfeedEntry(attacker, weapon, isHeadshot, "You");

            if (CurrentGameMode == GameMode.Deathmatch)
            {
                StartCoroutine(DeathmatchRespawnPlayerRoutine());
                return;
            }

            if (_resolvingBombBlast) return;
            bool ctWonRound = (_playerTeam == "T");
            string deathMsg = attacker == "C4"
                ? "BOMB EXPLODED - TERRORISTS WIN!"
                : (ctWonRound ? "YOU DIED - COUNTER-TERRORISTS WIN!" : "YOU DIED - TERRORISTS WIN!");
            EndRound(ctWonRound, deathMsg);
        }

        private void HandlePlayerHealthChanged(float hp, float armor)
        {
            if (hp < _lastPlayerHealth)
            {
                _hud?.TriggerDamageFlash();
                CS2Prototype.Player.TaggingSystem.ApplyTag(_playerMovement, 1.0f);
            }
            _lastPlayerHealth = hp;
            _hud?.UpdateHealth(hp, armor, _playerHealth != null ? _playerHealth.ArmorCapacity : 100f);
        }

        private void EndRound(bool ctWon, string bannerMessage)
        {
            if (!_roundActive) return;
            StopLocalObjective();
            _roundActive = false;
            _weaponController?.SetCanShoot(false);
            foreach (GameObject bot in _activeBots)
                if (bot != null && bot.TryGetComponent<BotAI>(out var ai)) ai.enabled = false;
            ResetBuyWindow();
            GrenadeBehavior.ClearRound();
            GrenadeSmoke.ClearRound();
            FireArea.ClearRound();
            _hud?.SetDefuseProgress(false, 0f);
            _hud?.SetInteractionPrompt("");

            bool defuseByLocalPlayer = bannerMessage.Contains("DEFUSED") && _lastDefuseByLocalPlayer;
            string defuserName = _lastDefuseByLocalPlayer ? "Você" :
                !string.IsNullOrEmpty(_lastDefuseByName) ? _lastDefuseByName : "Bot";
            if (defuseByLocalPlayer) _playerDefusesThisMatch++;

            RoundWinReason winReason = bannerMessage.Contains("DEFUSED") ? RoundWinReason.BombDefused
                : (bannerMessage.Contains("EXPLODED") ? RoundWinReason.BombExploded
                : (bannerMessage.Contains("TIME") ? RoundWinReason.TimeExpired : RoundWinReason.Elimination));

            if (winReason == RoundWinReason.BombDefused) MatchRules.RecordDefuse(defuserName);
            _lastDefuseByLocalPlayer = false;
            _lastDefuseByName = null;

            bool resolved = MatchRules.TryResolveRound(ctWon, winReason, out RoundMvpInfo mvp, out MatchResultSummary summary);
            bool playerTeamWon = (ctWon && _playerTeam == "CT") || (!ctWon && _playerTeam == "T");

            CtScore = MatchRules.CtScore;
            TScore = MatchRules.TScore;

            if (resolved && summary.matchFinished)
            {
                bool playerWonMatch = (summary.winnerSide == _playerTeam);
                bool isDraw = summary.winnerSide == "DRAW";
                string mapName = ActiveMap != null ? ActiveMap.displayName : "DE_MIRAGE";
                CompetitiveRankManager.TryRecordMatchResult(_currentMatchId, mapName, playerWonMatch, isDraw, 1000, CtScore, TScore, _playerKills, _playerDeaths, _playerHeadshots, _playerDefusesThisMatch, out int delta);
                // Persistência local simples (progresso/histórico)
                PlayerPrefs.SetInt("mirage.stats.matches", PlayerPrefs.GetInt("mirage.stats.matches", 0) + 1);
                if (playerWonMatch) PlayerPrefs.SetInt("mirage.stats.wins", PlayerPrefs.GetInt("mirage.stats.wins", 0) + 1);
                else if (isDraw) PlayerPrefs.SetInt("mirage.stats.draws", PlayerPrefs.GetInt("mirage.stats.draws", 0) + 1);
                else PlayerPrefs.SetInt("mirage.stats.losses", PlayerPrefs.GetInt("mirage.stats.losses", 0) + 1);
                PlayerPrefs.SetInt("mirage.stats.kills", PlayerPrefs.GetInt("mirage.stats.kills", 0) + _playerKills);
                PlayerPrefs.SetInt("mirage.stats.deaths", PlayerPrefs.GetInt("mirage.stats.deaths", 0) + _playerDeaths);
                PlayerPrefs.Save();
                string deltaStr = delta >= 0 ? $"+{delta}" : delta.ToString();
                string divLabel = CompetitiveRankManager.GetDivisionLabel(CompetitiveRankManager.CurrentDivision);
                _hud?.ShowRoundBanner($"FIM DE PARTIDA ({CtScore}:{TScore}) — MVP: {summary.matchMvp.playerName} | MMR: {CompetitiveRankManager.Profile.mmr} ({deltaStr}) [{divLabel}]",
                    playerWonMatch ? new Color(0.35f, 0.95f, 0.55f) : new Color(1f, 0.45f, 0.35f));
                RefreshScoreboards(_roundTimer, _plantedBomb != null);
                return;
            }

            if (playerTeamWon) _lossBonus.RecordWin(); else _lossBonus.RecordLoss();
            int lossBonus = _lossBonus.GetBonus();

            // Regulation halftime resets money/weapons; an overtime side swap
            // (SideSwapPending) only flips teams and keeps the round reward below.
            bool regulationHalftime = MatchRules.HalftimePending;
            if (regulationHalftime || MatchRules.SideSwapPending)
            {
                _playerTeam = _playerTeam == "CT" ? "T" : "CT";
                if (regulationHalftime)
                {
                    _lossBonus.Reset();
                    PlayerMoney = startingMoney;
                    _hud?.UpdateMoney(PlayerMoney);
                    _hud?.ShowRoundBanner($"{bannerMessage}  |  MVP: {mvp.playerName}", ctWon ? new Color(0.35f, 0.78f, 1f) : new Color(0.95f, 0.68f, 0.22f));
                    _hud?.ShowWarningToast($"HALFTIME! TROCA DE LADOS — AGORA VOCÊ É {_playerTeam}!", new Color(0.35f, 0.85f, 1f), 4.0f);
                }
                else
                {
                    _hud?.ShowWarningToast($"PRORROGAÇÃO! TROCA DE LADOS — AGORA VOCÊ É {_playerTeam}!", new Color(0.35f, 0.85f, 1f), 4.0f);
                }
            }
            if (regulationHalftime)
            {
                // Halftime: money was reset above; no round win/loss reward.
            }
            else if (playerTeamWon)
            {
                AddMoney(roundWinReward);
                _hud?.ShowRoundBanner($"{bannerMessage}  |  MVP: {mvp.playerName}", ctWon ? new Color(0.35f, 0.78f, 1f) : new Color(0.95f, 0.68f, 0.22f));
                _hud?.ShowWarningToast($"{(ctWon ? "COUNTER-TERRORISTS" : "TERRORISTS")} WIN THE ROUND! (+${roundWinReward})", new Color(0.35f, 0.90f, 0.55f), 3.2f);
            }
            else
            {
                AddMoney(lossBonus);
                _hud?.ShowRoundBanner($"{bannerMessage}  |  MVP: {mvp.playerName}", new Color(1f, 0.35f, 0.35f));
                _hud?.ShowWarningToast($"{(ctWon ? "COUNTER-TERRORISTS" : "TERRORISTS")} WIN THE ROUND! (+${lossBonus})", new Color(1f, 0.45f, 0.35f), 3.2f);
            }

            RefreshScoreboards(_roundTimer, _plantedBomb != null);
            bool resetWeapons = MatchRules.HalftimePending || (_playerHealth != null && _playerHealth.IsDead);
            StartCoroutine(NextRoundRoutine(resetWeapons));
        }

        private IEnumerator NextRoundRoutine(bool resetWeapons)
        {
            yield return new WaitForSeconds(3.5f);
            if (resetWeapons && _weaponController != null)
            {
                _weaponController.ResetToPistolOnly();
            }
            StartRound(false);
        }
    }
}
