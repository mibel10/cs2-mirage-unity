using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using CS2Prototype.AI;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;

namespace CS2Prototype.Core
{
    public class GameManager : MonoBehaviour
    {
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

        private float _botInaccuracyDeg = 3.5f;
        private float _botFireInterval = 0.52f;

        public int PlayerMoney { get; private set; }
        public int RoundNumber { get; private set; }
        public int CtScore { get; private set; }
        public int TScore { get; private set; }
        public bool IsOnlineMatch { get; private set; }
        private string _onlineTeam = "CT";
        private string _playerTeam = "CT";
        private float _playerPlantProgress;

        private int _playerKills;
        private int _playerDeaths;
        private int _playerHeadshots;
        private readonly Dictionary<string, int> _botKills = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _botDeaths = new Dictionary<string, int>();

        private float _roundTimer;
        private bool _roundActive;
        private readonly List<GameObject> _activeBots = new List<GameObject>();
        private int _aliveBots;
        private int _killsThisRound;
        private float _lastPlayerHealth = 100f;
        private PlantedBomb _plantedBomb;

        private PlayerMovement _playerMovement;
        private HealthSystem _playerHealth;
        private WeaponController _weaponController;
        private HUDController _hud;
        private ProceduralAudio _audio;

        private void Start()
        {
            _playerMovement = FindFirstObjectByType<PlayerMovement>();
            _weaponController = FindFirstObjectByType<WeaponController>();
            _hud = FindFirstObjectByType<HUDController>();
            _audio = FindFirstObjectByType<ProceduralAudio>();

            if (_playerMovement != null)
            {
                _playerHealth = _playerMovement.GetComponent<HealthSystem>();
                if (_playerHealth != null)
                {
                    _playerHealth.OnHealthChanged += HandlePlayerHealthChanged;
                    _playerHealth.OnDied += HandlePlayerDied;
                }
            }

            PlayerMoney = startingMoney;
            _hud?.UpdateMoney(PlayerMoney);

            if (!startInMainMenu)
            {
                StartMatch(botsPerRound, _botInaccuracyDeg, _botFireInterval);
            }
        }

        public void StartMatch(int botCount, float botInaccuracyDeg, float botFireInterval, string playerTeam = "CT")
        {
            StopAllCoroutines();
            IsOnlineMatch = false;
            _playerTeam = playerTeam == "T" ? "T" : "CT";
            OnlineMultiplayerManager.Instance?.Disconnect();
            botsPerRound = botCount;
            _botInaccuracyDeg = botInaccuracyDeg;
            _botFireInterval = botFireInterval;
            RoundNumber = 0;
            CtScore = 0;
            TScore = 0;
            _playerKills = 0;
            _playerDeaths = 0;
            _playerHeadshots = 0;
            _botKills.Clear();
            _botDeaths.Clear();
            PlayerMoney = startingMoney;
            _hud?.UpdateMoney(PlayerMoney);
            StartRound(true);
        }

        public void StartOnlineMatch(string team)
        {
            StopAllCoroutines();
            IsOnlineMatch = true;
            _onlineTeam = team == "T" ? "T" : "CT";
            RoundNumber = 1;
            CtScore = 0;
            TScore = 0;
            _roundTimer = 600f;
            _roundActive = true;
            PlayerMoney = 6000;
            ClearRoundEntities();
            RespawnLocalOnlinePlayer();
            _hud?.UpdateMoney(PlayerMoney);
            _hud?.ShowRoundBanner($"ONLINE MATCH ({_onlineTeam}) — PRESS [B] TO BUY!", new Color(0.35f, 0.85f, 1f));
            StartCoroutine(ClearBannerAfter(2.8f));
        }

