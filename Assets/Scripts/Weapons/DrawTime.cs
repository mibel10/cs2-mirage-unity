using UnityEngine;
using CS2Prototype.Weapons;

namespace CS2Prototype.Weapons
{
    public static class DrawTimeCalculator
    {
        public static float Calculate(WeaponDefinition def)
        {
            if (def == null) return 0.4f;
            float baseTime = def.equipTime;
            float weightFactor = Mathf.Clamp(def.weight / 3f, 0.8f, 1.6f);
            return baseTime * weightFactor * def.drawTimeMultiplier;
        }
    }
}