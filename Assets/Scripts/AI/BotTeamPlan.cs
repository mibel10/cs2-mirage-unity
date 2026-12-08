using System;
using UnityEngine;

namespace CS2Prototype.AI
{
    public enum BotTeam { Unknown, CounterTerrorists, Terrorists }
    public enum BotTeamRole { None, Entry, Support, Cover, Defender, Rotator, Carrier, Defuser, RecoverBomb, Skirmisher }
    public enum BotTeamPhase { Patrol, Attack, Defend, Recover, Retake, PostPlant }

    /// <summary>A sampled intention, never a reference to an enemy or a moving hidden target.</summary>
    public readonly struct BotTeamPlan
    {
        public readonly BotTeamRole Role;
        public readonly BotTeamPhase Phase;
        public readonly Vector3 Destination, LookAt;
        public readonly bool HasDestination, HoldPosition;
        public readonly int Lane, Site, Revision;

        public BotTeamPlan(BotTeamRole role, BotTeamPhase phase, Vector3 destination, Vector3 lookAt,
            bool hasDestination, bool holdPosition, int lane, int site, int revision)
        {
            Role = role; Phase = phase; Destination = destination; LookAt = lookAt;
            HasDestination = hasDestination; HoldPosition = holdPosition;
            Lane = lane; Site = site; Revision = revision;
        }
    }

    // Only friendly roster state enters the role planner. No enemy Transform/health/pose is accepted.
    public struct BotTeamMember
    {
        public int Id;
        public Vector3 Position;
        public bool IsCarrier, Engaged, HoldingDefuse;
    }

    public struct BotTeamContext
    {
        public BotTeam Team;
        public int Round, AttackSite, PlantedSite;
        public bool HasObjectives, HasSiteA, HasSiteB, BombPlanted, KnowsBombPosition, KnowsLooseBomb;
        public bool HumanDefusing, UrgentDefuse, HasContact;
        public Vector3 SiteA, SiteB, BombPosition, LooseBombPosition, ContactPosition;
        public float ContactUntil;

        public Vector3 SitePosition(int site) => site == 1 && HasSiteB ? SiteB : SiteA;
        public int ValidSite(int site) => site == 1 && HasSiteB ? 1 : HasSiteA ? 0 : 1;
    }

    public static class BotTeamRules
    {
        public const float MaxSharedObservationSeconds = 3.5f;
        public static BotTeam FromName(string value) => value != null && value.StartsWith("CT_", StringComparison.Ordinal)
            ? BotTeam.CounterTerrorists : value != null && value.StartsWith("T_", StringComparison.Ordinal)
                ? BotTeam.Terrorists : BotTeam.Unknown;
        public static BotTeam FromTeam(string value) => value == "CT" ? BotTeam.CounterTerrorists :
            value == "T" ? BotTeam.Terrorists : BotTeam.Unknown;
        public static BotTeam Opposite(BotTeam team) => team == BotTeam.CounterTerrorists ? BotTeam.Terrorists :
            team == BotTeam.Terrorists ? BotTeam.CounterTerrorists : BotTeam.Unknown;

        public static bool AreOpponents(BotTeam self, BotTeam other, bool freeForAll, int selfId, int otherId) =>
            selfId != otherId && (freeForAll || self != BotTeam.Unknown && other != BotTeam.Unknown && self != other);

        // No opt-in for host bots: replication/authority must exist before this policy can be changed.
        public static bool AllowsLocalSimulation(bool onlineMatch, bool activeTransport) => !onlineMatch && !activeTransport;
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);

        /// <summary>Bounds a teammate's remembered sample; it does not assert current visibility.</summary>
        public static bool ValidObservation(Vector3 observer, Vector3 sample, float range, float now, float expiresAt)
        {
            if (!Finite(observer) || !Finite(sample) || !Finite(range) || !Finite(now) || !Finite(expiresAt) ||
                range <= 0f || expiresAt < now || expiresAt - now > MaxSharedObservationSeconds) return false;
            return (sample - observer).sqrMagnitude <= range * range;
        }
    }
}
