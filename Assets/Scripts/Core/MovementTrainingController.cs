using CS2Prototype.Player;
using CS2Prototype.Combat;
using UnityEngine;

namespace CS2Prototype.Core
{
    public sealed class MovementTrainingController : MonoBehaviour
    {
        private GameManager game;
        private PlayerMovement pawn;
        private HealthSystem health;
        private PracticePose start;
        private readonly PracticePair recent = new PracticePair();
        internal string Comparison => recent.Label;
        private Vector3 corner, finish;
        private bool enabledForPractice, hasStart, hasCorner, hasFinish;
        private PracticeWorldLine startRing, cornerRing, finishRing;
        public MovementTrainingMetrics Metrics { get; } = new MovementTrainingMetrics();
        public MovementTrainingDrill Drill { get; private set; }
        public string Status { get; private set; } = "Marque INÍCIO aqui. Para percursos, caminhe e marque QUINA/CHEGADA.";
        public bool HasStart => hasStart;
        public bool HasCorner => hasCorner;
        public bool HasFinish => hasFinish;

        public void Bind(GameManager owner, PlayerMovement player)
        {
            game = owner; pawn = player;
            health = player != null ? player.GetComponent<HealthSystem>() : null;
            startRing ??= new PracticeWorldLine(owner); cornerRing ??= new PracticeWorldLine(owner); finishRing ??= new PracticeWorldLine(owner);
        }

        private bool CanAct => enabledForPractice && game != null && game.CanUsePracticeTools && pawn != null;

        public void Activate(bool value)
        {
            enabledForPractice = value && game != null && game.IsOfflinePractice;
            if (!enabledForPractice) { Cancel("Exercício interrompido"); Hide(); }
        }

        public void MapChanged()
        {
            recent.Reset();
            Cancel("Mapa alterado"); hasStart = hasCorner = hasFinish = false; Hide();
            Status = "Novo mapa: marque início, quina e chegada nas posições reais desejadas.";
        }

        public void CycleDrill()
        {
            if (!CanAct) return;
            recent.Reset();
            Cancel("Exercício alterado"); Drill = (MovementTrainingDrill)(((int)Drill + 1) % 3);
            Status = Drill == MovementTrainingDrill.CounterStrafe ? "Objetivo: acelerar, contracomandar e recuperar precisão no chão." :
                Drill == MovementTrainingDrill.CornerEntry ? "Objetivo: cruzar a quina na ordem e frear na chegada." : "Objetivo: percorrer início → chegada; medir distância, tempo e velocidade reais.";
        }

        public bool Mark(int point)
        {
            if (!CanAct || !game.TryCapturePracticePose(out var pose)) return false;
            if (point < 0 || point > 2 || !game.IsPracticePoseSupported(pose))
            { Status = "Marque um ponto apoiado no chão, com espaço para o jogador."; return false; }
            recent.Reset();
            Cancel("Pontos alterados");
            if (point == 0) { start = pose; hasStart = true; }
            else if (point == 1) { corner = pose.feet; hasCorner = true; }
            else if (point == 2) { finish = pose.feet; hasFinish = true; }
            else return false;
            Status = (point == 0 ? "Início" : point == 1 ? "Quina" : "Chegada") + " marcado na posição atual. Caminhe para marcar os outros pontos.";
            return true;
        }

        public bool LoadMirageApartmentsRoute()
        {
            if (!CanAct || game.ActiveMap == null || game.ActiveMap.mapId != "mirage") return false;
            var origin = new PracticePose { feet = new Vector3(-17f, .05f, 25f), yaw = -90f };
            var destination = new PracticePose { feet = new Vector3(-32f, 2.60f, 25f), yaw = -90f };
            if (!game.IsPracticePoseSupported(origin) || !game.IsPracticePoseSupported(destination))
            {
                Status = "B Apps: percurso indisponível (piso ou passagem bloqueados).";
                return false;
            }
            recent.Reset();
            Cancel("Percurso alterado");
            start = origin;
            corner = default;
            finish = destination.feet;
            hasStart = hasFinish = true;
            hasCorner = false;
            Drill = MovementTrainingDrill.SpeedRoute;
            Status = "B Apps: suba a rampa no centro. INICIAR / FECHAR mede tempo e distância reais.";
            return true;
        }

