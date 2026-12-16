using UnityEngine;

namespace CS2Prototype.Core
{
    internal sealed class PracticePair
    {
        private string newest, previous;
        internal void Reset() { newest = previous = null; }
        internal void Record(string measured) { previous = newest; newest = measured; }
        internal string Label => newest == null ? "Nenhuma tentativa comparável concluída." :
            "Última: " + newest + "\nAnterior: " + (previous ?? "faça outra tentativa nas mesmas condições");
    }

    internal static class PracticeSprayObserver
    {
        private const int Required = 10;
        private static PracticeTrainingController owner;
        private static readonly PracticePair recent = new PracticePair();
        private static int count, weapon, comparisonWeapon = -1;
        private static float sum, max;
        private static double armedAt, firstAt;
        private static Vector3 first;
        internal static bool Armed => owner != null;
        internal static string Live => !Armed ? "Inicie uma sequência pelo painel de treino." : $"{count}/{Required} disparos observados";
        internal static string Summary => recent.Label;

        internal static void Begin(PracticeTrainingController next, double now)
        { owner = next; count = 0; sum = max = 0; armedAt = now; }
        internal static void Stop(PracticeTrainingController current, bool clearHistory = false)
        {
            if (owner == current) owner = null;
            if (clearHistory) { recent.Reset(); comparisonWeapon = -1; }
        }
        internal static void Tick(PracticeTrainingController current, double now)
        { if (owner == current && now - armedAt >= 15d) { Stop(current); current.ShowSprayStatus("Tentativa expirou sem 10 disparos."); } }

        internal static void Observe(int id, string label, Vector3 direction, double now)
        {
            var current = owner;
            if (current == null || !current.CanRecordSpray) return;
            Tick(current, now);
            if (owner == null) return;
            if (count == 0) { weapon = id; first = direction; firstAt = now; }
            else if (weapon != id)
            { Stop(current); current.ShowSprayStatus("Arma trocada: tentativa cancelada."); return; }
            float angle = Vector3.Angle(first, direction);
            sum += angle; max = Mathf.Max(max, angle);
            if (++count != Required) return;
            if (comparisonWeapon != id) { recent.Reset(); comparisonWeapon = id; }
            recent.Record($"{label} · {now - firstAt:F2}s · desvio médio {sum / Required:F2}° · pico {max:F2}°");
            Stop(current);
            current.ShowSprayStatus("Sequência concluída. Abra F9 ou TREINOS para comparar.");
        }
    }
}
