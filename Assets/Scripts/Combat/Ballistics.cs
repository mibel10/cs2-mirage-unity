using UnityEngine;

namespace CS2Prototype.Combat
{
    public static class Ballistics
    {
        public static float PenetrationPower(float armorPenetration, float wallThickness) =>
            Mathf.Max(0f, armorPenetration - wallThickness * 0.25f);

        public static bool CanWallbang(float armorPenetration, float wallThickness) =>
            armorPenetration >= wallThickness * 0.25f;

        public static float DamageAfterPenetration(float damage, float armorPenetration, float wallThickness) =>
            damage * Mathf.Clamp01(armorPenetration - wallThickness * 0.1f);
    }
}