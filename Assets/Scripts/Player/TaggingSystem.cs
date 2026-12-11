using UnityEngine;

namespace CS2Prototype.Player
{
    public static class TaggingSystem
    {
        public static float CalculateSlowRatio(float caliberPower)
        {
            if (float.IsNaN(caliberPower) || float.IsInfinity(caliberPower)) return 0.95f;
            // Higher caliber power = stronger tagging (lower speed ratio)
            return Mathf.Clamp(1f - (caliberPower * 0.35f), 0.45f, 0.95f);
        }

        public static float ApplyTag(PlayerMovement movement, float caliberPower)
        {
            float ratio = CalculateSlowRatio(caliberPower);
            if (movement != null) movement.ApplyTagging(ratio, RecoveryTime(caliberPower));
            return ratio;
        }

        public static float RecoveryTime(float caliberPower)
        {
            if (float.IsNaN(caliberPower) || float.IsInfinity(caliberPower)) return 0.18f;
            return Mathf.Lerp(0.18f, 0.45f, Mathf.Clamp01(caliberPower));
        }
    }
}