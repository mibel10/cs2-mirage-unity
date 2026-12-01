using System;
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
            string json = System.Text.Encoding.UTF8.GetString(data);
            return JsonUtility.FromJson<ReconnectSnapshot>(json);
        }
    }
}