        public bool Restart()
        {
            if (!CanAct || !hasStart || (Drill != MovementTrainingDrill.CounterStrafe && !hasFinish) ||
                (Drill == MovementTrainingDrill.CornerEntry && !hasCorner))
            { if (CanAct) Status = "Faltam pontos: marque início e, conforme o exercício, quina/chegada."; return false; }
            var map = game.ActiveMap != null ? game.ActiveMap.transform : null;
            if (map == null) { Status = "Mapa ativo indisponível; marque outro início."; return false; }
            Vector3 worldStart = map.TransformPoint(start.feet);
            Vector3 worldCorner = map.TransformPoint(corner);
            Vector3 worldFinish = map.TransformPoint(finish);
            // Pré-valida as distâncias (mesmos limites de Metrics.Begin) antes do
            // teleporte: pontos próximos não podem resetar o jogador sem tentativa.
            if ((Drill != MovementTrainingDrill.CounterStrafe && (worldFinish - worldStart).sqrMagnitude < 9f) ||
                (Drill == MovementTrainingDrill.CornerEntry &&
                 ((worldCorner - worldStart).sqrMagnitude < 2.25f || (worldFinish - worldCorner).sqrMagnitude < 2.25f)))
            {
                Status = "Pontos muito próximos: chegada ≥ 3 m do início; quina ≥ 1,5 m de cada extremo.";
                return false;
            }
            if (!game.TryRestorePracticePose(start)) { Status = "Início bloqueado ou sem suporte; marque outro início."; return false; }
            bool begun = Metrics.Begin(Drill, pawn.transform.position, worldCorner,
                worldFinish, pawn.AccuracySpeedLimit, Time.timeAsDouble);
            Status = begun ? Metrics.Message : "Pontos muito próximos: chegada ≥ 3 m do início; quina ≥ 1,5 m de cada extremo.";
            return begun;
        }

        public void Cancel(string reason)
        {
            Metrics.Cancel(reason);
            if (Metrics.Phase == MovementTrainingPhase.Cancelled) Status = Metrics.Message;
        }

        private void LateUpdate()
        {
            if (!enabledForPractice || game == null || !game.IsOfflinePractice || pawn == null || game.ActiveMap == null)
            { Hide(); return; }
            if (hasStart) startRing.Ring(game.ActiveMap.transform.TransformPoint(start.feet), new Color(.3f, .8f, 1f));
            if (hasCorner && Drill == MovementTrainingDrill.CornerEntry) cornerRing.Ring(game.ActiveMap.transform.TransformPoint(corner), new Color(1f, .75f, .2f));
            else cornerRing.Hide();
            if (hasFinish && Drill != MovementTrainingDrill.CounterStrafe) finishRing.Ring(game.ActiveMap.transform.TransformPoint(finish), new Color(.3f, 1f, .45f));
            else finishRing.Hide();
            if (Metrics.Phase is MovementTrainingPhase.Ready or MovementTrainingPhase.Finished or MovementTrainingPhase.Cancelled) return;
            if (health == null && pawn != null) health = pawn.GetComponent<HealthSystem>();
            if (!game.CanSamplePractice || (health != null && health.IsDead))
            { Cancel("Tentativa interrompida por pausa, menu, foco ou morte (sem resultado)"); return; }
            Vector2 axes = CrossPlatformInput.GetMoveAxis();
            Vector3 wish = pawn.transform.right * axes.x + pawn.transform.forward * axes.y;
            Metrics.Sample(pawn.transform.position, pawn.CurrentHorizontalSpeed, pawn.IsPhysicallyGrounded,
                pawn.MovementInaccuracyFactor, wish, pawn.AimRotation * Vector3.forward, Time.timeAsDouble);
            if (Metrics.Phase == MovementTrainingPhase.Finished)
                recent.Record(Metrics.HasBrakeMeasurement ? $"{Metrics.BrakeMilliseconds:F0} ms de freada · pico {Metrics.PeakSpeed:F2} m/s" :
                    $"{Metrics.Elapsed:F2}s · {Metrics.Distance:F2} m · pico {Metrics.PeakSpeed:F2} m/s" +
                    (Metrics.ObjectiveMet ? " · objetivo atingido" : " · fora do objetivo"));
            Status = Metrics.Message;
        }

        private void Hide() { startRing?.Hide(); cornerRing?.Hide(); finishRing?.Hide(); }
        private void OnDisable() { enabledForPractice = false; Cancel("Treino desativado"); Hide(); }
        private void OnDestroy() { startRing?.Dispose(); cornerRing?.Dispose(); finishRing?.Dispose(); }
    }
}