        private void RespawnLocalOnlinePlayer()
        {
            Vector3 spawnPos = _onlineTeam == "T" ? new Vector3(16f, 0.15f, 31f) : new Vector3(16f, 0.15f, -31f);
            Quaternion spawnRot = _onlineTeam == "T" ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;

            if (_playerMovement != null)
            {
                _playerMovement.TeleportTo(spawnPos, spawnRot);
                _playerMovement.SetInputEnabled(true);
                _playerMovement.SetMovementFrozen(false);
                if (_playerMovement.cameraTransform != null)
                {
                    _playerMovement.cameraTransform.localPosition = new Vector3(0f, _playerMovement.standingCamY, 0f);
                    _playerMovement.cameraTransform.localRotation = Quaternion.identity;
                }
            }

            if (_playerHealth != null)
            {
                _lastPlayerHealth = _playerHealth.maxHealth;
                _playerHealth.ResetHealth(100f);
            }

            if (_weaponController != null)
            {
                _weaponController.SetCanShoot(true);
                _weaponController.EnsureDefaultLoadout();
                _weaponController.RefillAllAmmo();
            }
        }

        private IEnumerator OnlineRespawnRoutine()
        {
            _hud?.ShowRoundBanner("YOU DIED — RESPAWNING IN 3s...", new Color(1f, 0.35f, 0.35f));
            yield return new WaitForSeconds(3.0f);
            if (IsOnlineMatch && _roundActive)
            {
                RespawnLocalOnlinePlayer();
                _hud?.ShowRoundBanner("", Color.white);
            }
        }

        public void ReturnToMainMenu()
        {
            StopAllCoroutines();
            _roundActive = false;
            IsOnlineMatch = false;
            OnlineMultiplayerManager.Instance?.Disconnect();
            _playerMovement?.SetMovementFrozen(false);
            ClearRoundEntities();
        }

