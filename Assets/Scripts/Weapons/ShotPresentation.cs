using UnityEngine;

namespace CS2Prototype.Weapons
{
    /// <summary>Game-only firing feel: aim direction, screen punch and model pose are independent.</summary>
    internal static class ShotPresentation
    {
        internal static int SequenceAfter(float elapsed, float reset, int sequence) =>
            elapsed >= reset ? 0 : sequence;

        internal static int RecoveredSequence(float elapsed, float reset, float cadence, int sequence, WeaponFireMode mode)
        {
            if (sequence <= 0 || elapsed >= reset) return 0;
            if (mode == WeaponFireMode.SemiAuto) return sequence;
            float grace = Mathf.Min(reset, Mathf.Max(.015f, cadence * 1.50f));
            if (elapsed <= grace) return sequence;
            return Mathf.Clamp(Mathf.CeilToInt(sequence * (1f - Mathf.InverseLerp(grace, reset, elapsed))), 1, sequence);
        }

        internal static float RecoveredBloom(float stored, float elapsed, float recoveryRate, float cadence)
        {
            // One cadence is not a full pause. Start recovery between shots,
            // then keep recovering even after the authored spray index has reset.
            float grace = Mathf.Min(.065f, Mathf.Max(.018f, cadence * .48f));
            return Mathf.Max(0f, stored - Mathf.Max(0f, elapsed - grace) * recoveryRate);
        }

        internal static float Spread(WeaponDefinition weapon, bool settledScope, bool grounded, bool crouched,
            float moveFactor, float bloom)
        {
            float initial = weapon.hasScope && !settledScope ? weapon.unscopedSpread : weapon.standingSpread;
            if (grounded && crouched) initial *= weapon.crouchSpreadMultiplier;
            float movement = grounded ? Mathf.Clamp01(moveFactor) * weapon.moveSpreadPenalty : weapon.airSpreadPenalty;
            // Scoped rifles feel tighter when settled but still punish movement hard.
            if (settledScope && weapon.hasScope)
                movement *= .35f;
            return Mathf.Max(0f, initial + movement + bloom);
        }

        internal static Vector2 Pattern(WeaponDefinition weapon, int sequence)
        {
            if (sequence <= 0) return Vector2.zero;
            if (weapon.sprayPattern != null && weapon.sprayPattern.Length > 0)
                return weapon.sprayPattern[Mathf.Min(sequence, weapon.sprayPattern.Length - 1)];

            float t = Mathf.Min(sequence, 30);
            float pitch = 1f - Mathf.Exp(-.18f * t);
            // Unsprayed sidearms settle after each deliberate shot. Other tools
            // get a deterministic, model-specific sway instead of random drift.
            float pitchGain = weapon.isAutomatic ? 1.9f : weapon.hasScope ? 1.15f : .86f;
            float phase = .31f * (int)weapon.id;
            float yaw = Mathf.Sin(t * .50f + phase) * Mathf.Clamp01(t * .21f);
            float horizontal = weapon.isAutomatic ? 1.8f : weapon.slot == WeaponSlot.Secondary ? 1.15f : 1.35f;
            return new Vector2(yaw * weapon.recoilYawVariance * horizontal, pitch * weapon.recoilPitch * pitchGain);
        }

        internal static float AddedBloom(WeaponDefinition weapon, int sequence, WeaponFireMode mode)
        {
            float lengthFactor = sequence <= 0 ? .76f : sequence <= 2 ? 1f : 1.18f;
            float modeFactor = mode == WeaponFireMode.Fanning ? 1.25f : mode == WeaponFireMode.Burst ? .91f : 1f;
            float classFactor = weapon.hasScope ? 1.2f : weapon.slot == WeaponSlot.Secondary ? .92f : 1f;
            return weapon.recoilBloomPerShot * lengthFactor * modeFactor * classFactor;
        }

        internal static float ScopeEase(float from, float to, float normalizedTime)
        {
            float t = Mathf.Clamp01(normalizedTime);
            // Slightly snappier than pure smoothstep for a CS-like zoom feel.
            float eased = t * t * (3f - 2f * t);
            eased = Mathf.Lerp(eased, 1f - Mathf.Pow(1f - t, 3f), .35f);
            return Mathf.Lerp(from, to, eased);
        }
    }
}
