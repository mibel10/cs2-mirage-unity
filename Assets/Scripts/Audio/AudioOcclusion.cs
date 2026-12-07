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

        public static float IntervalFor(float remaining, float duration, bool lastPhase)
        {
            duration = Mathf.Max(.1f, duration);
            float phase = Mathf.Clamp01(remaining / duration);
            // Slow/search, active, then urgent; continuous at both boundaries.
            if (!lastPhase) return Mathf.Lerp(.20f, 1.04f, phase);
            if (phase <= .25f) return Mathf.Lerp(.115f, .46f, phase * 4f);
            if (phase <= .60f) return Mathf.Lerp(.46f, .76f, (phase - .25f) / .35f);
            return Mathf.Lerp(.76f, 1.04f, (phase - .60f) / .40f);
        }

        public float UpdateBeep(float timeRemaining, float dt, float duration = 40f)
        {
            if (!float.IsFinite(timeRemaining) || !float.IsFinite(dt) || timeRemaining <= 0f || dt < 0f) return -1f;
            _timer -= dt;
            beepInterval = IntervalFor(timeRemaining, duration, isLastTenSeconds);
            if (_timer > 0f) return -1f;
            // Retain a small frame overshoot without replaying missed samples
            // in a burst when the game resumes after a hitch.
            _timer = Mathf.Max(beepInterval * .5f, _timer + beepInterval);
            return beepInterval;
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