        private void ClearRoundEntities()
        {
            foreach (GameObject bot in _activeBots)
            {
                if (bot != null) Destroy(bot);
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
            if (_playerHealth != null)
            {
                _playerHealth.OnHealthChanged -= HandlePlayerHealthChanged;
                _playerHealth.OnDied -= HandlePlayerDied;
            }
        }

        private void Update()
        {
            if (!_roundActive) return;

            bool bombPlanted = _plantedBomb != null && !_plantedBomb.IsFinished;
            float displayTime = bombPlanted ? _plantedBomb.TimeRemaining : _roundTimer;

            if (!bombPlanted)
            {
                _roundTimer -= Time.deltaTime;
                if (_roundTimer <= 0f)
                {
                    EndRound(true, "TIME EXPIRED — COUNTER-TERRORISTS WIN!");
                    return;
                }
            }

            UpdateInteractionAndDefuse();
            RefreshScoreboards(displayTime, bombPlanted);
        }

        private void UpdateInteractionAndDefuse()
        {
            if (_playerMovement == null || (_playerHealth != null && _playerHealth.IsDead))
            {
                _hud?.SetInteractionPrompt("");
                _hud?.SetDefuseProgress(false, 0f);
                return;
            }

            // Priority 1: Defuse (CT) or Plant (T)
            if (_playerTeam == "CT" && _plantedBomb != null && !_plantedBomb.IsFinished)
            {
                float dist = Vector3.Distance(_playerMovement.transform.position, _plantedBomb.transform.position);
                if (dist <= 3.5f)
                {
                    bool holdingE = CrossPlatformInput.GetInteractHeld();
                    _plantedBomb.UpdateDefuse(holdingE, Time.deltaTime);
                    _hud?.SetInteractionPrompt(holdingE ? "DEFUSING BOMB..." : "HOLD [E] / [X] TO DEFUSE BOMB");
                    _hud?.SetDefuseProgress(holdingE, _plantedBomb.DefuseProgress);
                    return;
                }
                else
                {
                    _plantedBomb.UpdateDefuse(false, Time.deltaTime);
                    _hud?.SetDefuseProgress(false, 0f);
                }
            }
            else if (_playerTeam == "T" && !IsOnlineMatch && _plantedBomb == null)
            {
                string nearSite = null;
                if (bombSiteA != null && Vector3.Distance(_playerMovement.transform.position, bombSiteA.position) <= 5.5f) nearSite = "A";
                else if (bombSiteB != null && Vector3.Distance(_playerMovement.transform.position, bombSiteB.position) <= 5.5f) nearSite = "B";

                if (nearSite != null)
                {
                    bool holdingE = CrossPlatformInput.GetInteractHeld();
                    if (holdingE)
                    {
                        _playerPlantProgress += Time.deltaTime / 2.5f;
                        _hud?.SetInteractionPrompt($"PLANTING C4 AT SITE {nearSite}...");
                        _hud?.SetDefuseProgress(true, _playerPlantProgress);
                        if (_playerPlantProgress >= 1f)
                        {
                            _playerPlantProgress = 0f;
                            _hud?.SetDefuseProgress(false, 0f);
                            HandleBombPlanted(_playerMovement.transform.position, nearSite);
                        }
                    }
                    else
                    {
                        _playerPlantProgress = 0f;
                        _hud?.SetInteractionPrompt($"HOLD [E] / [X] TO PLANT C4 AT SITE {nearSite}");
                        _hud?.SetDefuseProgress(false, 0f);
                    }
                    return;
                }
                else
                {
                    _playerPlantProgress = 0f;
                    _hud?.SetDefuseProgress(false, 0f);
                }
            }
            else
            {
                _playerPlantProgress = 0f;
                _hud?.SetDefuseProgress(false, 0f);
            }

            // Priority 2: Nearby dropped weapon on the floor
            if (_weaponController != null)
            {
                DroppedWeapon nearby = _weaponController.FindNearestDroppedWeapon(3.0f);
                if (nearby != null)
                {
                    _hud?.SetInteractionPrompt($"PRESS [E] TO PICK UP {nearby.displayName.ToUpper()}");
                    return;
                }
            }

            _hud?.SetInteractionPrompt("");
        }

        private void RefreshScoreboards(float displayTime, bool bombPlanted)
        {
            if (IsOnlineMatch && OnlineMultiplayerManager.Instance != null)
            {
                OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
                StringBuilder oCt = new StringBuilder();
                StringBuilder oT = new StringBuilder();
                int oCtAlive = 0, oTAlive = 0;

                bool localAlive = _playerHealth == null || !_playerHealth.IsDead;
                string localLine = $"{net.LocalPlayerName} (You)   K: {net.LocalOnlineKills}   D: {net.LocalOnlineDeaths}   ${PlayerMoney}   [{(localAlive ? "<color=#55EE77>ALIVE</color>" : "<color=#FF5555>DEAD</color>")}]";
                if (net.LocalTeam == "CT") { oCt.AppendLine(localLine); if (localAlive) oCtAlive++; }
                else { oT.AppendLine(localLine); if (localAlive) oTAlive++; }

                foreach (var kv in net.RemotePlayers)
                {
                    RemotePlayerAvatar av = kv.Value;
                    if (av == null) continue;
                    string line = $"{av.playerName,-16} K: {av.kills}   D: {av.deaths}   [{(av.isAlive ? "<color=#55EE77>ALIVE</color>" : "<color=#FF5555>DEAD</color>")}]";
                    if (av.team == "CT") { oCt.AppendLine(line); if (av.isAlive) oCtAlive++; }
                    else { oT.AppendLine(line); if (av.isAlive) oTAlive++; }
                }

                _hud?.UpdateTopScoreboard(RoundNumber, displayTime, CtScore, TScore, oCtAlive, oTAlive, false);
                _hud?.UpdateTabScoreboard(CtScore, TScore, oCt.ToString(), oT.ToString());
                return;
            }

            int playerAlive = (_playerHealth != null && !_playerHealth.IsDead) ? 1 : 0;
            bool playerIsCt = _playerTeam == "CT";
            int ctAlive = playerIsCt ? playerAlive : _aliveBots;
            int tAlive = playerIsCt ? _aliveBots : playerAlive;
            _hud?.UpdateTopScoreboard(RoundNumber, displayTime, CtScore, TScore, ctAlive, tAlive, bombPlanted);

            StringBuilder ctSb = new StringBuilder();
            StringBuilder tSb = new StringBuilder();
            string pStatus = playerAlive == 1 ? "<color=#55EE77>ALIVE</color>" : "<color=#FF5555>DEAD</color>";
            string pRow = $"You ({_playerTeam})            K: {_playerKills}   D: {_playerDeaths}   HS: {_playerHeadshots}   ${PlayerMoney}   [{pStatus}]";
            if (playerIsCt) ctSb.AppendLine(pRow);
            else tSb.AppendLine(pRow);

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
                string tag = !alive ? "<color=#FF5555>DEAD</color>" : (ai != null && ai.isBombCarrier ? "<color=#E59819>ALIVE [C4]</color>" : "<color=#55EE77>ALIVE</color>");
                string bRow = $"{bName,-18}  K: {bk}   D: {bd}   [{tag}]";
                if (playerIsCt) tSb.AppendLine(bRow);
                else ctSb.AppendLine(bRow);
            }

            _hud?.UpdateTabScoreboard(CtScore, TScore, ctSb.ToString(), tSb.ToString());
        }

