using System;
using System.Text;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    [Serializable]
    public class ReconnectSnapshot
    {
        public const int CurrentSchemaVersion = 2;
        public const int MaxSerializedBytes = 8192;

        // Schema/ordering metadata (optional for legacy payloads).
        public int schemaVersion = CurrentSchemaVersion;
        public int sequence;
        public long serverUnixTimeMs;
        public string mapId;
        public string matchSessionId;
        public int localPeerId = -1;
        public string playerTeam;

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
        public Vector3 playerPosition;
        public float playerYaw;
        public string serializedInventory;

        public bool HasBombState => bombPlanted || bombCarrierPeerId >= 0 || bombTimeRemaining > 0f;

        public byte[] ToBytes()
        {
            ReconnectSnapshot normalized = Normalize(Clone());
            return Encoding.UTF8.GetBytes(JsonUtility.ToJson(normalized));
        }

        public static ReconnectSnapshot FromBytes(byte[] data)
        {
            if (!TryDecode(data, out ReconnectSnapshot snapshot, out _))
                return null;
            return snapshot;
        }

        public static bool TryDecode(byte[] data, out ReconnectSnapshot snapshot, out string reason)
        {
            snapshot = null;
            if (data == null || data.Length == 0) { reason = "empty"; return false; }
            if (data.Length > MaxSerializedBytes) { reason = "too_large"; return false; }

            string json;
            try { json = new UTF8Encoding(false, true).GetString(data); }
            catch (DecoderFallbackException) { reason = "invalid_utf8"; return false; }

            ReconnectSnapshot decoded;
            try { decoded = JsonUtility.FromJson<ReconnectSnapshot>(json); }
            catch (Exception) { reason = "invalid_json"; return false; }

            if (decoded == null) { reason = "null"; return false; }
            decoded = Normalize(decoded);
            if (!IsValidSnapshot(decoded, out reason)) return false;
            snapshot = decoded;
            return true;
        }

        public ReconnectSnapshot Clone()
        {
            return new ReconnectSnapshot
            {
                schemaVersion = schemaVersion,
                sequence = sequence,
                serverUnixTimeMs = serverUnixTimeMs,
                mapId = mapId,
                matchSessionId = matchSessionId,
                localPeerId = localPeerId,
                playerTeam = playerTeam,
                roundNumber = roundNumber,
                ctScore = ctScore,
                tScore = tScore,
                timeRemaining = timeRemaining,
                isFreeze = isFreeze,
                isWarmup = isWarmup,
                bombCarrierPeerId = bombCarrierPeerId,
                bombPlanted = bombPlanted,
                bombPosition = bombPosition,
                bombSite = bombSite,
                bombTimeRemaining = bombTimeRemaining,
                playerHealth = playerHealth,
                playerArmor = playerArmor,
                playerPosition = playerPosition,
                playerYaw = playerYaw,
                serializedInventory = serializedInventory
            };
        }

        public static ReconnectSnapshot Normalize(ReconnectSnapshot s)
        {
            if (s == null) return null;
            if (s.schemaVersion <= 0) s.schemaVersion = 1;
            if (s.schemaVersion > CurrentSchemaVersion) s.schemaVersion = CurrentSchemaVersion;
            if (s.sequence < 0) s.sequence = 0;
            if (s.serverUnixTimeMs < 0) s.serverUnixTimeMs = 0;
            s.mapId = NormalizeId(s.mapId, 64);
            s.matchSessionId = NormalizeId(s.matchSessionId, 64);
            s.playerTeam = NormalizeTeam(s.playerTeam);
            s.bombSite = NormalizeBombSite(s.bombSite);
            if (!IsFinite(s.playerYaw)) s.playerYaw = 0f;
            s.playerYaw = Mathf.Repeat(s.playerYaw, 360f);
            if (!IsFiniteVector(s.playerPosition)) s.playerPosition = Vector3.zero;
            if (!IsFiniteVector(s.bombPosition)) s.bombPosition = Vector3.zero;
            if (!IsFinite(s.timeRemaining)) s.timeRemaining = 0f;
            if (!IsFinite(s.bombTimeRemaining)) s.bombTimeRemaining = 0f;
            if (!IsFinite(s.playerHealth)) s.playerHealth = 0f;
            if (!IsFinite(s.playerArmor)) s.playerArmor = 0f;
            s.timeRemaining = Mathf.Clamp(s.timeRemaining, 0f, 86400f);
            s.bombTimeRemaining = Mathf.Clamp(s.bombTimeRemaining, 0f, 86400f);
            s.playerHealth = Mathf.Clamp(s.playerHealth, 0f, 1000f);
            s.playerArmor = Mathf.Clamp(s.playerArmor, 0f, 1000f);
            s.roundNumber = Mathf.Clamp(s.roundNumber, 0, 100000);
            s.ctScore = Mathf.Clamp(s.ctScore, 0, 1000);
            s.tScore = Mathf.Clamp(s.tScore, 0, 1000);
            if (s.localPeerId < -1) s.localPeerId = -1;
            if (s.bombCarrierPeerId < -1) s.bombCarrierPeerId = -1;
            if (s.bombCarrierPeerId > 100) s.bombCarrierPeerId = -1;
            if (s.serializedInventory != null && s.serializedInventory.Length > MaxSerializedBytes)
                s.serializedInventory = s.serializedInventory.Substring(0, MaxSerializedBytes);
            return s;
        }

        public bool IsCompatibleWith(string expectedMapId, string expectedSessionId, int expectedLocalPeerId = -1)
        {
            if (!string.IsNullOrEmpty(expectedMapId) && !string.IsNullOrEmpty(mapId) &&
                !string.Equals(expectedMapId, mapId, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrEmpty(expectedSessionId) && !string.IsNullOrEmpty(matchSessionId) &&
                !string.Equals(expectedSessionId, matchSessionId, StringComparison.Ordinal))
                return false;
            if (expectedLocalPeerId > 0 && localPeerId > 0 && expectedLocalPeerId != localPeerId)
                return false;
            return true;
        }

        public bool IsNewerThan(ReconnectSnapshot other)
        {
            if (other == null) return true;
            if (sequence > 0 && other.sequence > 0) return sequence > other.sequence;
            if (serverUnixTimeMs > 0 && other.serverUnixTimeMs > 0) return serverUnixTimeMs >= other.serverUnixTimeMs;
            if (roundNumber != other.roundNumber) return roundNumber > other.roundNumber;
            return true;
        }

        public static bool IsValidSnapshot(ReconnectSnapshot s) => IsValidSnapshot(s, out _);

        private static bool IsValidSnapshot(ReconnectSnapshot s, out string reason)
        {
            reason = null;
            if (s == null) { reason = "null"; return false; }
            if (s.schemaVersion < 1 || s.schemaVersion > CurrentSchemaVersion) { reason = "schema"; return false; }
            if (s.roundNumber < 0 || s.roundNumber > 100000) { reason = "round"; return false; }
            if (s.ctScore < 0 || s.ctScore > 1000 || s.tScore < 0 || s.tScore > 1000) { reason = "score"; return false; }
            if (!IsFiniteInRange(s.timeRemaining, 0f, 86400f)) { reason = "time"; return false; }
            if (!IsFiniteInRange(s.bombTimeRemaining, 0f, 86400f)) { reason = "bomb_time"; return false; }
            if (!IsFiniteInRange(s.playerHealth, 0f, 1000f) || !IsFiniteInRange(s.playerArmor, 0f, 1000f)) { reason = "player_state"; return false; }
            if (s.bombCarrierPeerId < -1 || s.bombCarrierPeerId > 100) { reason = "bomb_carrier"; return false; }
            if (!IsFiniteInRange(s.bombPosition.x, -10000f, 10000f) ||
                !IsFiniteInRange(s.bombPosition.y, -10000f, 10000f) ||
                !IsFiniteInRange(s.bombPosition.z, -10000f, 10000f)) { reason = "bomb_position"; return false; }
            if (!IsFiniteInRange(s.playerPosition.x, -10000f, 10000f) ||
                !IsFiniteInRange(s.playerPosition.y, -10000f, 10000f) ||
                !IsFiniteInRange(s.playerPosition.z, -10000f, 10000f)) { reason = "player_position"; return false; }
            if (!IsFinite(s.playerYaw) || s.playerYaw < 0f || s.playerYaw > 360.01f) { reason = "player_yaw"; return false; }
            if (s.bombSite != null && s.bombSite.Length > 64) { reason = "bomb_site"; return false; }
            if (s.mapId != null && s.mapId.Length > 64) { reason = "map"; return false; }
            if (s.matchSessionId != null && s.matchSessionId.Length > 64) { reason = "session"; return false; }
            if (s.playerTeam != null && !(s.playerTeam == "CT" || s.playerTeam == "T")) { reason = "team"; return false; }
            if (s.localPeerId < -1 || s.localPeerId > 100) { reason = "peer"; return false; }
            if (s.serializedInventory != null && s.serializedInventory.Length > MaxSerializedBytes) { reason = "inventory"; return false; }
            return true;
        }

        private static string NormalizeId(string value, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string trimmed = value.Trim();
            if (trimmed.Length > maxLen) trimmed = trimmed.Substring(0, maxLen);
            return trimmed;
        }

        private static string NormalizeTeam(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string trimmed = value.Trim().ToUpperInvariant();
            return (trimmed == "CT" || trimmed == "T") ? trimmed : null;
        }

        private static string NormalizeBombSite(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "A";
            string trimmed = value.Trim().ToUpperInvariant();
            if (trimmed.Length > 64) trimmed = trimmed.Substring(0, 64);
            return trimmed == "B" ? "B" : trimmed == "A" ? "A" : trimmed;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool IsFiniteVector(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);

        private static bool IsFiniteInRange(float value, float min, float max) =>
            IsFinite(value) && value >= min && value <= max;
    }
}