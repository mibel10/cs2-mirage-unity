using System.Collections.Generic;
using CS2Prototype.AI;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.UI;
using CS2Prototype.Weapons;
using UnityEngine;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        private PracticeTrainingController _practiceTraining;
        public PracticeTrainingController PracticeTraining => _practiceTraining;
        public TrainingArenaController ClassicPractice => IsOfflinePractice ? _trainingArena : null;

        // A stale training flag must never unlock tools on a live transport.
        public bool IsOfflinePractice => PracticeSessionRules.Allowed(IsTrainingMode, IsOnlineMatch,
            (OnlineMultiplayerManager.Instance != null && (OnlineMultiplayerManager.Instance.IsOnlineActive ||
                OnlineMultiplayerManager.Instance.IsConnecting)) ||
            (_ugsNetworkService != null && (_ugsNetworkService.IsOnlineActive || _ugsNetworkService.IsConnecting)));
        public bool CanUsePracticeTools => PracticeSessionRules.ToolsAllowed(IsOfflinePractice, Application.isFocused,
            Time.timeScale > 0f, _menuInput != null && _menuInput.IsInMenuOrPaused, _buyInput != null && _buyInput.IsOpen);
        public bool PracticePanelOpen => IsOfflinePractice && _practiceTraining != null && _practiceTraining.PanelOpen;
        public bool CanSamplePractice => CanUsePracticeTools && !PracticePanelOpen;

        private void InstallPracticeTraining()
        {
            if (_practiceTraining == null)
                _practiceTraining = GetComponent<PracticeTrainingController>() ?? gameObject.AddComponent<PracticeTrainingController>();
            _practiceTraining.Bind(this, _playerMovement, _playerHealth,
                _playerMovement != null ? _playerMovement.GetComponent<GrenadeThrowController>() : null);
        }

        private void EndPracticeTraining()
        {
            _practiceTraining?.Exit();
        }

        public void SetPracticeInputBlocked(bool blocked)
        {
            if (!IsOfflinePractice) return;
            bool dead = _playerHealth != null && _playerHealth.IsDead;
            _playerMovement?.SetMovementFrozen(blocked || dead);
            _playerMovement?.SetInputEnabled(!blocked && !dead && CanUsePracticeTools);
            _weaponController?.SetCanShoot(!blocked && !dead && CanUsePracticeTools);
            CrossPlatformInput.ResetOnFocusChange();
        }

        public bool TryChangePracticeMap(string mapId)
        {
            if (!CanUsePracticeTools || maps == null) return false;
            MapDefinition selected = null;
            foreach (var map in maps)
                if (map != null && map.mapId == mapId) { selected = map; break; }
            if (selected == null) return false;
            _trainingArena?.StopTraining();
            ClearRoundEntities();
            _practiceTraining?.BeforeMapChange();
            SelectMapById(mapId);
            Physics.SyncTransforms();
            bool reset = TryResetPracticePlayer();
            _practiceTraining?.MapChanged();
            return reset;
        }

        public bool TryCapturePracticePose(out PracticePose pose)
        {
            pose = default;
            if (!IsOfflinePractice || ActiveMap == null || _playerMovement == null) return false;
            pose = new PracticePose
            {
                feet = ActiveMap.transform.InverseTransformPoint(_playerMovement.transform.position),
                yaw = Mathf.DeltaAngle(ActiveMap.transform.eulerAngles.y, _playerMovement.transform.eulerAngles.y),
                pitch = _playerMovement.PracticeViewPitch,
                crouched = _playerMovement.IsCrouching
            };
            return pose.IsValid;
        }

        public bool TryResetPracticePlayer()
        {
            if (!CanUsePracticeTools || ActiveMap == null || playerSpawnPoint == null) return false;
            var pose = new PracticePose
            {
                feet = ActiveMap.transform.InverseTransformPoint(playerSpawnPoint.position),
                yaw = Mathf.DeltaAngle(ActiveMap.transform.eulerAngles.y, playerSpawnPoint.eulerAngles.y)
            };
            return TryRestorePracticePose(pose);
        }

        public bool TryRestorePracticePose(PracticePose pose)
        {
            if (!CanUsePracticeTools || !pose.IsValid || ActiveMap == null || _playerMovement == null) return false;
            Vector3 feet = ActiveMap.transform.TransformPoint(pose.feet);
            Physics.SyncTransforms();
            if (!PracticePoseIsClear(feet, pose.crouched)) return false;
            ClearRoundEntities();
            _playerMovement.SetObjectiveInteraction(false);
            if (!_playerMovement.RestorePracticePose(this, feet, ActiveMap.transform.eulerAngles.y + pose.yaw, pose.pitch, pose.crouched)) return false;
            _playerHealth?.ResetWithEquippedArmor(false, equipFull: true);
            _spectator?.StopSpectating();
            PlayerMoney = 16000;
            _hud?.UpdateMoney(PlayerMoney);
            // Reset is a practice action, not a weapon-stat/physics modification.
            _weaponController?.GiveWeapon(WeaponId.AK47, true);
            _hud?.ShowRoundBanner("", Color.white);
            SetPracticeInputBlocked(PracticePanelOpen);
            return true;
        }

        public bool IsPracticePoseSupported(PracticePose pose)
        {
            return IsOfflinePractice && ActiveMap != null && _playerMovement != null && pose.IsValid &&
                PracticePoseIsClear(ActiveMap.transform.TransformPoint(pose.feet), pose.crouched);
        }

        public bool TryRefreshPracticeWeapon()
        {
            if (!CanUsePracticeTools || _playerHealth == null || _playerHealth.IsDead || _weaponController == null) return false;
            _weaponController.GiveWeapon(WeaponId.AK47, true);
            return true;
        }

        public void ClearPracticeUtilities()
        {
            if (!CanUsePracticeTools) return;
            FireArea.ClearRound();
            GrenadeBehavior.ClearRound();
            GrenadeSmoke.ClearRound();
        }

        private bool PracticePoseIsClear(Vector3 feet, bool crouched)
        {
            if (!PracticeSessionRules.Bounded(feet)) return false;
            Rect bounds = ActiveMap.RadarWorldBounds;
            if (!bounds.Contains(new Vector2(feet.x, feet.z))) return false;
            if (!Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, out var ground, 1.1f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || ground.normal.y < .55f ||
                ground.distance > .55f || ground.collider.GetComponentInParent<HealthSystem>() != null) return false;
            var capsule = _playerMovement.GetComponent<CharacterController>();
            float radius = capsule != null ? Mathf.Max(.05f, capsule.radius - capsule.skinWidth * .5f) : .3f;
            float height = crouched ? _playerMovement.crouchHeight : _playerMovement.standingHeight;
            foreach (var hit in Physics.OverlapCapsule(feet + Vector3.up * (radius + .10f),
                feet + Vector3.up * Mathf.Max(radius + .10f, height - radius), radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit != null && hit != capsule && hit != ground.collider &&
                    !hit.transform.IsChildOf(_playerMovement.transform)) return false;
            return true;
        }

        public bool TryStartClassicPractice(TrainingChallengeType challenge, int difficulty)
        {
            if (!CanUsePracticeTools) return false;
            if (ActiveMap == null || ActiveMap.mapId != "training")
                if (!TryChangePracticeMap("training")) return false;
            if (_trainingArena == null) _trainingArena = FindFirstObjectByType<TrainingArenaController>();
            if (_trainingArena == null) return false;
            _trainingArena.BeginTraining(challenge, difficulty);
            return _trainingArena.IsTrainingActive;
        }

        public void StopClassicPractice()
        {
            if (IsOfflinePractice) _trainingArena?.StopTraining();
        }

        // --- Retakes (post-plant practice scenario, offline only) ---
        // Runs inside training mode on the current map: IsTrainingMode makes BotAI
        // tick (its phase gate is bypassed) and CurrentRoundPhase stays Warmup, so
        // GameManager.Update/UpdateBombInteraction stay out of the way (_roundActive
        // is false). This partial owns the loop instead: PlantedBomb ticks on its
        // own, defuse is driven here via PlantedBomb.UpdateDefuse, and the HUD top
        // scoreboard is fed directly. No scene reload on retry.

        private RetakeSettings _retakeSettings = RetakeSettings.ForDifficulty(RetakeDifficulty.Normal);
        private bool _retakeActive;
        private bool _retakeFinished;
        private bool _retakeResolving;
        private bool _retakeDefusedByPlayer;
        private bool _retakeToastedElimination;
        private int _retakeAttempts;
        private int _retakeWins;
        private int _retakeSiteCursor = -1;
        private int _retakeRotation;
        private float _retakeHudTimer;
        private string _retakeSiteName = "";
        private Transform _retakeSite;
        private string _retakeResult = "";
        private string _retakeStatus = "RETAKE: F10 inicia o cenário (você + aliado CT vs T no bombsite, C4 plantada).";

        public RetakeSettings CurrentRetakeSettings => _retakeSettings;
        public bool RetakeInProgress => _retakeActive;
        public bool RetakeFinished => _retakeFinished;
        public bool RetakesLoaded => _retakeActive || _retakeFinished;
        public int RetakeAttempts => _retakeAttempts;
        public int RetakeWins => _retakeWins;
        public string RetakeSiteName => _retakeSiteName;
        public string RetakeStatusText => _retakeStatus;
        public string LastRetakeError { get; private set; } = "";

        public void SetRetakeDifficulty(RetakeDifficulty difficulty)
        {
            if (_retakeSettings.alliedBot)
            {
                string site = _retakeSettings.site;
                _retakeSettings = RetakeSettings.ForDifficulty(difficulty);
                _retakeSettings.site = site;
            }
            else _retakeSettings.difficulty = difficulty;
            RefreshRetakeStatus();
        }

        /// <summary>Menu hook: custom enemy count / bomb time (clamped by RetakeRules).</summary>
        public void SetRetakeSettings(RetakeSettings settings)
        {
            _retakeSettings = settings.Clamped();
            RefreshRetakeStatus();
        }

        public bool TryStartRetakes(RetakeDifficulty difficulty)
        {
            var settings = RetakeSettings.ForDifficulty(difficulty);
            settings.site = _retakeSettings.site;
            return TryStartRetakes(settings);
        }

        public bool RetryRetake() => TryStartRetakes(_retakeSettings);

        public bool TryStartRetakes(RetakeSettings requested)
        {
            LastRetakeError = "";
            if (!CanUsePracticeTools || ActiveMap == null || botPrefab == null ||
                _playerMovement == null || _playerHealth == null || _weaponController == null)
            {
                LastRetakeError = "Retake indisponível: abra o treino offline (sem rede) num mapa carregado.";
                return false;
            }

            var settings = requested.Clamped();
            if (!settings.alliedBot) _retakeRotation = settings.formation;
            _retakeSettings = settings;

            Transform siteA = bombSiteA != null ? bombSiteA : ActiveMap.bombSiteA;
            Transform siteB = bombSiteB != null ? bombSiteB : ActiveMap.bombSiteB;
            var siteNames = new List<string>(2);
            var siteTransforms = new List<Transform>(2);
            if (siteA != null) { siteNames.Add("A"); siteTransforms.Add(siteA); }
            if (siteB != null) { siteNames.Add("B"); siteTransforms.Add(siteB); }
            if (siteTransforms.Count == 0)
            {
                LastRetakeError = "Este mapa não tem bombsite (A/B). Troque de mapa com F9 e tente de novo.";
                return false;
            }

            int siteIndex = siteNames.IndexOf(settings.site);
            if (siteIndex < 0)
            {
                _retakeSiteCursor = _retakeSiteCursor < 0 ?
                    (siteTransforms.Count > 1 && UnityEngine.Random.value > .5f ? 1 : 0) :
                    (_retakeSiteCursor + 1) % siteTransforms.Count;
                siteIndex = _retakeSiteCursor;
            }
            else _retakeSiteCursor = siteIndex;
            Transform siteTransform = siteTransforms[siteIndex];
            if (!RetakeGroundPoint(siteTransform.position, out Vector3 bombPos, false))
                bombPos = siteTransform.position;
            _retakeSite = siteTransform;
            _retakeSiteName = siteNames[siteIndex];

            _trainingArena?.StopTraining();
            ClearPracticeUtilities();
            UnsubscribeRetakeBots();
            ClearRoundEntities();
            _retakeActive = _retakeFinished = _retakeResolving = false;
            _retakeDefusedByPlayer = _retakeToastedElimination = false;
            _retakeResult = "";
            _playerTeam = "CT";
            _roundActive = false;
            RoundNumber++; // BotTeamDirector resets its per-round knowledge on a new number.

            Transform ctAnchor = ActiveMap.ctSpawnPoint != null ? ActiveMap.ctSpawnPoint :
                playerSpawnPoint != null ? playerSpawnPoint : siteTransform;
            Vector3 toCt = ctAnchor.position - bombPos; toCt.y = 0f;
            if (toCt.sqrMagnitude < 9f) { toCt = siteTransform.forward; toCt.y = 0f; }
            if (toCt.sqrMagnitude < .01f) toCt = Vector3.back;
            toCt.Normalize();
            var lateral = new Vector3(-toCt.z, 0f, toCt.x);

            bool placed = false;
            Vector3 playerFeet = default;
            float[] distances = { 20f, 17f, 23f, 14f };
            float[] laterals = { 0f, 2.5f, -2.5f, 5f, -5f };
            for (int di = 0; di < distances.Length && !placed; di++)
            {
                float dist = distances[(di + _retakeRotation) % distances.Length];
                for (int li = 0; li < laterals.Length && !placed; li++)
                {
                    float lat = laterals[(li + _retakeRotation) % laterals.Length];
                    placed = TryPlaceRetakePlayer(bombPos + toCt * dist + lateral * lat, bombPos, out playerFeet);
                }
            }
            if (!placed)
                foreach (var candidate in RetakeWaypointsNear(bombPos + toCt * 18f, 8))
                    if (TryPlaceRetakePlayer(candidate.position, bombPos, out playerFeet)) { placed = true; break; }
            if (!placed)
            {
                LastRetakeError = "Spawn CT do retake bloqueado neste mapa. Troque de mapa (F9) ou tente de novo.";
                CleanupAfterFailedRetake();
                return false;
            }
            _weaponController.GiveWeapon(settings.alternateRifle ? WeaponId.AK47 : WeaponId.M4A4, true);
            Physics.SyncTransforms();

            if (settings.alliedBot && !TrySpawnRetakeAlly(playerFeet, toCt, lateral, siteTransform, settings))
            {
                LastRetakeError = "Sem posição válida para o bot aliado CT neste site. Troque de site/mapa (F9).";
                CleanupAfterFailedRetake();
                return false;
            }

            var posts = PickRetakePosts(bombPos, playerFeet, toCt, settings.enemyCount);
            if (posts.Count == 0 || (!settings.alliedBot && posts.Count != settings.enemyCount))
            {
                LastRetakeError = "Posições insuficientes. Mude o site ou a formação.";
                CleanupAfterFailedRetake();
                return false;
            }
            for (int i = 0; i < posts.Count; i++)
                SpawnRetakeBot("T_Bot_Retake" + (i + 1), posts[i], playerFeet, BotTeam.Terrorists, siteTransform, settings);

            _plantedBomb = PlantedBomb.Spawn(bombPos, _retakeSiteName, settings.bombSeconds, true);
            _plantedBomb.defuseDuration = settings.DefuseDuration; // cenário com kit = defuse curto
            _plantedBomb.OnDefused += RetakeBombDefused;
            _plantedBomb.OnExploded += RetakeBombExploded;

            _retakeActive = true;
            _retakeFinished = false;
            _retakeAttempts++;
            _retakeRotation++;
            _retakeHudTimer = 0f;
            _lastPlayerHealth = _playerHealth.maxHealth;
            RefreshRetakeStatus();
            _hud?.ShowRoundBanner($"RETAKE SITE {_retakeSiteName} — C4 PLANTADA ({settings.bombSeconds:0}s) · {RetakeRules.DifficultyLabel(settings.difficulty)}",
                new Color(1f, .45f, .25f));
            string kitNote = settings.hasKit ? " (kit)" : "";
            _hud?.ShowWarningToast($"C4 no {_retakeSiteName}: limpe o site e segure [E] para desarmar{kitNote}! F8 repete.",
                new Color(1f, .75f, .25f), 4.5f);
            return true;
        }

        public void StopRetakes()
        {
            if (!_retakeActive && !_retakeFinished && _retakeAttempts == 0) return;
            UnsubscribeRetakeBots();
            _retakeActive = _retakeFinished = _retakeResolving = false;
            ClearRoundEntities();
            _retakeAttempts = _retakeWins = 0;
            _retakeSiteCursor = -1;
            _retakeRotation = 0;
            _retakeSiteName = "";
            _retakeSite = null;
            _retakeResult = "";
            _retakeStatus = "RETAKE: F10 inicia o cenário (você + aliado CT vs T no bombsite, C4 plantada).";
        }

        public void TickRetakes()
        {
            if (!_retakeActive && !_retakeFinished) return;
            if (_retakeFinished)
            {
                _retakeHudTimer -= Time.deltaTime;
                if (_retakeHudTimer <= 0f)
                {
                    _retakeHudTimer = .25f;
                    _hud?.SetInteractionPrompt(
                        $"RETAKE {_retakeSiteName} ENCERRADO ({_retakeWins}/{_retakeAttempts}) — F8/F10 próximo · F9 painel");
                }
                return;
            }
            if (_retakeResolving) return;
            if (PracticePanelOpen) { FinishRetake(false, "Painel aberto — tentativa cancelada"); return; }
            if (_playerHealth != null && _playerHealth.IsDead) { FinishRetake(false, "Você foi eliminado"); return; }
            if (_plantedBomb == null) { FinishRetake(false, "C4 removida"); return; }
            if (_plantedBomb.IsFinished)
            {
                // Events normally finish first; this poll is a safety net.
                if (_plantedBomb.DefuseProgress >= 1f) FinishRetake(true, "C4 desarmada");
                else FinishRetake(false, "C4 explodiu");
                return;
            }

            int aliveT = CountAliveRetakeBots(BotTeam.Terrorists);
            if (aliveT == 0 && !_retakeToastedElimination)
            {
                _retakeToastedElimination = true;
                _hud?.ShowWarningToast("Todos os T eliminados — desarme a bomba!", new Color(1f, .75f, .22f), 4f);
            }

            bool holding = false;
            bool inRange = false;
            if (_playerMovement != null)
            {
                Vector3 feet = _playerMovement.transform.position;
                inRange = BombInteractionRules.InSite(feet, _plantedBomb.transform.position, BombInteractionRules.DefuseRadius) &&
                    _playerMovement.IsPhysicallyGrounded && ObjectiveLineOpen(feet, _plantedBomb.transform.position);
                if (inRange && Application.isFocused && CanUsePracticeTools)
                    holding = CrossPlatformInput.GetInteractHeld();
            }
            if (holding || _plantedBomb.IsDefusing)
            {
                // Token 0 (player) vs bot token: PlantedBomb ignores the non-owner hold,
                // so ownership is attributed only when the player's hold advanced progress.
                float before = _plantedBomb.DefuseProgress;
                _plantedBomb.UpdateDefuse(holding, holding ? Time.deltaTime : 0f);
                if (holding && _plantedBomb.IsDefusing && _plantedBomb.DefuseProgress > before) _retakeDefusedByPlayer = true;
                else if (!holding && _plantedBomb.IsDefusing) _retakeDefusedByPlayer = false;
            }
            // Same movement lock as the live defuse, without UpdateLocalObjective:
            // GameManager.Update would stop it every frame while _roundActive is false.
            if (_playerMovement != null) _playerMovement.SetObjectiveInteraction(inRange && holding);
            _hud?.SetDefuseProgress(_plantedBomb.IsDefusing, _plantedBomb.DefuseProgress);

            _retakeHudTimer -= Time.deltaTime;
            if (_retakeHudTimer <= 0f)
            {
                _retakeHudTimer = .12f;
                RefreshRetakeHud(holding, inRange, aliveT);
            }
        }

        private void FinishRetake(bool won, string reason)
        {
            if (!_retakeActive || _retakeFinished) return;
            _retakeActive = false;
            _retakeFinished = true;
            _retakeResolving = true;
            if (won) _retakeWins++;
            _retakeResult = reason;
            if (_plantedBomb != null)
            {
                _plantedBomb.OnDefused -= RetakeBombDefused;
                _plantedBomb.OnExploded -= RetakeBombExploded;
                if (!_plantedBomb.IsFinished)
                {
                    Destroy(_plantedBomb.gameObject);
                    _plantedBomb = null;
                }
            }
            _playerMovement?.SetObjectiveInteraction(false);
            _hud?.SetDefuseProgress(false, 0f);
            foreach (GameObject bot in _activeBots)
                if (bot != null && bot.TryGetComponent<BotAI>(out var ai)) ai.enabled = false;
            RefreshRetakeStatus();
            _hud?.ShowRoundBanner(won ?
                $"RETAKE VENCIDO — {reason} ({_retakeWins}/{_retakeAttempts})" :
                $"RETAKE PERDIDO — {reason} ({_retakeWins}/{_retakeAttempts})",
                won ? new Color(.35f, .95f, .55f) : new Color(1f, .45f, .35f));
            _hud?.ShowWarningToast("F8 / F10 = próximo retake · F7 = dificuldade · F9 = painel",
                new Color(.9f, .94f, 1f), 4f);
            _retakeHudTimer = 0f;
            _practiceTraining?.NotifyRetakeFinished(won, reason);
            _retakeResolving = false;
        }

        private void RetakeBombDefused()
        {
            if (!_retakeActive || _retakeFinished) return;
            FinishRetake(true, _retakeDefusedByPlayer ? "Você desarmou a C4" : "Aliado desarmou a C4");
        }

        private void RetakeBombExploded()
        {
            if (!_retakeActive || _retakeFinished || _retakeResolving) return;
            _retakeResolving = true;
            Vector3 blastPos = _plantedBomb != null ? _plantedBomb.transform.position : Vector3.zero;
            const float blastRadius = 32f;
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
            finally { _retakeResolving = false; }
            FinishRetake(false, "C4 explodiu");
        }

        private void RetakeHandleBotDied(HealthSystem botHealth, string attacker, string weapon, bool isHeadshot)
        {
            if (botHealth == null) return;
            botHealth.OnDied -= RetakeHandleBotDied;
            _aliveBots = Mathf.Max(0, _aliveBots - 1);
            _hud?.AddKillfeedEntry(attacker, weapon, isHeadshot, botHealth.gameObject.name);
            if (!_retakeActive || _retakeFinished || _retakeResolving) return;
            if (attacker == "Você")
            {
                _killsThisRound++;
                _playerKills++;
                AddMoney(killReward);
                _hud?.UpdateRoundKills(_killsThisRound);
            }
            if (botHealth.TryGetComponent<BotAI>(out var ai) && ai.Team == BotTeam.Terrorists &&
                CountAliveRetakeBots(BotTeam.Terrorists) == 0 && !_retakeToastedElimination)
            {
                _retakeToastedElimination = true;
                _hud?.ShowWarningToast("Todos os T eliminados — desarme a bomba!", new Color(1f, .75f, .22f), 4f);
            }
        }

        private bool TryPlaceRetakePlayer(Vector3 desired, Vector3 bombPos, out Vector3 feet)
        {
            feet = default;
            if (!RetakeGroundPoint(desired, out feet)) return false;
            Vector3 dir = bombPos - feet; dir.y = 0f;
            if (dir.sqrMagnitude < .01f) return false;
            dir.Normalize();
            float worldYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            var pose = new PracticePose
            {
                feet = ActiveMap.transform.InverseTransformPoint(feet),
                yaw = Mathf.DeltaAngle(ActiveMap.transform.eulerAngles.y, worldYaw)
            };
            if (!TryRestorePracticePose(pose)) return false;
            feet = _playerMovement.transform.position;
            return true;
        }

        private bool TrySpawnRetakeAlly(Vector3 playerFeet, Vector3 toCt, Vector3 lateral, Transform site, RetakeSettings settings)
        {
            var desireds = new[]
            {
                playerFeet + toCt * 2.5f + lateral * 3f,
                playerFeet + toCt * 3.5f - lateral * 3.5f,
                playerFeet + lateral * 4.5f,
                playerFeet - toCt * 2f + lateral * 2.5f,
                playerFeet + toCt * 5f
            };
            for (int k = 0; k < desireds.Length; k++)
            {
                Vector3 desired = desireds[(k + _retakeRotation) % desireds.Length];
                if (RetakeHorizontalDistance(desired, playerFeet) < 1.4f) continue;
                if (!RetakeGroundPoint(desired, out Vector3 feet)) continue;
                SpawnRetakeBot("CT_Bot_Retake", feet, _retakeSite != null ? _retakeSite.position : desired, BotTeam.CounterTerrorists, site, settings);
                return true;
            }
            foreach (var candidate in RetakeWaypointsNear(playerFeet + toCt * 3f, 8))
            {
                Vector3 desired = candidate.position;
                if (RetakeHorizontalDistance(desired, playerFeet) < 1.4f) continue;
                if (!RetakeGroundPoint(desired, out Vector3 feet)) continue;
                SpawnRetakeBot("CT_Bot_Retake", feet, _retakeSite != null ? _retakeSite.position : desired, BotTeam.CounterTerrorists, site, settings);
                return true;
            }
            return false;
        }

        private GameObject SpawnRetakeBot(string botName, Vector3 feet, Vector3 lookTarget, BotTeam team, Transform site, RetakeSettings settings)
        {
            Vector3 dir = lookTarget - feet; dir.y = 0f;
            Quaternion facing = dir.sqrMagnitude > .01f ? Quaternion.LookRotation(dir.normalized) : Quaternion.identity;
            GameObject botObj = Instantiate(botPrefab, feet, facing);
            _activeBots.Add(botObj);
            _aliveBots++;
            BotAI ai = botObj.GetComponent<BotAI>();
            if (ai != null)
            {
                ai.aimInaccuracyDeg = settings.BotInaccuracyDeg;
                ai.fireInterval = settings.BotFireInterval;
                ai.isBombCarrier = false;
                ai.Initialize(botName, waypoints, _playerMovement != null ? _playerMovement.transform : null,
                    false, team, BotTeam.CounterTerrorists);
                ai.SetDefusePlan(site, false); // post-plant hold post / retake destination near the site
            }
            HealthSystem botHealth = botObj.GetComponent<HealthSystem>();
            if (botHealth != null)
            {
                botHealth.ResetHealth(0f);
                botHealth.OnDied += RetakeHandleBotDied;
            }
            botObj.name = botName;
            return botObj;
        }

        private List<Vector3> PickRetakePosts(Vector3 bombPos, Vector3 playerFeet, Vector3 toCt, int count)
        {
            var chosen = new List<Vector3>(count);
            var authored = new List<Vector3>();
            var authoredOffRoute = new List<Vector3>();
            if (waypoints != null)
            {
                for (int i = 0; i < waypoints.Length; i++)
                {
                    Transform w = waypoints[i];
                    if (w == null || !PracticeSessionRules.Finite(w.position)) continue;
                    float dist = RetakeHorizontalDistance(w.position, bombPos);
                    if (dist < 3.5f || dist > 13f || Mathf.Abs(w.position.y - bombPos.y) > 2.2f) continue;
                    if (RetakeHorizontalDistance(w.position, playerFeet) < 9f) continue;
                    if (!RetakeGroundPoint(w.position, out Vector3 feet)) continue;
                    if (Vector3.Distance(feet, w.position) > 2.5f) continue;
                    // Post-plant cover sits behind/beside the bomb relative to the CT
                    // approach, not in the corridor the retakers spawn into.
                    Vector3 fromBomb = feet - bombPos; fromBomb.y = 0f;
                    bool offRoute = fromBomb.sqrMagnitude > .01f &&
                        Vector3.Dot(fromBomb.normalized, toCt) <= .35f;
                    (offRoute ? authoredOffRoute : authored).Add(feet);
                }
            }
            authored.Sort((a, b) => Mathf.Atan2(a.z - bombPos.z, a.x - bombPos.x)
                .CompareTo(Mathf.Atan2(b.z - bombPos.z, b.x - bombPos.x)));
            authoredOffRoute.Sort((a, b) => Mathf.Atan2(a.z - bombPos.z, a.x - bombPos.x)
                .CompareTo(Mathf.Atan2(b.z - bombPos.z, b.x - bombPos.x)));
            int start = authoredOffRoute.Count > 0 ? _retakeRotation % authoredOffRoute.Count : 0;
            for (int k = 0; k < authoredOffRoute.Count && chosen.Count < count; k++)
            {
                Vector3 p = authoredOffRoute[(start + k) % authoredOffRoute.Count];
                if (!RetakeTooClose(p, chosen, 3f)) chosen.Add(p);
            }
            for (int k = 0; k < authored.Count && chosen.Count < count; k++)
            {
                Vector3 p = authored[k];
                if (!RetakeTooClose(p, chosen, 3f)) chosen.Add(p);
            }

            float[] radii = { 5f, 7f, 9f, 6f, 11f, 8f, 12f, 4.5f };
            float ctAngle = Mathf.Atan2(toCt.x, toCt.z);
            float[] behindCtOffsets = { 180f, 120f, 240f, 90f, 270f, 150f, 210f, 60f, 300f, 30f, 330f, 0f };
            for (int k = 0; k < behindCtOffsets.Length && chosen.Count < count; k++)
            {
                float ang = ctAngle + behindCtOffsets[(_retakeRotation + k) % behindCtOffsets.Length] * Mathf.Deg2Rad;
                float r = radii[k % radii.Length];
                var desired = new Vector3(bombPos.x + Mathf.Sin(ang) * r, bombPos.y, bombPos.z + Mathf.Cos(ang) * r);
                if (RetakeHorizontalDistance(desired, playerFeet) < 8f) continue;
                if (!RetakeGroundPoint(desired, out Vector3 feet)) continue;
                if (!RetakeTooClose(feet, chosen, 3f)) chosen.Add(feet);
            }

            // Relaxed last pass: nearer CT spawn / tighter spacing still beats no scenario.
            for (int k = 0; k < authored.Count && chosen.Count < count; k++)
            {
                Vector3 p = authored[k];
                if (RetakeHorizontalDistance(p, playerFeet) >= 5f && !RetakeTooClose(p, chosen, 2.5f)) chosen.Add(p);
            }
            for (int k = 0; k < 32 && chosen.Count < count; k++)
            {
                float ang = (_retakeRotation * 71f + k * 15f) * Mathf.Deg2Rad;
                float r = radii[(k + 3) % radii.Length];
                var desired = new Vector3(bombPos.x + Mathf.Sin(ang) * r, bombPos.y, bombPos.z + Mathf.Cos(ang) * r);
                if (RetakeHorizontalDistance(desired, playerFeet) < 4f) continue;
                if (!RetakeGroundPoint(desired, out Vector3 feet)) continue;
                if (RetakeHorizontalDistance(feet, bombPos) < 3f) continue;
                if (!RetakeTooClose(feet, chosen, 2.5f)) chosen.Add(feet);
            }
            return chosen;
        }

        private List<Transform> RetakeWaypointsNear(Vector3 center, int max)
        {
            var result = new List<Transform>();
            if (waypoints == null) return result;
            var sorted = new List<Transform>(waypoints);
            sorted.Sort((a, b) =>
            {
                float da = a == null ? float.PositiveInfinity : (a.position - center).sqrMagnitude;
                float db = b == null ? float.PositiveInfinity : (b.position - center).sqrMagnitude;
                return da.CompareTo(db);
            });
            for (int i = 0; i < sorted.Count && result.Count < max; i++)
                if (sorted[i] != null) result.Add(sorted[i]);
            return result;
        }

        private bool RetakeGroundPoint(Vector3 desired, out Vector3 feet, bool capsule = true)
        {
            feet = default;
            if (!PracticeSessionRules.Bounded(desired) || ActiveMap == null) return false;
            if (!ActiveMap.RadarWorldBounds.Contains(new Vector2(desired.x, desired.z))) return false;
            if (!Physics.Raycast(desired + Vector3.up * 2.5f, Vector3.down, out var ground, 5f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            if (ground.normal.y < .55f) return false;
            float dy = desired.y - ground.point.y;
            if (dy > 1.8f || dy < -1.2f) return false; // other deck / hole, never snap through floors
            feet = ground.point;
            return !capsule || RetakeCapsuleClear(feet);
        }

        private bool RetakeCapsuleClear(Vector3 feet)
        {
            foreach (var hit in Physics.OverlapCapsule(feet + Vector3.up * .42f, feet + Vector3.up * 1.38f,
                .32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit == null) continue;
                if (_playerMovement != null && hit.transform.IsChildOf(_playerMovement.transform)) continue;
                return false;
            }
            return true;
        }

        private static float RetakeHorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static bool RetakeTooClose(Vector3 p, List<Vector3> chosen, float minDistance)
        {
            for (int i = 0; i < chosen.Count; i++)
                if (RetakeHorizontalDistance(p, chosen[i]) < minDistance) return true;
            return false;
        }

        private int CountAliveRetakeBots(BotTeam team)
        {
            int alive = 0;
            for (int i = 0; i < _activeBots.Count; i++)
            {
                GameObject bot = _activeBots[i];
                if (bot == null) continue;
                BotAI ai = bot.GetComponent<BotAI>();
                HealthSystem h = bot.GetComponent<HealthSystem>();
                if (ai != null && ai.Team == team && h != null && !h.IsDead) alive++;
            }
            return alive;
        }

        private void RefreshRetakeHud(bool holding, bool inRange, int aliveT)
        {
            int aliveCt = (_playerHealth != null && !_playerHealth.IsDead ? 1 : 0) + CountAliveRetakeBots(BotTeam.CounterTerrorists);
            float remaining = _plantedBomb != null ? _plantedBomb.TimeRemaining : 0f;
            string kitSuffix = _retakeSettings.hasKit ? " · kit" : "";
            _hud?.SetInteractionPrompt(inRange ?
                holding ? $"DESARMANDO C4 {remaining:0.0}s — kit {_retakeSettings.DefuseDuration:0.0}s" :
                $"SEGURE [E] PARA DESARMAR · C4 {remaining:0.0}s{kitSuffix}" :
                $"RETAKE {_retakeSiteName} · C4 {remaining:0.0}s · CT {aliveCt}×T {aliveT} · F8 retry · F9 painel");
            _hud?.UpdateTopScoreboard(RoundNumber, remaining, _retakeWins, _retakeAttempts - _retakeWins,
                aliveCt, aliveT, _plantedBomb != null);
            RefreshRetakeStatus(aliveCt, aliveT);
        }

        private void RefreshRetakeStatus(int aliveCt = -1, int aliveT = -1)
        {
            if (aliveCt < 0)
                aliveCt = (_playerHealth != null && !_playerHealth.IsDead ? 1 : 0) + CountAliveRetakeBots(BotTeam.CounterTerrorists);
            if (aliveT < 0) aliveT = CountAliveRetakeBots(BotTeam.Terrorists);
            float remaining = _plantedBomb != null ? _plantedBomb.TimeRemaining : 0f;
            string score = $"tentativas {_retakeAttempts} · vitórias {_retakeWins}";
            string kitLabel = _retakeSettings.hasKit ? _retakeSettings.DefuseDuration.ToString("0.0") + "s" : "não";
            _retakeStatus = _retakeFinished ?
                $"RETAKE {_retakeSiteName} encerrado: {_retakeResult} · {score} · F8/F10 repetir." :
                $"RETAKE {_retakeSiteName} {(_retakeSettings.alliedBot ? 2 : 1)}v{_retakeSettings.enemyCount} · {RetakeRules.DifficultyLabel(_retakeSettings.difficulty)} · " +
                $"C4 {remaining:0.0}s · CT vivos {aliveCt} × T vivos {aliveT} · {score} · " +
                $"kit {kitLabel} · F8/F10 retry · F7 dificuldade.";
        }

        private void UnsubscribeRetakeBots()
        {
            for (int i = 0; i < _activeBots.Count; i++)
            {
                GameObject bot = _activeBots[i];
                if (bot != null && bot.TryGetComponent<HealthSystem>(out var h)) h.OnDied -= RetakeHandleBotDied;
            }
        }

        private void CleanupAfterFailedRetake()
        {
            UnsubscribeRetakeBots();
            _retakeActive = _retakeFinished = _retakeResolving = false;
            ClearRoundEntities();
            _retakeStatus = string.IsNullOrEmpty(LastRetakeError) ? _retakeStatus : "RETAKE: " + LastRetakeError;
        }
    }
}