        public bool SpendMoney(int amount)
        {
            if (PlayerMoney < amount) return false;
            PlayerMoney -= amount;
            _hud?.UpdateMoney(PlayerMoney);
            return true;
        }

        public void AddMoney(int amount)
        {
            PlayerMoney = Mathf.Min(maxMoney, PlayerMoney + amount);
            _hud?.UpdateMoney(PlayerMoney);
        }

        private void StartRound(bool isFirstRound)
        {
            RoundNumber++;
            _roundTimer = roundDuration;
            _roundActive = false;
            _killsThisRound = 0;
            _hud?.UpdateRoundKills(0);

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
                float keptArmor = (!isFirstRound && !_playerHealth.IsDead) ? _playerHealth.CurrentArmor : 0f;
                _lastPlayerHealth = _playerHealth.maxHealth;
                _playerHealth.ResetHealth(keptArmor);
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

            StartCoroutine(FreezeTimeRoutine());
        }

        private IEnumerator FreezeTimeRoutine()
        {
            _playerMovement?.SetMovementFrozen(true);

            for (int sec = 3; sec >= 1; sec--)
            {
                _hud?.ShowRoundBanner($"FREEZE TIME: {sec}  (Press [B] to Buy)", new Color(0.95f, 0.72f, 0.22f));
                _audio?.PlaySound(SoundType.ScopeClick, 0.5f);
                yield return new WaitForSeconds(1f);
            }

            string startMsg = _playerTeam == "T"
                ? "PLANT THE C4 AT SITE A OR B!"
                : "DEFEND BOMBSITES A & B!";
            _hud?.ShowRoundBanner(startMsg, _playerTeam == "T" ? new Color(0.95f, 0.65f, 0.20f) : new Color(0.35f, 0.78f, 1f));
            _playerMovement?.SetMovementFrozen(false);
            _roundActive = true;
            SpawnBots();

            yield return new WaitForSeconds(1.5f);
            if (_roundActive && _plantedBomb == null) _hud?.ShowRoundBanner("", Color.white);
        }

