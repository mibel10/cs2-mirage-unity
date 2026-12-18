using System;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.UI;
using CS2Prototype.Player;

namespace CS2Prototype.Core
{
    public enum TrainingChallengeType
    {
        Reflex30s = 0,
        PrecisionSmall = 1,
        MovementCourse = 2
    }

    /// <summary>
    /// Interactive Competitive Training Arena: reflex targets, precision drills, timed movement course,
    /// configurable difficulty, live accuracy/reaction stats, persistent personal bests, and instant restart.
    /// </summary>
    public class TrainingArenaController : MonoBehaviour
    {
        public static TrainingArenaController Instance { get; private set; }

        public Transform targetZoneCenter;
        public Transform[] movementCheckpoints;

        public bool IsTrainingActive { get; private set; }
        public TrainingChallengeType ActiveChallenge { get; private set; } = TrainingChallengeType.Reflex30s;
        public int Difficulty { get; private set; } = 1; // 0=Fácil, 1=Normal, 2=Pro
        public int Score { get; private set; }
        public int TargetsHit { get; private set; }
        public float TimeRemaining { get; private set; }
        public float AverageReactionMs { get; private set; }

        private GameObject _activeTargetObj;
        private HealthSystem _activeTargetHealth;
        private Material _reflexMat;
        private Material _precisionMat;
        private double _targetSpawnTime;
        private float _totalReactionMs;
        private int _checkpointIndex;
        private int _tutorialStep;
        private HUDController _hud;
        private ProceduralAudio _audio;
        private Transform _playerTransform;
        private PlayerMovement _playerMovement;
        private GameManager _gameManager;
        private TrainingLadder _ladder;
        private double _challengeClock;
        private bool _challengeFinished;

        private static readonly string[] TutorialSteps =
        {
            "TUTORIAL [1/4]: Ande em silêncio com SHIFT. A torre com escada fica no fundo à direita.",
            "TUTORIAL [2/4]: Solte o movimento (counter-strafe) e atire no alvo brilhante à frente!",
            "TUTORIAL [3/4]: Pressione [B] para testar armas (AK-47, M4A4, Scout, AWP).",
            "TUTORIAL [4/4]: Pressione [F6] Trocar Desafio  |  [F7] Dificuldade  |  [F8] Reiniciar!"
        };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _hud = FindFirstObjectByType<HUDController>();
            _audio = FindFirstObjectByType<ProceduralAudio>();
        }

        public void BeginTraining(TrainingChallengeType challenge = TrainingChallengeType.Reflex30s, int difficulty = 1)
        {
            if (_gameManager == null) _gameManager = FindFirstObjectByType<GameManager>();
            if (_gameManager == null || !_gameManager.CanUsePracticeTools || _gameManager.ActiveMap == null ||
                _gameManager.ActiveMap.mapId != "training" || (int)challenge < 0 || (int)challenge > 2 ||
                !_gameManager.TryResetPracticePlayer()) return;
            ActiveChallenge = challenge;
            Difficulty = Mathf.Clamp(difficulty, 0, 2);
            IsTrainingActive = true;
            _challengeFinished = false;
            Score = 0;
            TargetsHit = 0;
            _totalReactionMs = 0f;
            AverageReactionMs = 0f;
            TimeRemaining = 30f;
            _checkpointIndex = 0;
            _tutorialStep = 0;
            _challengeClock = 0;

            GameObject p = GameObject.FindWithTag("Player");
            if (p != null) _playerTransform = p.transform;
            _playerMovement = p != null ? p.GetComponent<PlayerMovement>() : null;
            if (_gameManager == null) _gameManager = FindFirstObjectByType<GameManager>();
            EnablePracticeLadder();

            ClearTarget();
            if (ActiveChallenge != TrainingChallengeType.MovementCourse)
            {
                SpawnNextTarget();
            }

            string diffName = Difficulty == 0 ? "FÁCIL" : (Difficulty == 1 ? "NORMAL" : "PRO");
            _hud?.ShowRoundBanner($"ARENA DE TREINO — {ActiveChallenge} ({diffName})", new Color(0.25f, 0.85f, 1f));
            _hud?.ShowWarningToast(TutorialSteps[0], new Color(0.95f, 0.78f, 0.24f), 4.5f);
        }

        public void StopTraining()
        {
            IsTrainingActive = false;
            _challengeFinished = false;
            _playerMovement?.SetTrainingLadder(null, null);
            ClearTarget();
            _hud?.SetInteractionPrompt("");
        }

