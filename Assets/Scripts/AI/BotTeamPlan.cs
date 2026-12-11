using System;
using CS2Prototype.Core;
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
        // Execute utility (item 102): when set, Destination is the thrower stand
        // point of a registered lineup and UtilityTarget is where the grenade
        // must land. The bot solves the arc itself; nothing teleports.
        public readonly bool HasUtilityTarget, FakePlant;
        public readonly Vector3 UtilityTarget;
        public readonly UtilityType UtilityKind;

        public BotTeamPlan(BotTeamRole role, BotTeamPhase phase, Vector3 destination, Vector3 lookAt,
            bool hasDestination, bool holdPosition, int lane, int site, int revision)
            : this(role, phase, destination, lookAt, hasDestination, holdPosition, lane, site, revision,
                false, default, UtilityType.Smoke, false) { }

        public BotTeamPlan(BotTeamRole role, BotTeamPhase phase, Vector3 destination, Vector3 lookAt,
            bool hasDestination, bool holdPosition, int lane, int site, int revision,
            bool hasUtilityTarget, Vector3 utilityTarget, UtilityType utilityKind, bool fakePlant)
        {
            Role = role; Phase = phase; Destination = destination; LookAt = lookAt;
            HasDestination = hasDestination; HoldPosition = holdPosition;
            Lane = lane; Site = site; Revision = revision;
            HasUtilityTarget = hasUtilityTarget; UtilityTarget = utilityTarget;
            UtilityKind = utilityKind; FakePlant = fakePlant;
        }
    }

    // Only friendly roster state enters the role planner. No enemy Transform/health/pose is accepted.
    public struct BotTeamMember
    {
        public int Id;
        public Vector3 Position;
        public bool IsCarrier, Engaged, HoldingDefuse;
        // Item 102/107 friendly state the planner may rely on.
        public bool HasSmoke, HasFlash;
        public float PlantProgress;
    }

    public struct BotTeamContext
    {
        public BotTeam Team;
        public int Round, AttackSite, PlantedSite;
        public string MapId;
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

        // Item 107: fake plant happens on a deterministic subset of rounds
        // (hash of the round number only, never per-frame randomness):
        // round*2654435761 mod 3 == 0, i.e. rounds 3, 6, 9, ...
        public const float FakePlantAbortProgress = .55f;
        public static bool ShouldFakePlant(int round) =>
            round > 0 && unchecked((uint)round * 2654435761u) % 3u == 0u;
    }

    /// <summary>
    /// Authored execute lineup (item 102), expressed relative to a bombsite so
    /// the same mechanism works on any map: the thrower stands on the approach
    /// side of the site at <see cref="StandDistance"/> metres (the side the
    /// thrower is actually approaching from), and the grenade must land at the
    /// near edge of the site (<see cref="TargetInset"/> toward the thrower,
    /// <see cref="TargetUp"/> above the floor). To cover a new map, append its
    /// spots here under its GameManager mapId; unregistered maps simply get
    /// no designated execute throw (planner falls back to plain entries).
    /// Site transforms in CS2Prototype.unity are identity-rotated, so offsets
    /// are applied on world axes.
    /// </summary>
    public readonly struct BotUtilitySpot
    {
        public readonly string Id, MapId;
        public readonly int Site; // 0 = A, 1 = B
        public readonly UtilityType Utility;
        public readonly float StandDistance, TargetInset, TargetUp;

        public BotUtilitySpot(string id, string mapId, int site, UtilityType utility,
            float standDistance, float targetInset, float targetUp)
        {
            Id = id; MapId = mapId; Site = site; Utility = utility;
            StandDistance = standDistance; TargetInset = targetInset; TargetUp = targetUp;
        }
    }

    public static class BotUtilitySpots
    {
        // Mirage (mapId "mirage", Assets/Scenes/CS2Prototype.unity): A entry
        // smoke/flash and B entry smoke/flash, thrown from the approach side.
        private static readonly BotUtilitySpot[] Spots =
        {
            new BotUtilitySpot("mirage_a_entry_smoke", "mirage", 0, UtilityType.Smoke, 8f, 1f, .35f),
            new BotUtilitySpot("mirage_a_entry_flash", "mirage", 0, UtilityType.Flash, 7f, .5f, 2.4f),
            new BotUtilitySpot("mirage_b_entry_smoke", "mirage", 1, UtilityType.Smoke, 8f, 1f, .35f),
            new BotUtilitySpot("mirage_b_entry_flash", "mirage", 1, UtilityType.Flash, 7f, .5f, 2.4f),
            // Other maps (vertigo/cache/training): register spots the same way.
        };

        public static bool TryResolve(string mapId, int site, UtilityType utility, Vector3 sitePosition,
            Vector3 throwerApproachPosition, out Vector3 standPosition, out Vector3 targetPosition, out string spotId)
        {
            standPosition = targetPosition = default; spotId = null;
            if (string.IsNullOrEmpty(mapId) || !BotTeamRules.Finite(sitePosition) ||
                !BotTeamRules.Finite(throwerApproachPosition)) return false;
            foreach (BotUtilitySpot spot in Spots)
            {
                if (spot.Site != site || spot.Utility != utility ||
                    !string.Equals(spot.MapId, mapId, StringComparison.OrdinalIgnoreCase)) continue;
                Vector3 approach = throwerApproachPosition - sitePosition; approach.y = 0f;
                Vector3 dir = approach.sqrMagnitude > .25f ? approach.normalized : Vector3.forward;
                standPosition = sitePosition + dir * spot.StandDistance;
                standPosition.y = sitePosition.y;
                targetPosition = sitePosition + dir * spot.TargetInset + Vector3.up * spot.TargetUp;
                spotId = spot.Id;
                return BotTeamRules.Finite(standPosition) && BotTeamRules.Finite(targetPosition);
            }
            return false;
        }
    }

    /// <summary>
    /// Pure ballistic solver for bot utility throws (item 102). GrenadeBehavior
    /// integrates gravity only (no drag), so for a chosen flight time T the
    /// launch velocity is exact: v_h = dh/T, v_y = (dy + g*T^2/2)/T. The solver
    /// picks the T whose launch speed is closest to the hand-throw speed.
    /// </summary>
    public static class BotBallistics
    {
        public static bool TrySolve(Vector3 origin, Vector3 target, float speed, float gravity,
            out Vector3 velocity, out float flightTime)
        {
            velocity = default; flightTime = 0f;
            if (!BotTeamRules.Finite(origin) || !BotTeamRules.Finite(target) ||
                !BotTeamRules.Finite(speed) || !BotTeamRules.Finite(gravity) ||
                speed <= 0f || gravity <= 0f) return false;
            Vector3 delta = target - origin;
            float bestError = float.PositiveInfinity; Vector3 best = default; float bestT = 0f;
            for (float t = .45f; t <= 2.2f; t += .01f)
            {
                var candidate = new Vector3(delta.x / t, (delta.y + .5f * gravity * t * t) / t, delta.z / t);
                float error = Mathf.Abs(candidate.magnitude - speed);
                if (error >= bestError) continue;
                bestError = error; best = candidate; bestT = t;
            }
            if (!BotTeamRules.Finite(best) || bestError > speed * .2f) return false;
            velocity = best; flightTime = bestT; return true;
        }

        /// <summary>Drag-free trajectory point; mirrors GrenadeBehavior integration.</summary>
        public static Vector3 Simulate(Vector3 origin, Vector3 velocity, float time, float gravity)
        {
            if (!BotTeamRules.Finite(origin) || !BotTeamRules.Finite(velocity) ||
                !BotTeamRules.Finite(time) || !BotTeamRules.Finite(gravity)) return origin;
            return origin + velocity * time + Vector3.down * (.5f * gravity * time * time);
        }
    }
}
