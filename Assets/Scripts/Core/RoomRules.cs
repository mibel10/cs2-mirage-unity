using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CS2Prototype.Core
{
    public enum RoomPreset { Competitive, Wingman, Casual, Practice }
    public enum RoomMatchPhase { Lobby, Freeze, Live, PostRound, MatchOver }

    /// <summary>Unranked room settings. A copy is validated at every trust boundary.</summary>
    [Serializable]
    public sealed class RoomRules
    {
        public const int Protocol = 4;
        public int protocol = Protocol;
        public RoomPreset preset;
        public string map = "mirage";
        public int teamSize = 5, startingMoney = 800, moneyCap = 16000;
        public int killReward = 300, winReward = 3250, lossReward = 1400;
        public int roundSeconds = 115, freezeSeconds = 10, buySeconds = 20, halfRounds = 12;
        public bool overtime = true, friendlyFire, requireReady = true;

        public RoomRules Copy() => (RoomRules)MemberwiseClone();
        public int Capacity => teamSize * 2;
        public GameMode Mode => preset == RoomPreset.Wingman ? GameMode.Wingman :
            preset == RoomPreset.Casual || preset == RoomPreset.Practice ? GameMode.Casual : GameMode.Competitive;

        public static RoomRules ForPreset(RoomPreset preset, string map = "mirage", bool protectedPilot = false)
        {
            var rules = new RoomRules { preset = preset, map = map };
            if (preset == RoomPreset.Wingman) { rules.teamSize = 2; rules.halfRounds = 8; rules.roundSeconds = 90; }
            if (preset == RoomPreset.Casual) { rules.startingMoney = 2000; rules.halfRounds = 8; rules.freezeSeconds = 5; }
            if (preset == RoomPreset.Practice) { rules.startingMoney = 16000; rules.roundSeconds = 300; rules.freezeSeconds = 3; }
            if (protectedPilot) rules.teamSize = 1; // Native peer verification is deliberately 1v1.
            return rules;
        }

        public static bool TryValidate(RoomRules value, int capacityLimit, out RoomRules rules, out string error)
        {
            rules = null;
            error = "Configuração de sala inválida ou incompatível.";
            if (value == null || value.protocol != Protocol || !Enum.IsDefined(typeof(RoomPreset), value.preset) ||
                !ValidMapId(value.map) || value.teamSize < 1 || value.teamSize > 5 || value.Capacity > capacityLimit ||
                value.moneyCap < 800 || value.moneyCap > 16000 || value.startingMoney < 0 || value.startingMoney > value.moneyCap ||
                value.killReward < 0 || value.killReward > 5000 || value.winReward < 0 || value.winReward > 8000 ||
                value.lossReward < 0 || value.lossReward > 8000 || value.roundSeconds < 30 || value.roundSeconds > 600 ||
                value.freezeSeconds < 0 || value.freezeSeconds > 30 || value.buySeconds < 0 || value.buySeconds > 90 ||
                value.halfRounds < 1 || value.halfRounds > 15) return false;
            rules = value.Copy();
            error = null;
            return true;
        }

        public static bool ValidMapId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 40 || value == "training") return false;
            foreach (char c in value) if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' && c != '_') return false;
            return true;
        }

        // Explicit canonical order; independent of JSON formatting, locale and object identity.
        public string Fingerprint()
        {
            string canonical = string.Join("/", protocol, (int)preset, map, teamSize, startingMoney, moneyCap,
                killReward, winReward, lossReward, roundSeconds, freezeSeconds, buySeconds, halfRounds,
                overtime ? 1 : 0, friendlyFire ? 1 : 0, requireReady ? 1 : 0);
            using (var hash = SHA256.Create())
            {
                byte[] digest = hash.ComputeHash(Encoding.UTF8.GetBytes(canonical));
                var text = new StringBuilder(24);
                for (int i = 0; i < 12; i++) text.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        public string Summary => $"{preset} · {teamSize}v{teamSize} · MR{halfRounds}\n" +
            $"Round {roundSeconds}s · freeze {freezeSeconds}s · compra +{buySeconds}s\n" +
            $"Inicial ${startingMoney} / teto ${moneyCap}\n" +
            $"Kill +${killReward} · vitória +${winReward} · derrota +${lossReward}\n" +
            $"FF {(friendlyFire ? "sim" : "não")} · OT {(overtime ? "sim" : "não")} · sala não ranqueada";
    }
}
