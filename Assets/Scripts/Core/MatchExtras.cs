using System;
using System.Collections.Generic;

namespace CS2Prototype.Core
{
    public static class MatchExtras
    {
        public const float PauseSeconds = 30, Top = 4, LiftSpeed = 2;
        public static int TeamBit(string team, bool swapped) =>
            team != "CT" && team != "T" ? 0 : (team == "CT") != swapped ? 1 : 2;

        public static bool TryPause(ref int spent, string team, bool swapped)
        {
            int bit = TeamBit(team, swapped);
            if (bit == 0 || (spent & bit) != 0) return false;
            spent |= bit;
            return true;
        }

        // Guests keep the pause active until the host clears the requesting team.
        public static bool TickPause(ref float remaining, float dt, bool host)
        {
            if (float.IsNaN(remaining) || float.IsInfinity(remaining) || remaining < 0) remaining = 0;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0) dt = 0;
            remaining = Math.Max(0, remaining - dt);
            return host && remaining == 0;
        }

        public static float LiftStep(float height, bool up, float seconds)
        {
            if (float.IsNaN(height) || float.IsInfinity(height)) height = 0;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0) seconds = 0;
            float step = LiftSpeed * seconds;
            float next = up ? Math.Min(Top, height + step) : Math.Max(0, height - step);
            if (float.IsNaN(next) || float.IsInfinity(next)) next = 0;
            return next;
        }
    }

    // One entry per actor per match. Throw IDs are scoped to a round.
    public sealed class UtilityTotals
    {
        private readonly HashSet<(int, int, int)> hits = new HashSet<(int, int, int)>();
        public int Flashes => hits.Count;
        public float Damage { get; private set; }
        public void Flash(int round, int projectile, int target, bool enemy)
        {
            if (enemy) hits.Add((round, projectile, target));
        }
        public void Applied(float removed, bool enemy, string kind)
        {
            if (enemy && (kind == "HE" || kind == "Incendiary") && removed > 0 && removed <= 100)
                Damage += removed;
        }
    }
}
