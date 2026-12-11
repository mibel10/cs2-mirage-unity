using UnityEngine;

namespace CS2Prototype.Combat
{
    /// <summary>
    /// Wall penetration model. Units are part of the contract:
    /// <paramref name="armorPenetration"/> is a dimensionless weapon ratio in
    /// [0, 1] (see WeaponData.armorPenetration) and
    /// <paramref name="wallThickness"/> is a real thickness in meters,
    /// measured between the entry and exit faces of the wall. Callers must
    /// pass the measured thickness; WeaponController currently passes a
    /// nominal 1.0f estimate, which this model treats as exactly 1 meter.
    /// One meter of wall consumes <see cref="PenetrationCostPerMeter"/> of
    /// the weapon's penetration ratio, so a ratio of 1.0 can penetrate at
    /// most 1/<see cref="PenetrationCostPerMeter"/> meters.
    /// </summary>
    public static class Ballistics
    {
        /// <summary>Penetration ratio consumed per meter of wall thickness.</summary>
        public const float PenetrationCostPerMeter = 0.25f;

        private static float SanitizedPenetration(float armorPenetration)
        {
            if (float.IsNaN(armorPenetration) || float.IsNegativeInfinity(armorPenetration)) return 0f;
            if (float.IsPositiveInfinity(armorPenetration)) return 1f;
            return Mathf.Clamp01(armorPenetration);
        }

        private static bool TryThickness(float wallThickness, out float thickness)
        {
            thickness = 0f;
            if (float.IsNaN(wallThickness) || float.IsInfinity(wallThickness) || wallThickness < 0f) return false;
            thickness = wallThickness;
            return true;
        }

        /// <summary>Maximum wall thickness (meters) a penetration ratio can punch through.</summary>
        public static float PenetrationCapacityMeters(float armorPenetration) =>
            SanitizedPenetration(armorPenetration) / PenetrationCostPerMeter;

        /// <summary>Penetration ratio left after <paramref name="wallThickness"/> meters; 0 when invalid or exhausted.</summary>
        public static float PenetrationPower(float armorPenetration, float wallThickness)
        {
            if (!TryThickness(wallThickness, out float thickness)) return 0f;
            return Mathf.Max(0f, SanitizedPenetration(armorPenetration) - thickness * PenetrationCostPerMeter);
        }

        public static bool CanWallbang(float armorPenetration, float wallThickness) =>
            PenetrationPower(armorPenetration, wallThickness) > 0f;

        /// <summary>
        /// Damage after passing through <paramref name="wallThickness"/>
        /// meters: the fraction of the weapon's penetration capacity that
        /// remains (1 with no wall, 0 when the wall cannot be penetrated).
        /// Uses the same per-meter cost as <see cref="CanWallbang"/>.
        /// </summary>
        public static float DamageAfterPenetration(float damage, float armorPenetration, float wallThickness)
        {
            if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f) return 0f;
            float pen = SanitizedPenetration(armorPenetration);
            if (pen <= 0f) return 0f;
            float remaining = PenetrationPower(pen, wallThickness);
            return remaining <= 0f ? 0f : damage * Mathf.Clamp01(remaining / pen);
        }
    }
}
