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

        /// <summary>
        /// Distance-based air absorption cutoff (Hz). Higher distance = darker.
        /// Keeps gunshots readable at range while removing harsh crack.
        /// </summary>
        public static float GetDistanceCutoff(float distance, bool gunshot)
        {
            if (!float.IsFinite(distance) || distance <= 0f) return 22000f;
            if (gunshot)
                return Mathf.Lerp(22000f, 1400f, Mathf.InverseLerp(6f, 50f, distance));
            return Mathf.Lerp(22000f, 1800f, Mathf.InverseLerp(3f, 45f, distance));
        }

        /// <summary>Distance volume attenuation for spatial cues (subtle, complements rolloff).</summary>
        public static float GetDistanceVolume(float distance, bool gunshot)
        {
            if (!float.IsFinite(distance) || distance <= 0f) return 1f;
            if (gunshot)
                return Mathf.Lerp(1f, 0.78f, Mathf.InverseLerp(14f, 60f, distance));
            return Mathf.Lerp(1f, 0.72f, Mathf.InverseLerp(8f, 40f, distance));
        }

        /// <summary>
        /// Occlusion factor from a simple raycast-style check: 0 = clear, 1 = fully occluded.
        /// verticalDelta helps represent floor separation.
        /// </summary>
        public static float ComputeOcclusion(bool pathBlocked, float verticalDelta, float distance)
        {
            if (!pathBlocked) return 0f;
            float occ = 1f;
            // Slightly less occlusion at very close range (door edge / thin cover cases).
            occ *= Mathf.Lerp(0.65f, 1f, Mathf.InverseLerp(1.2f, 6f, distance));
            if (Mathf.Abs(verticalDelta) >= 2.9f) occ = Mathf.Min(1f, occ + 0.2f);
            return Mathf.Clamp01(occ);
        }

        /// <summary>Apply occlusion to cutoff/volume. Returns filtered cutoff.</summary>
        public static float ApplyOcclusion(float baseCutoff, float occlusion01, bool gunshot, out float volumeMul)
        {
            occlusion01 = Mathf.Clamp01(occlusion01);
            float occCutoff = gunshot ? 1800f : 1400f;
            float cutoff = Mathf.Lerp(baseCutoff, Mathf.Min(baseCutoff, occCutoff), occlusion01);
            volumeMul = Mathf.Lerp(1f, gunshot ? 0.46f : 0.55f, occlusion01);
            return cutoff;
        }

        /// <summary>Chooses a simple reverb preset name cue for callers that want a space feel.</summary>
        public static AudioReverbPreset GetReverbPreset(bool indoor, bool occluded)
        {
            if (occluded && indoor) return AudioReverbPreset.StoneCorridor;
            if (occluded) return AudioReverbPreset.Room;
            if (indoor) return AudioReverbPreset.Quarry;
            return AudioReverbPreset.Plain;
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

        /// <summary>Additive helper: normalized urgency 0..1 from remaining fuse time.</summary>
        public static float Urgency01(float remaining, float duration)
        {
            duration = Mathf.Max(0.1f, duration);
            if (!float.IsFinite(remaining)) return 0f;
            return 1f - Mathf.Clamp01(remaining / duration);
        }
    }

    /// <summary>
    /// Pure tension curve for the last-10-seconds round clock music
    /// (RoundTensionMusic). Continuous at entry (10s remaining) and at the
    /// deadline (0s), so cadence/pitch/volume never jump between frames.
    /// No Unity audio objects here: testable from EditMode tests like
    /// C4BipController.IntervalFor above.
    /// </summary>
    public static class RoundTensionCurve
    {
        public const float WindowSeconds = 10f;

        public static bool InWindow(float remaining) =>
            float.IsFinite(remaining) && remaining > 0f && remaining <= WindowSeconds;

        /// <summary>0 at 10s remaining, 1 at 0s, smoothstepped in between.</summary>
        public static float Intensity(float remaining)
        {
            if (!float.IsFinite(remaining)) return 0f;
            float t = Mathf.Clamp01(1f - remaining / WindowSeconds);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Slow pulse at entry (~57 BPM) tightening to ~230 BPM at zero.</summary>
        public static float IntervalFor(float remaining)
        {
            float u = Mathf.Pow(Intensity(remaining), 1.25f);
            return Mathf.Lerp(1.05f, .26f, u);
        }

        /// <summary>Low pulse pitch; the bright tick uses a wider, higher sweep.</summary>
        public static float PitchFor(float remaining, bool bright)
        {
            float u = Intensity(remaining);
            return bright ? Mathf.Lerp(.95f, 1.65f, u) : Mathf.Lerp(.82f, 1.42f, u);
        }

        /// <summary>
        /// User volume scaled by intensity with a short entry fade, so activation
        /// at exactly 10.000s is silent and swells in over the first ~0.9s.
        /// </summary>
        public static float VolumeFor(float remaining, float userVolume)
        {
            if (!float.IsFinite(remaining) || !float.IsFinite(userVolume)) return 0f;
            float entry = Mathf.Clamp01((WindowSeconds - remaining) / .9f);
            return Mathf.Clamp01(userVolume) * Mathf.Lerp(.30f, 1f, Intensity(remaining)) * entry;
        }

        /// <summary>Bright tick layers onto beats from mid-window, off-beats near the end.</summary>
        public static bool TickOnBeat(float remaining) => Intensity(remaining) >= .50f;
        public static bool TickOffBeat(float remaining) => Intensity(remaining) >= .80f;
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
