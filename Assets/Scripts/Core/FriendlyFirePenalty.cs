using UnityEngine;

namespace CS2Prototype.Core
{
    public static class FriendlyFirePenalty
    {
        public static int CalculatePenalty(int damageDealt) => Mathf.RoundToInt(Mathf.Max(0, damageDealt) * 0.5f);

        public static bool ShouldReflectDamage(int teamDamageCount) => teamDamageCount >= 3;

        public static string GetInfractionLog(string attacker, string victim, int damage)
        {
            return $"FF: {attacker} -> {victim} ({damage} dmg)";
        }
    }
}