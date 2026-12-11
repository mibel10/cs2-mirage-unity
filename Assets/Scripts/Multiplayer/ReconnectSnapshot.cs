using System;
using System.Text;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    [Serializable]
    public class ReconnectSnapshot
    {
        public int roundNumber;
        public int ctScore;
        public int tScore;
        public float timeRemaining;
        public bool isFreeze;
        public bool isWarmup;
        public int bombCarrierPeerId;
        public bool bombPlanted;
        public Vector3 bombPosition;
        public string bombSite;
        public float bombTimeRemaining;
        public float playerHealth;
        public float playerArmor;
        public string serializedInventory;

        public byte[] ToBytes()
        {
            // Placeholder delta serialization; real implementation would use binary writer.
            return System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(this));
        }

        public static ReconnectSnapshot FromBytes(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 8192) return null;
            string json;
            try { json = new UTF8Encoding(false, true).GetString(data); }
            catch (DecoderFallbackException) { return null; }
            ReconnectSnapshot snapshot;
            try { snapshot = JsonUtility.FromJson<ReconnectSnapshot>(json); }
            catch (Exception) { return null; }
            if (snapshot == null || !IsValidSnapshot(snapshot)) return null;
            return snapshot;
        }

        private static bool IsValidSnapshot(ReconnectSnapshot s) =>
            s.roundNumber >= 0 && s.roundNumber <= 100000 &&
            s.ctScore >= 0 && s.ctScore <= 1000 && s.tScore >= 0 && s.tScore <= 1000 &&
            IsFiniteInRange(s.timeRemaining, 0f, 86400f) &&
            IsFiniteInRange(s.bombTimeRemaining, 0f, 86400f) &&
            IsFiniteInRange(s.playerHealth, 0f, 1000f) && IsFiniteInRange(s.playerArmor, 0f, 1000f) &&
            s.bombCarrierPeerId >= -1 && s.bombCarrierPeerId <= 100 &&
            IsFiniteInRange(s.bombPosition.x, -10000f, 10000f) &&
            IsFiniteInRange(s.bombPosition.y, -10000f, 10000f) &&
            IsFiniteInRange(s.bombPosition.z, -10000f, 10000f) &&
            (s.bombSite == null || s.bombSite.Length <= 64) &&
            (s.serializedInventory == null || s.serializedInventory.Length <= 8192);

        private static bool IsFiniteInRange(float value, float min, float max) =>
            float.IsFinite(value) && value >= min && value <= max;
    }
}