        private void SpawnBots()
        {
            Transform[] spawns = (_playerTeam == "T" && ctBotSpawnPoints != null && ctBotSpawnPoints.Length > 0)
                ? ctBotSpawnPoints
                : botSpawnPoints;

            if (botPrefab == null || spawns == null || spawns.Length == 0) return;

            bool spawnTerroristBots = (_playerTeam == "CT");
            int count = Mathf.Min(botsPerRound, spawns.Length);
            int carrierIdx = spawnTerroristBots ? Random.Range(0, count) : -1;
            bool targetA = Random.value > 0.45f;
            Transform chosenSite = targetA ? bombSiteA : bombSiteB;
            string siteName = targetA ? "A" : "B";

            for (int i = 0; i < count; i++)
            {
                Transform sp = spawns[i];
                GameObject botObj = Instantiate(botPrefab, sp.position, sp.rotation);
                _activeBots.Add(botObj);
                _aliveBots++;

                string botName = spawnTerroristBots ? $"T_Bot_{i + 1}" : $"CT_Bot_{i + 1}";
                BotAI ai = botObj.GetComponent<BotAI>();
                if (ai != null)
                {
                    ai.aimInaccuracyDeg = _botInaccuracyDeg;
                    ai.fireInterval = _botFireInterval;
                    ai.Initialize(botName, waypoints, _playerMovement != null ? _playerMovement.transform : null);

                    if (spawnTerroristBots && i == carrierIdx && chosenSite != null)
                    {
                        ai.isBombCarrier = true;
                        ai.targetBombsite = chosenSite;
                        ai.targetSiteName = siteName;
                        ai.OnBombPlantedByBot = HandleBombPlanted;
                    }
                }

                // Tint CT bots blue headband so they look like Counter-Terrorists
                if (!spawnTerroristBots)
                {
                    Transform hb = botObj.transform.Find("Head/Headband");
                    if (hb != null)
                    {
                        Renderer r = hb.GetComponent<Renderer>();
                        if (r != null) r.material.color = new Color(0.20f, 0.62f, 1.0f);
                    }
                }

                HealthSystem botHealth = botObj.GetComponent<HealthSystem>();
                if (botHealth != null)
                {
                    botHealth.ResetHealth(0f);
                    botHealth.OnDied += HandleBotDied;
                }
            }
        }

        private void HandleBombPlanted(Vector3 plantPos, string siteName)
        {
            if (!_roundActive || _plantedBomb != null) return;

            _plantedBomb = PlantedBomb.Spawn(plantPos, siteName);
            _plantedBomb.OnExploded += HandleBombExploded;
            _plantedBomb.OnDefused += HandleBombDefused;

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
            EndRound(true, "BOMB HAS BEEN DEFUSED — COUNTER-TERRORISTS WIN!");
        }

        private void HandleBombExploded()
        {
            if (!_roundActive) return;

            Vector3 blastPos = _plantedBomb != null ? _plantedBomb.transform.position : Vector3.zero;
            const float blastRadius = 32f;

            // Deal lethal/heavy C4 blast damage to Player based on distance
            if (_playerMovement != null && _playerHealth != null && !_playerHealth.IsDead)
            {
                float dist = Vector3.Distance(_playerMovement.transform.position, blastPos);
                if (dist <= blastRadius)
                {
                    float dmg = Mathf.Lerp(500f, 35f, dist / blastRadius);
                    _playerHealth.TakeDamage(dmg, "C4", "C4 Explosion", false);
                }
            }

            // Also damage any nearby bots caught in the explosion
            for (int i = 0; i < _activeBots.Count; i++)
            {
                if (_activeBots[i] == null) continue;
                HealthSystem bh = _activeBots[i].GetComponent<HealthSystem>();
                if (bh != null && !bh.IsDead)
                {
                    float d = Vector3.Distance(_activeBots[i].transform.position, blastPos);
                    if (d <= blastRadius)
                    {
                        bh.TakeDamage(Mathf.Lerp(500f, 35f, d / blastRadius), "C4", "C4 Explosion", false);
                    }
                }
            }

            _hud?.TriggerDamageFlash();
            if (_roundActive)
            {
                EndRound(false, "BOMB EXPLODED — TERRORISTS WIN!");
            }
        }

        private void HandleBotDied(HealthSystem botHealth, string attacker, string weapon, bool isHeadshot)
        {
            botHealth.OnDied -= HandleBotDied;
            _aliveBots = Mathf.Max(0, _aliveBots - 1);
            _killsThisRound++;
            _playerKills++;
            if (isHeadshot) _playerHeadshots++;

            string bName = botHealth.gameObject.name;
            _botDeaths[bName] = (_botDeaths.TryGetValue(bName, out int d) ? d : 0) + 1;

            BotAI ai = botHealth.GetComponent<BotAI>();
            if (ai != null && ai.isBombCarrier && _plantedBomb == null)
            {
                ai.isBombCarrier = false;
                _hud?.ShowWarningToast("BOMB CARRIER ELIMINATED!", new Color(0.35f, 0.85f, 1f), 3.0f);
            }

            AddMoney(killReward);
            _audio?.PlaySound(SoundType.KillChime, 0.75f);
            _hud?.UpdateRoundKills(_killsThisRound);
            _hud?.AddKillfeedEntry(attacker, weapon, isHeadshot, bName);

            if (_roundActive && _aliveBots == 0)
            {
                if (_playerTeam == "CT")
                {
                    if (_plantedBomb != null && !_plantedBomb.IsFinished)
                    {
                        _hud?.ShowWarningToast("ALL TERRORISTS ELIMINATED — DEFUSE THE BOMB!", new Color(1f, 0.75f, 0.22f), 4.0f);
                    }
                    else
                    {
                        EndRound(true, "COUNTER-TERRORISTS WIN!");
                    }
                }
                else
                {
                    EndRound(false, "ALL CTs ELIMINATED — TERRORISTS WIN!");
                }
            }
        }

