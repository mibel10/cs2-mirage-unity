using UnityEngine;

namespace CS2Prototype.Core
{
    public enum MovementTrainingDrill { CounterStrafe, CornerEntry, SpeedRoute }
    public enum MovementTrainingPhase { Ready, Accelerate, Brake, Route, Finished, Cancelled }

    /// <summary>Observes actual samples; it never moves the player or changes gun/physics parameters.</summary>
    public sealed class MovementTrainingMetrics
    {
        public MovementTrainingDrill Drill { get; private set; }
        public MovementTrainingPhase Phase { get; private set; }
        public float Elapsed { get; private set; }
        public float Distance { get; private set; }
        public float PeakSpeed { get; private set; }
        public float AverageSpeed => Elapsed > 0f ? Distance / Elapsed : 0f;
        public float BrakeMilliseconds { get; private set; }
        public bool HasBrakeMeasurement { get; private set; }
        public bool PassedCorner { get; private set; }
        public float CornerSeconds { get; private set; }
        public float EntryAngle { get; private set; }
        public bool ObjectiveMet { get; private set; }
        public string Message { get; private set; } = "Marque o início e escolha um exercício.";
        private Vector3 last, incoming, corner, finish;
        private double started, brakeAt, previousTime;
        private float minimumSpeed;
        private bool moving;

        public static bool AtGate(Vector3 point, Vector3 gate) => Mathf.Abs(point.y - gate.y) <= .7f &&
            new Vector2(point.x - gate.x, point.z - gate.z).sqrMagnitude <= .9f * .9f;

        public bool Begin(MovementTrainingDrill drill, Vector3 start, Vector3 bend, Vector3 end, float accuracyLimit, double now)
        {
            if ((int)drill < 0 || (int)drill > 2 || !PracticeSessionRules.Bounded(start) ||
                !PracticeSessionRules.Bounded(bend) || !PracticeSessionRules.Bounded(end) ||
                !PracticeSessionRules.Finite(accuracyLimit) || accuracyLimit <= 0 || double.IsNaN(now) || double.IsInfinity(now)) return false;
            if (drill != MovementTrainingDrill.CounterStrafe && (end - start).sqrMagnitude < 9f) return false;
            if (drill == MovementTrainingDrill.CornerEntry &&
                ((bend - start).sqrMagnitude < 2.25f || (end - bend).sqrMagnitude < 2.25f)) return false;
            Drill = drill;
            Phase = drill == MovementTrainingDrill.CounterStrafe ? MovementTrainingPhase.Accelerate : MovementTrainingPhase.Route;
            last = start; corner = bend; finish = end; started = previousTime = now;
            incoming = Vector3.zero; moving = PassedCorner = HasBrakeMeasurement = ObjectiveMet = false;
            Distance = PeakSpeed = Elapsed = BrakeMilliseconds = CornerSeconds = EntryAngle = 0f;
            minimumSpeed = Mathf.Max(1.2f, accuracyLimit * 2f);
            Message = drill == MovementTrainingDrill.CounterStrafe ? "Acelere lateralmente; depois pressione o lado oposto." :
                drill == MovementTrainingDrill.CornerEntry ? "Cruze a quina olhando para a saída (meta ≤ 20°) e freie na chegada." : "Alcance a chegada; tempo começa ao sair do repouso.";
            return true;
        }

        public void Cancel(string reason)
        {
            if (Phase == MovementTrainingPhase.Finished || Phase == MovementTrainingPhase.Ready) return;
            Phase = MovementTrainingPhase.Cancelled;
            Message = reason + " — reinicie para medir uma tentativa completa.";
        }

        public void Sample(Vector3 feet, float speed, bool grounded, float inaccuracy, Vector3 wish, Vector3 view, double now)
        {
            if (Phase is MovementTrainingPhase.Finished or MovementTrainingPhase.Cancelled or MovementTrainingPhase.Ready) return;
            if (!PracticeSessionRules.Bounded(feet) || !PracticeSessionRules.Finite(speed) || speed < 0f ||
                !PracticeSessionRules.Finite(inaccuracy) || !PracticeSessionRules.Finite(wish) ||
                !PracticeSessionRules.Finite(view) || double.IsNaN(now) || double.IsInfinity(now) || now <= previousTime) return;
            float dt = (float)(now - previousTime);
            Vector3 delta = feet - last; delta.y = 0;
            if (delta.magnitude > Mathf.Max(3f, 20f * dt)) { Cancel("Descontinuidade de posição"); return; }
            previousTime = now; last = feet;
            if (!moving && speed > .25f) { moving = true; started = now - dt; }
            if (moving) { Distance += delta.magnitude; Elapsed = (float)(now - started); }
            PeakSpeed = Mathf.Max(PeakSpeed, speed);
            if (now - started > 45) { Cancel("Tempo limite atingido"); return; }
            if (Drill == MovementTrainingDrill.CounterStrafe)
            {
                if (Phase == MovementTrainingPhase.Accelerate && grounded && speed >= minimumSpeed && delta.sqrMagnitude > .00001f)
                {
                    incoming = delta.normalized;
                    Message = "Velocidade atingida. Pressione a direção oposta até recuperar precisão de movimento.";
                }
                if (Phase == MovementTrainingPhase.Accelerate && incoming.sqrMagnitude > .5f &&
                    wish.sqrMagnitude > .1f && Vector3.Dot(incoming, wish.normalized) < -.35f)
                {
                    Phase = MovementTrainingPhase.Brake;
                    brakeAt = now;
                    Message = "Contracomando observado; aguardando precisão de movimento no chão.";
                }
                if (Phase == MovementTrainingPhase.Brake && grounded && inaccuracy <= .001f)
                {
                    HasBrakeMeasurement = ObjectiveMet = true;
                    BrakeMilliseconds = PracticeSessionRules.ObservedMilliseconds(brakeAt, now);
                    Phase = MovementTrainingPhase.Finished;
                    Message = $"OBJETIVO ATINGIDO · contracomando → precisão de movimento: {BrakeMilliseconds:F0} ms (por quadro).";
                }
                return;
            }
            if (Drill == MovementTrainingDrill.CornerEntry && !PassedCorner && AtGate(feet, corner))
            {
                PassedCorner = true; CornerSeconds = Elapsed;
                Vector3 bearing = finish - corner; bearing.y = 0; view.y = 0;
                EntryAngle = view.sqrMagnitude > .001f ? Vector3.Angle(view, bearing) : 180f;
                Message = $"Quina cruzada em {CornerSeconds:F2}s · desvio de visão {EntryAngle:F0}°. Vá à chegada e freie.";
            }
            if (!moving || !AtGate(feet, finish) || !grounded ||
                (Drill == MovementTrainingDrill.CornerEntry && (!PassedCorner || inaccuracy > .001f))) return;
            Phase = MovementTrainingPhase.Finished;
            ObjectiveMet = Drill != MovementTrainingDrill.CornerEntry || EntryAngle <= 20f;
            string goal = ObjectiveMet ? "OBJETIVO ATINGIDO" : "CONCLUÍDO · visão fora da meta de 20°";
            string entry = Drill == MovementTrainingDrill.CornerEntry ? $" · quina {CornerSeconds:F2}s / {EntryAngle:F0}°" : "";
            Message = $"{goal} · {Elapsed:F2}s · {Distance:F2} m · pico {PeakSpeed:F2} m/s · média {AverageSpeed:F2} m/s{entry}.";
        }
    }
}
