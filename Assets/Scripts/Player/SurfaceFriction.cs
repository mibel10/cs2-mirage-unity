using UnityEngine;

namespace CS2Prototype.Player
{
    public enum SurfaceType
    {
        Concrete = 0,
        Ice = 1,
        Oil = 2,
        Mud = 3,
        Metal = 4,
        Wood = 5,
        Sand = 6
    }

    public static class SurfaceFriction
    {
        public static float GetFrictionMultiplier(SurfaceType type)
        {
            switch (type)
            {
                case SurfaceType.Concrete: return 1.0f;
                case SurfaceType.Ice: return 0.25f;
                case SurfaceType.Oil: return 0.35f;
                case SurfaceType.Mud: return 0.55f;
                case SurfaceType.Metal: return 0.9f;
                case SurfaceType.Wood: return 0.85f;
                case SurfaceType.Sand: return 0.75f;
                default: return 1.0f;
            }
        }

        public static float GetAccelerationMultiplier(SurfaceType type)
        {
            return Mathf.Lerp(0.6f, 1.0f, GetFrictionMultiplier(type));
        }

        public static float GetCounterStrafeMultiplier(SurfaceType type)
        {
            return GetFrictionMultiplier(type);
        }
    }
}