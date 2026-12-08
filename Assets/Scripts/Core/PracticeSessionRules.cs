using System;
using UnityEngine;

namespace CS2Prototype.Core
{
    public static class PracticeSessionRules
    {
        public static bool Allowed(bool training, bool onlineMatch, bool transportActive) =>
            training && !onlineMatch && !transportActive;
        public static bool ToolsAllowed(bool offlinePractice, bool focused, bool running, bool menuOpen, bool buyOpen) =>
            offlinePractice && focused && running && !menuOpen && !buyOpen;

        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        public static bool Bounded(Vector3 value) => Finite(value) &&
            Mathf.Abs(value.x) <= 10000f && Mathf.Abs(value.y) <= 10000f && Mathf.Abs(value.z) <= 10000f;

        public static float ObservedMilliseconds(double start, double end)
        {
            if (double.IsNaN(start) || double.IsInfinity(start) || double.IsNaN(end) || double.IsInfinity(end) || end < start)
                return 0f;
            double observed = (end - start) * 1000.0;
            return double.IsInfinity(observed) || observed > float.MaxValue ? 0f : (float)observed;
        }
    }

    [Serializable]
    public struct PracticePose
    {
        public Vector3 feet;
        public float yaw;
        public float pitch;
        public bool crouched;

        public bool IsValid => PracticeSessionRules.Bounded(feet) && PracticeSessionRules.Finite(yaw) &&
            Mathf.Abs(yaw) <= 360f && PracticeSessionRules.Finite(pitch) && Mathf.Abs(pitch) <= 88f;
    }
}
