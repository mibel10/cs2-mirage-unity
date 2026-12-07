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
        public static DamageResult Calculate(float baseDamage, HitboxRegion region, float armor, float armorPenetration, bool helmet, float distanceMeters = 0f, float damageFalloffPer50m = 0f)
        {
            float falloff = 1f;
            if (damageFalloffPer50m > 0f && distanceMeters > 0f)
            {
                int steps = Mathf.FloorToInt(distanceMeters / 50f);
                falloff = Mathf.Pow(1f - Mathf.Clamp01(damageFalloffPer50m), steps);
            }
            float raw = baseDamage * HitboxMultipliers.GetMultiplier(region) * falloff;

            bool head = region == HitboxRegion.Head || region == HitboxRegion.Neck;
            bool armorApplies = armor > 0f && !(head && !helmet);
            float final = raw;
            float armorDamage = 0f;
            bool absorbed = false;
            if (armorApplies)
            {
                float pen = Mathf.Clamp01(armorPenetration);
                float through = raw * pen;
                float blocked = raw - through;
                armorDamage = blocked * 0.5f;
                final = through + (raw - through) * 0.25f; // armor absorbs ~75% of blocked portion
                absorbed = blocked > 0f;
            }

            return new DamageResult
            {
                rawDamage = raw,
                finalDamage = Mathf.Max(1f, final),
                isHeadshot = region == HitboxRegion.Head,
                region = region,
                armorAbsorbed = absorbed,
                armorDamage = armorDamage
            };
        }
    }
}