using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace CS2Prototype.Core
{
    public enum MatchReviewOrigin { LocalObserved, OwnerConfirmedOnline }
    public enum MatchReviewEnd { Completed, LeftSession, Disconnected, Replaced, ApplicationQuit, Interrupted }
    public enum MatchReviewEventKind { RoundObserved, DamageDealt, DamageReceived, Kill, Death, HostDamageReceipt, SessionEnded, Plant, Defuse }

    [Serializable]
    public sealed class MatchReviewEvent
    {
        public MatchReviewEventKind kind;
        public int round;
        public float seconds, health;
        public string detail;
    }

    [Serializable]
    public sealed class MatchReviewDeath
    {
        public int round;
        public float seconds;
        public Vector3 localPosition;
        public string callout;
    }

    [Serializable]
    public sealed class MatchReviewRecord
    {
        public const int SchemaVersion = 1;
        public const int MaxEvents = 256;
        public const int MaxDeaths = 128;
        public int version = SchemaVersion;
        public string sessionId, hostSessionId, mapId, startedUtc, endedUtc;
        public MatchReviewOrigin origin;
        public MatchReviewEnd end;
        public bool terminal, startedLate, eventsTruncated, deathsTruncated;
        public bool utilityKnown, roundClock;
        public int flashHits;
        public float grenadeDamage;
        public bool scoreKnown, killsKnown, deathsKnown, damageDealtKnown, damageReceivedKnown;
        public bool damageDealtComplete;
        public int ctScore, tScore, kills, deaths, firstRound, lastRound, confirmedReceipts;
        public float damageDealt, damageReceived, durationSeconds;
        public List<MatchReviewEvent> events = new List<MatchReviewEvent>();
        public List<MatchReviewEvent> canonicalEvents = new List<MatchReviewEvent>();
        public List<MatchReviewDeath> ownDeaths = new List<MatchReviewDeath>();
        public bool IsPartial => end != MatchReviewEnd.Completed || startedLate || !scoreKnown ||
            !killsKnown || !deathsKnown || !damageDealtComplete || !damageReceivedKnown || eventsTruncated || deathsTruncated;

        public MatchReviewRecord Copy() => JsonUtility.FromJson<MatchReviewRecord>(JsonUtility.ToJson(this));
    }

    /// <summary>Trusted transport integration DTO. Not a client request and not a network parser.
    /// The network owner must authenticate the terminal host message and bind its match/owner first.
    /// Unknown fields MUST remain false; never fill missing metrics with zero.</summary>
    [Serializable]
    public sealed class MatchReviewHostFinal
    {
        public string sessionId, mapId;
        public int ownerPeerId;
        public bool utilityKnown, roundClock, eventsTruncated;
        public int flashHits;
        public float grenadeDamage;
        public bool scoreKnown, killsKnown, deathsKnown, damageDealtKnown, damageReceivedKnown;
        public int ctScore, tScore, kills, deaths;
        public float damageDealt, damageReceived;
        public List<MatchReviewEvent> canonicalEvents = new List<MatchReviewEvent>();
        public List<MatchReviewDeath> ownDeaths = new List<MatchReviewDeath>();

        public bool IsValid()
        {
            if (!MatchReviewText.ValidTotal(grenadeDamage) || flashHits < 0 || !MatchReviewText.IsId(sessionId) || !MatchReviewText.IsId(mapId) || ownerPeerId < 0 ||
                ctScore < 0 || tScore < 0 || ctScore > 512 || tScore > 512 || kills < 0 || kills > 100000 ||
                deaths < 0 || deaths > 100000 || !MatchReviewText.ValidTotal(damageDealt) ||
                !MatchReviewText.ValidTotal(damageReceived) || canonicalEvents == null || canonicalEvents.Count > MatchReviewRecord.MaxEvents ||
                ownDeaths == null || ownDeaths.Count > MatchReviewRecord.MaxDeaths) return false;
            if (ownDeaths.Count > 0 && (!deathsKnown || ownDeaths.Count > deaths)) return false;
            foreach (var item in canonicalEvents)
                if (item == null || !Enum.IsDefined(typeof(MatchReviewEventKind), item.kind) || item.kind == MatchReviewEventKind.SessionEnded ||
                    item.round < 0 || item.round > 10000 || !CrosshairProfile.IsFinite(item.seconds) || item.seconds < 0 || item.seconds > 604800 ||
                    !MatchReviewText.ValidTotal(item.health) || (item.detail?.Length ?? 0) > 80) return false;
            foreach (var point in ownDeaths)
                if (!MatchReviewText.ValidDeath(mapId, point)) return false;
            return true;
        }
    }

    public static class MatchReviewText
    {
        public static string Plain(string text, int max = 80)
        {
            if (string.IsNullOrEmpty(text)) return "—";
            var result = new StringBuilder(Math.Min(max, text.Length));
            foreach (char c in text)
            {
                if (result.Length >= max) break;
                if (!char.IsControl(c) && c != '<' && c != '>') result.Append(c);
            }
            return result.Length == 0 ? "—" : result.ToString();
        }
        public static bool IsId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 96) return false;
            foreach (char c in value) if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') &&
                !(c >= '0' && c <= '9') && c != '-' && c != '_' && c != '.') return false;
            return true;
        }
        public static bool ValidTotal(float value) => CrosshairProfile.IsFinite(value) && value >= 0 && value <= 10000000;
        public static bool ValidDeath(string mapId, MatchReviewDeath death) => death != null && death.round > 0 &&
            death.round <= 10000 && CrosshairProfile.IsFinite(death.seconds) && death.seconds >= 0 && death.seconds <= 604800 &&
            MapCallouts.Finite(death.localPosition) && death.localPosition.y >= -64 && death.localPosition.y <= 128 &&
            MapCallouts.LocalRadarBounds(mapId).Contains(new Vector2(death.localPosition.x, death.localPosition.z));
    }
}