        private void HandlePlayerDied(HealthSystem playerHealth, string attacker, string weapon, bool isHeadshot)
        {
            // Immediately freeze movement, disable input & shooting, and drop camera view!
            _playerMovement?.SetInputEnabled(false);
            _playerMovement?.SetMovementFrozen(true);
            _weaponController?.SetCanShoot(false);
            if (_playerMovement != null && _playerMovement.cameraTransform != null)
            {
                _playerMovement.cameraTransform.localPosition = new Vector3(0f, 0.35f, 0f);
                _playerMovement.cameraTransform.localRotation = Quaternion.Euler(0f, 0f, 38f);
            }
            _hud?.TriggerDamageFlash();

            if (!_roundActive) return;

            if (IsOnlineMatch)
            {
                StartCoroutine(OnlineRespawnRoutine());
                return;
            }

            _playerDeaths++;
            if (!string.IsNullOrEmpty(attacker) && attacker != "C4")
            {
                _botKills[attacker] = (_botKills.TryGetValue(attacker, out int k) ? k : 0) + 1;
            }
            _hud?.AddKillfeedEntry(attacker, weapon, isHeadshot, "You");
            bool ctWonRound = (_playerTeam == "T");
            string deathMsg = attacker == "C4"
                ? "BOMB EXPLODED — TERRORISTS WIN!"
                : (ctWonRound ? "YOU DIED — COUNTER-TERRORISTS WIN!" : "YOU DIED — TERRORISTS WIN!");
            EndRound(ctWonRound, deathMsg);
        }

        private void HandlePlayerHealthChanged(float hp, float armor)
        {
            if (hp < _lastPlayerHealth)
            {
                _hud?.TriggerDamageFlash();
            }
            _lastPlayerHealth = hp;
            _hud?.UpdateHealth(hp, armor);
        }

        private void EndRound(bool ctWon, string bannerMessage)
        {
            _roundActive = false;
            _hud?.SetDefuseProgress(false, 0f);
            _hud?.SetInteractionPrompt("");

            bool playerTeamWon = (ctWon && _playerTeam == "CT") || (!ctWon && _playerTeam == "T");

            if (ctWon) CtScore++;
            else TScore++;

            if (playerTeamWon)
            {
                AddMoney(roundWinReward);
                _hud?.ShowRoundBanner(bannerMessage, ctWon ? new Color(0.35f, 0.78f, 1f) : new Color(0.95f, 0.68f, 0.22f));
                _hud?.ShowWarningToast($"{(ctWon ? "COUNTER-TERRORISTS" : "TERRORISTS")} WIN THE ROUND! (+$3250)", new Color(0.35f, 0.90f, 0.55f), 3.2f);
            }
            else
            {
                AddMoney(roundLossReward);
                _hud?.ShowRoundBanner(bannerMessage, new Color(1f, 0.35f, 0.35f));
                _hud?.ShowWarningToast($"{(ctWon ? "COUNTER-TERRORISTS" : "TERRORISTS")} WIN THE ROUND! (+$1400)", new Color(1f, 0.45f, 0.35f), 3.2f);
            }

            RefreshScoreboards(_roundTimer, _plantedBomb != null);
            bool resetWeapons = !playerTeamWon || (_playerHealth != null && _playerHealth.IsDead);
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
