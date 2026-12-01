using UnityEngine;
using CS2Prototype.Core;

namespace CS2Prototype.Audio
{
    public enum FloorRelation { SameFloor, Above, Below }

    public static class AudioOcclusion
    {
        public static float GetLowPassCutoff(FloorRelation relation)
        {
            switch (relation)
            {
                case FloorRelation.SameFloor: return 22000f;
                case FloorRelation.Above: return 1200f;
                case FloorRelation.Below: return 900f;
                default: return 22000f;
            }
        }

        public static float GetVolumeAttenuation(FloorRelation relation)
        {
            switch (relation)
            {
                case FloorRelation.SameFloor: return 1.0f;
                case FloorRelation.Above: return 0.65f;
                case FloorRelation.Below: return 0.55f;
                default: return 1.0f;
            }
        }
    }

    public class C4BipController
    {
        private float _timer;
        public float beepInterval = 1.0f;
        public bool isLastTenSeconds = false;

        public float UpdateBeep(float timeRemaining, float dt)
        {
            _timer -= dt;
            if (isLastTenSeconds && timeRemaining <= 10f)
            {
                beepInterval = Mathf.Lerp(0.12f, 0.5f, timeRemaining / 10f);
            }
            else
            {
                beepInterval = Mathf.Lerp(0.2f, 1.0f, timeRemaining / 40f);
            }
            if (_timer <= 0f)
            {
                _timer = beepInterval;
                return beepInterval;
            }
            return -1f;
        }
    }

    public static class FakeDefuseAudio
    {
        public static float AudibleRadius = 12f;
        public static bool IsAudible(float distance) => distance <= AudibleRadius;
    }

    public static class RadioCallouts
    {
        public static string GetCallout(UtilityType type)
        {
            switch (type)
            {
                case UtilityType.Smoke: return "Smoke out!";
                case UtilityType.Flash: return "Flashbang!";
                case UtilityType.Incendiary: return "Incendiary!";
                case UtilityType.Molotov: return "Molotov!";
                case UtilityType.HE: return "Grenade!";
                default: return string.Empty;
            }
        }
    }


}
