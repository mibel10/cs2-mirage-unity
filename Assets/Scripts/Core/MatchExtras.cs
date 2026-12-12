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
            remaining = Math.Max(0, remaining - Math.Max(0, dt));
            return host && remaining == 0;
        }

        public static float LiftStep(float height, bool up, float seconds)
        {
            float step = LiftSpeed * Math.Max(0, seconds);
            return up ? Math.Min(Top, height + step) : Math.Max(0, height - step);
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