        public void EnablePracticeLadder()
        {
            if (_gameManager == null) _gameManager = FindFirstObjectByType<GameManager>();
            if (_gameManager == null || !_gameManager.IsOfflinePractice || _gameManager.ActiveMap == null ||
                _gameManager.ActiveMap.mapId != "training" || !isActiveAndEnabled) return;
            if (_playerMovement == null) _playerMovement = FindFirstObjectByType<PlayerMovement>();
            if (_ladder == null) _ladder = TrainingLadder.Build(transform);
            _playerMovement?.SetTrainingLadder(_ladder, _gameManager);
        }

        private void Update()
        {
            if (!IsTrainingActive)
            {
                // Concluído: F8 reinicia (promessa do banner). BeginTraining limpa
                // _challengeFinished, então o ramo inativo de PracticeTrainingController
                // não processa o mesmo F8 uma segunda vez no mesmo estado.
                if (_challengeFinished && _gameManager != null && _gameManager.CanSamplePractice &&
                    Input.GetKeyDown(KeyCode.F8))
                    BeginTraining(ActiveChallenge, Difficulty);
                return;
            }
            if (_gameManager == null || !_gameManager.IsOfflinePractice) { StopTraining(); return; }
            // Update still runs at timeScale zero; modal UI must not reset a challenge.
            if (!_gameManager.CanSamplePractice) return;

            // Quick challenge hotkeys inside Training Arena
            if (Input.GetKeyDown(KeyCode.F6))
            {
                BeginTraining((TrainingChallengeType)(((int)ActiveChallenge + 1) % 3), Difficulty);
                return;
            }
            if (Input.GetKeyDown(KeyCode.F7))
            {
                BeginTraining(ActiveChallenge, (Difficulty + 1) % 3);
                return;
            }
            if (Input.GetKeyDown(KeyCode.F8))
            {
                BeginTraining(ActiveChallenge, Difficulty);
                return;
            }

            if (TimeRemaining > 0f)
            {
                if (_activeTargetHealth != null && _activeTargetHealth.IsDead) SpawnNextTarget();
                if (_playerMovement != null && _playerMovement.TryGetComponent<HealthSystem>(out var vitality) && vitality.IsDead) return;
                _challengeClock += Time.deltaTime;
                TimeRemaining = Mathf.Max(0f, TimeRemaining - Time.deltaTime);

                if (ActiveChallenge == TrainingChallengeType.MovementCourse)
                {
                    UpdateMovementCourse();
                }
                else if (_activeTargetObj != null && Difficulty == 2)
                {
                    // Pro difficulty: targets strafe smoothly!
                    _activeTargetObj.transform.position += Vector3.right * (Mathf.Sin(Time.time * 3.2f) * 3.5f * Time.deltaTime);
                }

                int best = GetPersonalBest(ActiveChallenge, Difficulty);
                _hud?.SetInteractionPrompt(_playerMovement?.TrainingLadderHint ??
                    $"TREINO: {Score} pts (Recorde: {best})  |  Tempo: {TimeRemaining:0.0}s  |  Até acerto: {AverageReactionMs:0}ms  |  [F6] Modo [F7] Dif [F8] Reiniciar [F9] Treinos");

                if (TimeRemaining <= 0f)
                {
                    FinishChallenge();
                }
            }
        }

        private void UpdateMovementCourse()
        {
            if (movementCheckpoints == null || movementCheckpoints.Length == 0 || _playerTransform == null) return;
            Transform cp = movementCheckpoints[_checkpointIndex % movementCheckpoints.Length];
            if (cp == null) return;

            if (Vector3.Distance(_playerTransform.position, cp.position) <= 2.4f)
            {
                Score += 100;
                TargetsHit++;
                int reached = _checkpointIndex + 1;
                _checkpointIndex = reached % movementCheckpoints.Length;
                _audio?.PlaySound(SoundType.KillChime, 0.8f);
                _hud?.ShowWarningToast($"CHECKPOINT {reached}/{movementCheckpoints.Length}! +100 pts", new Color(0.35f, 0.95f, 0.55f), 1.8f);
            }
        }

