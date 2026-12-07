using System;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>Host-clock hold proof. No client timestamps or claimed progress are accepted.</summary>
    public sealed class ObjectiveHoldClock
    {
        public const double LeaseSeconds = .5;
        public int Round { get; private set; }
        public bool Plant { get; private set; }
        public string Site { get; private set; }
        public bool Active { get; private set; }
        public double StartedAt { get; private set; }
        public double LastPulseAt { get; private set; }
        private Vector3 anchor;

        public void Pulse(int round, bool plant, string site, Vector3 feet, double now, bool held, bool eligible)
        {
            if (!held || !eligible || round < 1 || (site != "A" && site != "B") || !Finite(now) || !BombInteractionRules.Finite(feet))
            { Reset(); return; }
            if (Active && now < LastPulseAt) { Reset(); return; }
            if (!Active || Round != round || Plant != plant || Site != site ||
                now - LastPulseAt > LeaseSeconds || (feet - anchor).sqrMagnitude > .35f * .35f)
            {
                Round = round; Plant = plant; Site = site; anchor = feet; StartedAt = now; Active = true;
            }
            LastPulseAt = now;
        }

        public bool IsActiveAt(double now, Vector3 feet) => Active && Finite(now) && now >= LastPulseAt &&
            now - LastPulseAt <= LeaseSeconds && BombInteractionRules.Finite(feet) && (feet - anchor).sqrMagnitude <= .35f * .35f;

        public float ProgressAt(double now) => !Active || !Finite(now) || now < LastPulseAt || now - LastPulseAt > LeaseSeconds
            ? 0 : Mathf.Clamp01((float)((now - StartedAt) / (Plant ? BombInteractionRules.PlantSeconds : BombInteractionRules.DefuseSeconds)));

        public void Reset() { Active = false; Round = 0; Site = null; }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
