using System;
using UnityEngine;

namespace CS2Prototype.Combat
{
    public enum HitboxRegion
    {
        Head = 0,
        Neck = 1,
        UpperChest = 2,
        LowerChest = 3,
        Abdomen = 4,
        LeftArm = 5,
        RightArm = 6,
        LeftLeg = 7,
        RightLeg = 8
    }

    [Serializable]
    public struct DamageResult
    {
        public float rawDamage;
        public float finalDamage;
        public bool isHeadshot;
        public HitboxRegion region;
        public bool armorAbsorbed;
        public float armorDamage;
    }

    public static class HitboxMultipliers
    {
        /// <summary>Fallback for characters represented by a movement capsule rather than limb colliders.</summary>
        public static HitboxRegion RegionFromCapsule(Collider capsule, Vector3 impact)
        {
            if (capsule == null) return HitboxRegion.UpperChest;
            Bounds bounds = capsule.bounds;
            float h = Mathf.InverseLerp(bounds.min.y, bounds.max.y, impact.y);
            return h > .85f ? HitboxRegion.Head : h < .43f ? HitboxRegion.LeftLeg
                : h < .57f ? HitboxRegion.Abdomen : HitboxRegion.UpperChest;
        }

        public static float GetMultiplier(HitboxRegion region)
        {
            switch (region)
            {
                case HitboxRegion.Head: return 4.0f;
                case HitboxRegion.Neck: return 2.0f;
                case HitboxRegion.UpperChest: return 1.0f;
                case HitboxRegion.LowerChest: return 0.9f;
                case HitboxRegion.Abdomen: return 0.85f;
                case HitboxRegion.LeftArm:
                case HitboxRegion.RightArm: return 0.65f;
                case HitboxRegion.LeftLeg:
                case HitboxRegion.RightLeg: return 0.70f;
                default: return 1.0f;
            }
        }
    }

    public static class DamageCalculator
    {
        /// <summary>
        /// Single canonical armor formula shared by every damage path:
        /// armor loses at most half of the blocked (non-penetrating)
        /// portion, limited to the durability actually available, and the
        /// health damage is whatever that consumed armor absorbed twice
        /// over. <paramref name="armorPenetration"/> is clamped to [0, 1]
        /// with no silent floor, so callers express damage-type intent
        /// (e.g. fire passing 0.1) explicitly. Returns the final health
        /// damage and the durability consumed.
        /// </summary>
        internal static float ApplyArmor(float rawDamage, float armorAvailable, float armorPenetration, out float armorDamageUsed)
        {
            armorDamageUsed = 0f;
            if (float.IsNaN(rawDamage) || float.IsInfinity(rawDamage) || rawDamage <= 0f) return 0f;
            float available = float.IsNaN(armorAvailable) || float.IsNegativeInfinity(armorAvailable)
                ? 0f : float.IsPositiveInfinity(armorAvailable) ? float.MaxValue : Mathf.Max(0f, armorAvailable);
            if (available <= 0f) return rawDamage;
            float pen = float.IsNaN(armorPenetration) || float.IsNegativeInfinity(armorPenetration)
                ? 0f : float.IsPositiveInfinity(armorPenetration) ? 1f : Mathf.Clamp01(armorPenetration);
            armorDamageUsed = Mathf.Min(available, rawDamage * (1f - pen) * 0.5f);
            return Mathf.Max(0f, rawDamage - 2f * armorDamageUsed);
        }

        public static DamageResult Calculate(float baseDamage, HitboxRegion region, float armor, float armorPenetration, bool helmet, float distanceMeters = 0f, float damageFalloffPer50m = 0f)
        {
            if (float.IsNaN(baseDamage) || float.IsInfinity(baseDamage) || baseDamage <= 0f)
            {
                return new DamageResult
                {
                    rawDamage = 0f,
                    finalDamage = 0f,
                    isHeadshot = region == HitboxRegion.Head,
                    region = region,
                    armorAbsorbed = false,
                    armorDamage = 0f
                };
            }

            float falloff = 1f;
            if (damageFalloffPer50m > 0f && distanceMeters > 0f)
            {
                int steps = Mathf.FloorToInt(distanceMeters / 50f);
                falloff = Mathf.Pow(1f - Mathf.Clamp01(damageFalloffPer50m), steps);
            }
            float raw = baseDamage * HitboxMultipliers.GetMultiplier(region) * falloff;
            if (float.IsNaN(raw) || float.IsInfinity(raw) || raw < 0f)
            {
                return new DamageResult
                {
                    rawDamage = 0f,
                    finalDamage = 0f,
                    isHeadshot = region == HitboxRegion.Head,
                    region = region,
                    armorAbsorbed = false,
                    armorDamage = 0f
                };
            }

            bool head = region == HitboxRegion.Head || region == HitboxRegion.Neck;
            float available = float.IsNaN(armor) || float.IsNegativeInfinity(armor) ? 0f
                : float.IsPositiveInfinity(armor) ? float.MaxValue : Mathf.Max(0f, armor);
            bool armorApplies = available > 0f && !(head && !helmet);
            float armorDamage = 0f;
            float final = armorApplies ? ApplyArmor(raw, available, armorPenetration, out armorDamage) : raw;

            return new DamageResult
            {
                rawDamage = raw,
                finalDamage = Mathf.Max(0f, final),
                isHeadshot = region == HitboxRegion.Head,
                region = region,
                armorAbsorbed = armorDamage > 0f,
                armorDamage = armorDamage
            };
        }
    }
}