        private void SpawnNextTarget()
        {
            ClearTarget();
            Vector3 center = targetZoneCenter != null ? targetZoneCenter.position : new Vector3(0f, 1.8f, 12f);

            float spreadX = Difficulty == 0 ? 5.5f : (Difficulty == 1 ? 8.5f : 11.5f);
            float spreadY = Difficulty == 0 ? 1.0f : 2.2f;
            float spreadZ = Difficulty == 0 ? 2.0f : 5.0f;

            Vector3 pos = center + new Vector3(
                UnityEngine.Random.Range(-spreadX, spreadX),
                UnityEngine.Random.Range(0.2f, spreadY),
                UnityEngine.Random.Range(-spreadZ, spreadZ));

            float scale = ActiveChallenge == TrainingChallengeType.PrecisionSmall
                ? (Difficulty == 2 ? 0.34f : 0.44f)
                : (Difficulty == 0 ? 0.82f : (Difficulty == 1 ? 0.64f : 0.50f));

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "TrainingTarget";
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;

            if (ActiveChallenge == TrainingChallengeType.PrecisionSmall)
            {
                if (_precisionMat == null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    _precisionMat = new Material(shader) { color = new Color(0.95f, 0.32f, 0.16f) };
                }
                go.GetComponent<Renderer>().sharedMaterial = _precisionMat;
            }
            else
            {
                if (_reflexMat == null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    _reflexMat = new Material(shader) { color = new Color(0.18f, 0.88f, 0.96f) };
                }
                go.GetComponent<Renderer>().sharedMaterial = _reflexMat;
            }

            HealthSystem hs = go.AddComponent<HealthSystem>();
            hs.maxHealth = 1f;
            hs.ResetHealth(0f);
            hs.OnDied += HandleTargetHit;

            Hitbox hb = go.AddComponent<Hitbox>();
            hb.targetHealth = hs;
            hb.isHead = true;
            hb.damageMultiplier = 4f;

            _activeTargetObj = go;
            _activeTargetHealth = hs;
            _targetSpawnTime = _challengeClock;
        }

        private void HandleTargetHit(HealthSystem hs, string attacker, string weapon, bool isHeadshot)
        {
            if (!IsTrainingActive || _gameManager == null || !_gameManager.CanSamplePractice || TimeRemaining <= 0f) return;

            float reactionMs = PracticeSessionRules.ObservedMilliseconds(_targetSpawnTime, _challengeClock);
            TargetsHit++;
            _totalReactionMs += reactionMs;
            AverageReactionMs = _totalReactionMs / TargetsHit;
            Score += ActiveChallenge == TrainingChallengeType.PrecisionSmall ? 150 : 100;

            _audio?.PlaySound(SoundType.KillChime, 0.75f);

            if (_tutorialStep < TutorialSteps.Length - 1)
            {
                _tutorialStep++;
                _hud?.ShowWarningToast(TutorialSteps[_tutorialStep], new Color(0.95f, 0.78f, 0.24f), 3.5f);
            }

            if (TimeRemaining > 0f)
            {
                SpawnNextTarget();
            }
        }

        private void FinishChallenge()
        {
            ClearTarget();
            IsTrainingActive = false;
            _challengeFinished = true;
            _hud?.SetInteractionPrompt("");
            int prevBest = GetPersonalBest(ActiveChallenge, Difficulty);
            bool newRecord = Score > prevBest;
            if (newRecord)
            {
                PlayerPrefs.SetInt(BestKey(ActiveChallenge, Difficulty), Score);
                PlayerPrefs.Save();
            }

            string detail = ActiveChallenge == TrainingChallengeType.MovementCourse ? $"{TargetsHit} checkpoints" :
                $"{TargetsHit} alvos • até acerto {AverageReactionMs:0}ms";
            string msg = newRecord
                ? $"NOVO RECORDE! {Score} PTS ({detail}) — [F8] TENTAR DE NOVO"
                : $"DESAFIO CONCLUÍDO: {Score} PTS (Recorde: {prevBest}) — [F8] REINICIAR";
            _hud?.ShowRoundBanner(msg, newRecord ? new Color(0.35f, 0.95f, 0.55f) : new Color(0.95f, 0.75f, 0.25f));
            _audio?.PlaySound(SoundType.BuySuccess, 0.9f);
        }

        private void ClearTarget()
        {
            if (_activeTargetHealth != null) _activeTargetHealth.OnDied -= HandleTargetHit;
            if (_activeTargetObj != null) Destroy(_activeTargetObj);
            _activeTargetObj = null;
            _activeTargetHealth = null;
        }

        private void OnDestroy()
        {
            ClearTarget();
            if (_reflexMat != null) Destroy(_reflexMat);
            if (_precisionMat != null) Destroy(_precisionMat);
            if (Instance == this) Instance = null;
        }

        private void OnDisable() => StopTraining();

        public static int GetPersonalBest(TrainingChallengeType challenge, int difficulty)
        {
            return PlayerPrefs.GetInt(BestKey(challenge, difficulty), 0);
        }

        private static string BestKey(TrainingChallengeType challenge, int difficulty)
        {
            return $"CS2_TrainBest_{(int)challenge}_{difficulty}";
        }
    }
}
