using UnityEngine;

namespace CS2Prototype.Core
{
    public static class BombInteractionRules
    {
        public const float PlantSeconds = 3.2f;
        public const float DefuseSeconds = 5f;
        public const float DefuseSecondsWithKit = 2.5f;
        public const int DefuseKitPrice = 400;
        public const float PlantRadius = 4.5f;
        public const float DefuseRadius = 2.75f;
        public const float FloorTolerance = 1.25f;

        public static float DefuseDuration(bool hasDefuseKit) => hasDefuseKit ? DefuseSecondsWithKit : DefuseSeconds;

        public static bool InSite(Vector3 feet, Vector3 site, float radius = PlantRadius)
        {
            if (!Finite(feet) || !Finite(site) || !Finite(radius) || radius <= 0) return false;
            Vector3 delta = feet - site;
            return Mathf.Abs(delta.y) <= FloorTolerance && delta.x * delta.x + delta.z * delta.z <= radius * radius;
        }

        public static float Advance(float progress, bool holding, float deltaTime, float duration)
        {
            if (!holding || !Finite(deltaTime) || deltaTime < 0 || !Finite(duration) || duration <= 0) return 0;
            if (!Finite(progress)) progress = 0;
            return Mathf.Clamp01(progress + deltaTime / duration);
        }

        public static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        public static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    }
}
