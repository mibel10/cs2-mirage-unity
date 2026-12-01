using UnityEngine;

namespace CS2Prototype.Core
{
    public static class GameFeel
    {
        public static float HitStopDuration(float damage) => Mathf.Clamp(damage / 500f, 0.005f, 0.05f);

        public static Vector3 RecoilKickVector(float pitch, float yaw) => new Vector3(yaw, pitch, 0f);

        public static float CameraShakeIntensity(float damage) => Mathf.Clamp(damage / 100f, 0.05f, 1.5f);
    }
}