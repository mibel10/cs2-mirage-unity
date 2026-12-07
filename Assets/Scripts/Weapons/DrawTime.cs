using UnityEngine;
using CS2Prototype.Weapons;

namespace CS2Prototype.Weapons
{
    public static class DrawTimeCalculator
    {
        public static float Calculate(WeaponDefinition def)
        {
            if (def == null) return 0.4f;
            float weightFactor = Mathf.Clamp(def.weight / 3f, 0.8f, 1.6f);
            float classFactor = def.isMelee ? 0.9f : def.hasScope ? 1.12f
                : def.slot == WeaponSlot.Secondary ? 0.94f : 1f;
            return Mathf.Clamp(def.equipTime * weightFactor * def.drawTimeMultiplier * classFactor, 0.13f, 1.25f);
        }
    }
}