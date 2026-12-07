using System;

namespace CS2Prototype.Multiplayer
{
    /// <summary>UI bridge for owner-only damage receipts already checked and deduplicated by the host transport.</summary>
    internal static class MirageOnlineDamageRecap
    {
        internal static event Action<float, int> Confirmed;

        // Neither HIT intents nor peer health claims belong here. Feed the actual applied health delta.
        internal static bool Report(float appliedHealth, int roundNumber)
        {
            if (appliedHealth <= 0f || float.IsNaN(appliedHealth) || float.IsInfinity(appliedHealth) ||
                appliedHealth > 500f || roundNumber < 0) return false;
            Confirmed?.Invoke(appliedHealth, roundNumber);
            return true;
        }
    }
}
