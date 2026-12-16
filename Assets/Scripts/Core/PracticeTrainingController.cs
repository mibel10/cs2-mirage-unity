using System;
using CS2Prototype.Combat;
using CS2Prototype.Player;
using CS2Prototype.UI;
using UnityEngine;

namespace CS2Prototype.Core
{
    public enum PracticeTrainingWorkspace { Classic, Utilities, Movement, Retakes, Spray }

    /// <summary>Installed by GameManager. Owns only practice UI/input and the two offline training observers.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class PracticeTrainingController : MonoBehaviour
    {
        private GameManager game;
        private PlayerMovement pawn;
        private HealthSystem health;
        private PracticeTrainingPanel panel;
        private bool entered;
        private Action pendingWorldAction;
        private int pendingFrame;
        public bool PanelOpen { get; private set; }
        public PracticeTrainingWorkspace Workspace { get; private set; }
        public UtilityTrainingController Utilities { get; private set; }
        public MovementTrainingController Movement { get; private set; }
        public GameManager Game => game;
        public bool ActionsAllowed => entered && game != null && game.CanUsePracticeTools;
        internal bool CanRecordSpray => entered && !PanelOpen && Workspace == PracticeTrainingWorkspace.Spray &&
            game != null && game.CanSamplePractice && health != null && !health.IsDead;
        internal void ShowSprayStatus(string status) => Notice = status;

        public void StartSprayAttempt()
        {
            if (!ActionsAllowed || Workspace != PracticeTrainingWorkspace.Spray) return;
            RunInWorld(() =>
            {
                if (health != null && health.IsDead && !game.TryResetPracticePlayer())
                { Notice = "Spawn bloqueado; escolha outro mapa."; return; }
                PracticeSprayObserver.Begin(this, Time.timeAsDouble);
                Notice = "Use a mesma arma durante 10 disparos. F8 reinicia a tentativa.";
            });
        }

        public string Notice { get; private set; } = "F9 abre os controles. F8 reinicia a tentativa. F10 inicia o Retake (pós-plant).";

        public void Bind(GameManager owner, PlayerMovement player, HealthSystem vitality, GrenadeThrowController thrower)
        {
            game = owner; pawn = player; health = vitality;
            Utilities = GetComponent<UtilityTrainingController>() ?? gameObject.AddComponent<UtilityTrainingController>();
            Movement = GetComponent<MovementTrainingController>() ?? gameObject.AddComponent<MovementTrainingController>();
            Utilities.Bind(owner, player, thrower);
            Movement.Bind(owner, player);
        }

        public void Enter()
        {
            if (game == null || !game.IsOfflinePractice) return;
            PracticeSprayObserver.Stop(this, clearHistory: true);
            Utilities?.ResetComparison();
            entered = true; PanelOpen = false; Workspace = PracticeTrainingWorkspace.Classic;
            pendingWorldAction = null;
            Utilities.Activate(false); Movement.Activate(false); Movement.MapChanged();
            if (panel == null)
            {
                var node = new GameObject("Practice / runtime interface", typeof(RectTransform));
                node.transform.SetParent(transform, false);
                panel = node.AddComponent<PracticeTrainingPanel>();
                panel.Bind(this);
            }
            panel.Show(true, false);
            Notice = "F9 / TREINOS: utilitários, movimento, retake pós-plant (F10) e seleção de mapas (somente offline).";
        }

        public void Exit()
        {
            PracticeSprayObserver.Stop(this, clearHistory: true);
            Utilities?.ResetComparison();
            bool ownedInput = entered && PanelOpen;
            entered = false; PanelOpen = false; pendingWorldAction = null;
            if (game != null) game.StopRetakes();
            panel?.Show(false, false);
            Utilities?.Activate(false); Movement?.Activate(false);
            if (ownedInput && game != null && game.IsOfflinePractice) game.SetPracticeInputBlocked(false);
        }

        public void SetPanelOpen(bool open)
        {
            if (!ActionsAllowed || PanelOpen == open) return;
            PanelOpen = open;
            if (open)
            {
                pendingWorldAction = null;
                PracticeSprayObserver.Stop(this);
                Movement.Cancel("Painel aberto");
            }
            game.SetPracticeInputBlocked(open);
            panel?.Show(true, open);
        }

        // Pointer-up must not become a shot. World actions run once after the release/rearm window.
        public void RunInWorld(Action action)
        {
            if (!ActionsAllowed || action == null) return;
            if (PanelOpen) SetPanelOpen(false);
            pendingWorldAction = action;
            pendingFrame = Time.frameCount + 2;
        }

        public void ChooseWorkspace(PracticeTrainingWorkspace workspace)
        {
            if (!ActionsAllowed || (int)workspace < 0 || workspace > PracticeTrainingWorkspace.Spray) return;
            pendingWorldAction = null;
            PracticeSprayObserver.Stop(this);
            game.StopClassicPractice();
            game.ClearPracticeUtilities();
            if (Workspace == PracticeTrainingWorkspace.Retakes && workspace != Workspace) game.StopRetakes();
            Workspace = workspace;
            Utilities.Activate(workspace == PracticeTrainingWorkspace.Utilities);
            Movement.Activate(workspace == PracticeTrainingWorkspace.Movement);
            game.ClassicPractice?.EnablePracticeLadder();
            if (workspace == PracticeTrainingWorkspace.Classic)
            {
                RunInWorld(() => game.TryStartClassicPractice(TrainingChallengeType.Reflex30s, 1));
                Notice = "Desafios originais: F6 modo, F7 dificuldade, F8 reinício; escada preservada.";
            }
            else if (workspace == PracticeTrainingWorkspace.Retakes)
            {
                if (!PanelOpen) RunInWorld(TryStartRetakeNow);
                Notice = "RETAKE pós-plant: você + aliado CT vs T no bombsite, C4 plantada. F7 dificuldade, F8/F10 retry instantâneo.";
            }
            else if (workspace == PracticeTrainingWorkspace.Spray)
                Notice = "Inicie o treino e compare duas sequências de 10 disparos com a mesma arma.";
            else Notice = workspace == PracticeTrainingWorkspace.Utilities
                ? "Aponte no mundo e marque um alvo. O traço azul vem do projétil real; o dourado é um registro salvo."
                : "Marque os pontos nas suas posições reais. Abra o painel para escolher exercício; INICIAR fecha o painel.";
        }

        public void CycleMap(int direction)
        {
            if (!ActionsAllowed || game.maps == null || game.maps.Length == 0) return;
            int current = Array.IndexOf(game.maps, game.ActiveMap);
            for (int step = 1; step <= game.maps.Length; step++)
            {
                int index = (current + (direction < 0 ? -step : step) + game.maps.Length * 2) % game.maps.Length;
                var next = game.maps[index];
                if (next == null) continue;
                if (!game.TryChangePracticeMap(next.mapId)) Notice = "Não foi possível recuperar o spawn do mapa; escolha outro mapa ou reinicie.";
                else Notice = "Mapa de prática: " + next.displayName + ". Pontos do exercício anterior foram limpos.";
                return;
            }
        }

        public void BeforeMapChange()
        {
            if (game == null || !game.IsOfflinePractice) return;
            pendingWorldAction = null;
            game.StopRetakes();
            PracticeSprayObserver.Stop(this, clearHistory: true);
            Utilities?.ResetComparison();
            Utilities?.ClearObservation(); Movement?.MapChanged();
        }

        public void MapChanged()
        {
            if (game == null || !game.IsOfflinePractice) return;
            game.ClassicPractice?.EnablePracticeLadder();
            if (Workspace == PracticeTrainingWorkspace.Retakes)
                Notice = "Mapa trocado: F8/F10 inicia o retake neste mapa.";
        }

        public void Restart()
        {
            if (!ActionsAllowed) return;
            if (PanelOpen) { RunInWorld(Restart); return; }
            if (Workspace == PracticeTrainingWorkspace.Classic)
            {
                var arena = game.ClassicPractice;
                game.TryStartClassicPractice(arena != null ? arena.ActiveChallenge : TrainingChallengeType.Reflex30s,
                    arena != null ? arena.Difficulty : 1);
            }
            else if (Workspace == PracticeTrainingWorkspace.Retakes) RetryRetake();
            else if (Workspace == PracticeTrainingWorkspace.Spray) StartSprayAttempt();
            else if (Workspace == PracticeTrainingWorkspace.Movement && Movement.HasStart) Movement.Restart();
            else
            {
                Utilities.ClearObservation();
                if (!game.TryResetPracticePlayer()) Notice = "Spawn bloqueado; escolha outro mapa para recuperar.";
            }
        }

        public void StartMovementAttempt()
        {
            if (!ActionsAllowed || Workspace != PracticeTrainingWorkspace.Movement) return;
            RunInWorld(() => Movement.Restart());
        }

        public void StartClassic(TrainingChallengeType challenge, int difficulty)
        {
            if (!ActionsAllowed || Workspace != PracticeTrainingWorkspace.Classic) return;
            RunInWorld(() => game.TryStartClassicPractice(challenge, difficulty));
        }

        /// <summary>Entry hook for other UI: enters offline practice (if needed) and starts a retake on the current map.</summary>
        public void BeginRetakes(RetakeDifficulty? difficulty = null)
        {
            if (game == null || !game.IsOfflinePractice) return;
            if (difficulty.HasValue) game.SetRetakeDifficulty(difficulty.Value);
            if (!entered) Enter();
            if (Workspace != PracticeTrainingWorkspace.Retakes) ChooseWorkspace(PracticeTrainingWorkspace.Retakes);
            else RetryRetake();
        }

        public void RetryRetake()
        {
            if (!ActionsAllowed || Workspace != PracticeTrainingWorkspace.Retakes) return;
            RunInWorld(TryStartRetakeNow);
        }

        public void CycleRetakeDifficulty()
        {
            if (!ActionsAllowed || Workspace != PracticeTrainingWorkspace.Retakes) return;
            game.SetRetakeDifficulty(RetakeRules.NextDifficulty(game.CurrentRetakeSettings.difficulty));
            var settings = game.CurrentRetakeSettings;
            Notice = $"RETAKE: {RetakeRules.DifficultyLabel(settings.difficulty)} — {settings.enemyCount} T, C4 {settings.bombSeconds:0}s. Reiniciando...";
            RetryRetake();
        }

        public void StopRetakes()
        {
            if (game != null) game.StopRetakes();
            if (Workspace == PracticeTrainingWorkspace.Retakes)
                Notice = "RETAKE encerrado. F10 para jogar de novo.";
        }

        private void TryStartRetakeNow()
        {
            if (game == null) return;
            Notice = game.TryStartRetakes(game.CurrentRetakeSettings) ?
                game.RetakeStatusText : "RETAKE: " + game.LastRetakeError;
        }

        public void NotifyRetakeFinished(bool won, string reason)
        {
            if (!entered || game == null) return;
            Notice = $"RETAKE {(won ? "VENCIDO" : "PERDIDO")}: {reason} · {game.RetakeWins}/{game.RetakeAttempts} · F8/F10 próximo.";
        }

        public void NotifyDeath()
        {
            if (!entered || game == null || !game.IsOfflinePractice) return;
            pendingWorldAction = null;
            PracticeSprayObserver.Stop(this);
            Movement.Cancel("Morte");
            Utilities.ClearObservation();
            Notice = Workspace == PracticeTrainingWorkspace.Retakes ?
                "Você morreu no retake. F8/F10 para tentar de novo." :
                "Você morreu no treino. Use F8 ou REINICIAR para restaurar vida, pose, entrada e arma.";
        }

        private void Update()
        {
            if (!entered) return;
            if (game == null || !game.IsOfflinePractice) { Exit(); return; }
            if (!game.CanUsePracticeTools)
            {
                pendingWorldAction = null;
                PracticeSprayObserver.Stop(this);
                panel?.Show(false, false);
                return;
            }
            if (!PanelOpen && Workspace == PracticeTrainingWorkspace.Classic &&
                (game.ClassicPractice == null || !game.ClassicPractice.IsTrainingActive) && Input.GetKeyDown(KeyCode.F8)) Restart();
            panel?.Show(true, PanelOpen);
            if (Input.GetKeyDown(KeyCode.F9)) SetPanelOpen(!PanelOpen);
            if (Workspace == PracticeTrainingWorkspace.Retakes)
            {
                game.TickRetakes();
                Notice = string.IsNullOrEmpty(game.LastRetakeError) ? game.RetakeStatusText : game.LastRetakeError;
                if (Input.GetKeyDown(KeyCode.F10)) RetryRetake();
                else if (!PanelOpen && Input.GetKeyDown(KeyCode.F7)) CycleRetakeDifficulty();
            }
            else if (Input.GetKeyDown(KeyCode.F10)) ChooseWorkspace(PracticeTrainingWorkspace.Retakes);
            // Classic F8 belongs to TrainingArenaController; never process the same key twice.
            if (!PanelOpen && Workspace != PracticeTrainingWorkspace.Classic && Input.GetKeyDown(KeyCode.F8)) Restart();
            if (pendingWorldAction != null && !PanelOpen && Time.frameCount >= pendingFrame)
            {
                var action = pendingWorldAction; pendingWorldAction = null;
                action();
            }
        }

        private void LateUpdate()
        {
            if (!entered || game == null || !game.IsOfflinePractice) return;
            if (PanelOpen && game.CanUsePracticeTools)
            {
                // Buy/pause controllers may have changed input after our Update; our own modal retains ownership.
                game.SetPracticeInputBlocked(true);
            }
            if (CanRecordSpray) PracticeSprayObserver.Tick(this, Time.timeAsDouble);
            else PracticeSprayObserver.Stop(this);
            panel?.Refresh(Notice, health != null && health.IsDead);
        }

        private void OnDisable() => Exit();
        private void OnDestroy() => Exit();
    }
}
