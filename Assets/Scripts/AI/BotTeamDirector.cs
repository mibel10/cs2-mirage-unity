using System.Collections.Generic;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.AI
{
    /// <summary>
    /// Shared offline coordinator. Joined by Initialize, not by a scene component or UI.
    /// Observations are immutable positions; opposing actors never enter the planner's roster.
    /// </summary>
    public sealed class BotTeamDirector
    {
        public const int MaxRegisteredBots = RoleAssignment.MaxMembers * 2;
        private static readonly List<BotTeamDirector> Directors = new List<BotTeamDirector>(4);
        private readonly List<BotAI> bots = new List<BotAI>(MaxRegisteredBots);
        private readonly List<BotTeamMember> members = new List<BotTeamMember>(RoleAssignment.MaxMembers);
        private readonly List<Vector3> anchors = new List<Vector3>(RoleAssignment.MaxAnchors);
        private readonly RoleAssignment[] assignments = { new RoleAssignment(), new RoleAssignment() };
        private readonly Vector3[] contacts = new Vector3[2], bombPositions = new Vector3[2], loosePositions = new Vector3[2];
        private readonly float[] contactUntil = new float[2];
        private readonly float[] looseUntil = new float[2];
        private readonly bool[] knowsBomb = new bool[2], knowsLoose = new bool[2];
        private readonly Transform[] waypoints;
        private readonly GameManager game;
        private PlantedBomb bomb;
        private int round = int.MinValue, bombId, lastFrame = -1, attackSite;
        private float nextDecision, nextBombLookup;
        // Item 107: audible fake-plant ticks at a site read as contact info
        // for the CT side, so the CT rotator commits there and the T side
        // rotates the other way after the abort.
        private Vector3 plantSoundPosition;
        private float plantSoundUntil;

        private BotTeamDirector(Transform[] points, GameManager owner)
        {
            waypoints = points; game = owner;
            if (points != null)
                for (int i = 0; i < Mathf.Min(points.Length, RoleAssignment.MaxAnchors); i++)
                    if (points[i] != null && BotTeamRules.Finite(points[i].position)) anchors.Add(points[i].position);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDirectors() => Directors.Clear();

        internal static BotTeamDirector Join(BotAI bot, Transform[] points, GameManager owner)
        {
            foreach (BotTeamDirector director in Directors)
                if (director.game == owner && ReferenceEquals(director.waypoints, points))
                    return director.Register(bot) ? director : null;
            var created = new BotTeamDirector(points, owner);
            if (!created.Register(bot)) return null;
            Directors.Add(created); return created;
        }

        private bool Register(BotAI bot)
        {
            if (bots.Contains(bot)) return true;
            if (bots.Count >= MaxRegisteredBots) return false;
            bots.Add(bot); return true;
        }

        internal void Leave(BotAI bot)
        {
            bots.Remove(bot);
            if (bots.Count == 0) Directors.Remove(this);
        }

        private static int TeamIndex(BotTeam team) => team == BotTeam.CounterTerrorists ? 0 : 1;

        internal void ObserveContact(BotAI observer, Vector3 position, float now)
        {
            if (!bots.Contains(observer) || observer.Team == BotTeam.Unknown || observer.FreeForAll ||
                !observer.LocalSimulationAllowed || !BotTeamRules.ValidObservation(observer.transform.position, position,
                    observer.sightRange, now, now + BotTeamRules.MaxSharedObservationSeconds)) return;
            int team = TeamIndex(observer.Team);
            contacts[team] = position; contactUntil[team] = now + BotTeamRules.MaxSharedObservationSeconds;
        }

        internal void ObservePlantSound(Vector3 position)
        {
            if (!BotTeamRules.Finite(position)) return;
            plantSoundPosition = position;
            plantSoundUntil = Time.time + RoleAssignment.RotationHold + RoleAssignment.RotationDwell + .5f;
        }

        internal void CarrierLost(BotAI carrier, Vector3 lastFriendlyPosition)
        {
            if (carrier.Team != BotTeam.Terrorists || !carrier.isBombCarrier || !carrier.LocalSimulationAllowed ||
                !BotTeamRules.Finite(lastFriendlyPosition)) return;
            bool witnessed = false;
            foreach (BotAI ally in bots)
                if (ally != null && ally != carrier && ally.IsAliveForRadar && ally.Team == BotTeam.Terrorists &&
                    ally.CanObservePosition(lastFriendlyPosition, 18f)) { witnessed = true; break; }
            if (!witnessed) return;
            // Share a sampled position only when an active teammate has a current visible LOS.
            loosePositions[1] = lastFriendlyPosition; knowsLoose[1] = true; looseUntil[1] = Time.time + 18f;
        }

        internal bool TryGetPlan(BotAI bot, out BotTeamPlan plan)
        {
            if (bot.Team == BotTeam.Unknown || bot.FreeForAll) { plan = default; return false; }
            return assignments[TeamIndex(bot.Team)].TryGetPlan(bot.GetInstanceID(), out plan);
        }

        internal bool TryGetKnownBombPosition(BotAI bot, out Vector3 position)
        {
            if (bot.Team == BotTeam.Unknown) { position = default; return false; }
            int team = TeamIndex(bot.Team); position = bombPositions[team];
            return knowsBomb[team];
        }

        internal void Tick(float now, int frame)
        {
            if (frame == lastFrame || now < nextDecision) return;
            lastFrame = frame; nextDecision = now + RoleAssignment.DecisionInterval;
            int currentRound = game != null ? game.RoundNumber : 0;
            if (round != currentRound)
            {
                round = currentRound; attackSite = round & 1;
                for (int team = 0; team < 2; team++)
                { contactUntil[team] = 0; knowsBomb[team] = knowsLoose[team] = false; }
            }
            if (game != null) bomb = game.ActiveBomb;
            else if (now >= nextBombLookup)
            { nextBombLookup = now + 1f; bomb = Object.FindFirstObjectByType<PlantedBomb>(); }
            if (bomb != null && (bomb.IsFinished || !bomb.isAuthoritative)) bomb = null;
            int currentBomb = bomb != null ? bomb.GetInstanceID() : 0;
            if (currentBomb != bombId)
            {
                bombId = currentBomb;
                knowsBomb[0] = knowsBomb[1] = false;
                if (bomb != null) knowsLoose[0] = knowsLoose[1] = false;
            }

            bool hasLoose = game != null && game.TryGetRadarDroppedC4(out _);
            bool teamCarrier = false;
            foreach (BotAI bot in bots)
                if (bot != null && bot.IsAliveForRadar && bot.Team == BotTeam.Terrorists && bot.isBombCarrier)
                { teamCarrier = true; break; }
            if (game != null && !hasLoose && !teamCarrier)
                for (int team = 0; team < 2; team++) knowsLoose[team] = false;
            foreach (BotAI bot in bots)
            {
                if (bot == null || !bot.IsAliveForRadar || bot.FreeForAll || !bot.LocalSimulationAllowed) continue;
                bot.SetTeamObjective(bomb);
                if (bot.Team == BotTeam.Unknown) continue;
                int team = TeamIndex(bot.Team);
                // Public plant announcement provides the site, not the exact hidden device coordinates.
                // Only a visual observation, including LOS/FOV/smoke, upgrades the position to exact.
                if (bomb != null && !knowsBomb[team] && bot.CanObservePosition(bomb.transform.position, 24f))
                { bombPositions[team] = bomb.transform.position; knowsBomb[team] = true; }
                if (hasLoose && bot.Team == BotTeam.Terrorists && !knowsLoose[team] &&
                    game.TryGetRadarDroppedC4(out Vector3 dropped) && bot.CanObservePosition(dropped, 18f))
                { loosePositions[team] = dropped; knowsLoose[team] = true; looseUntil[team] = now + 18f; }
            }
            for (int team = 0; team < 2; team++)
            {
                BotTeam side = team == 0 ? BotTeam.CounterTerrorists : BotTeam.Terrorists;
                members.Clear();
                var context = new BotTeamContext { Team = side, Round = round, AttackSite = attackSite,
                    MapId = game != null && game.ActiveMap != null ? game.ActiveMap.mapId : "mirage" };
                if (game != null)
                {
                    context.HasSiteA = game.bombSiteA != null;
                    context.HasSiteB = game.CurrentGameMode != GameMode.Wingman && game.bombSiteB != null;
                    if (context.HasSiteA) context.SiteA = game.bombSiteA.position;
                    if (context.HasSiteB) context.SiteB = game.bombSiteB.position;
                }
                bool botHolding = false;
                foreach (BotAI bot in bots)
                {
                    if (bot == null || !bot.IsAliveForRadar || !bot.LocalSimulationAllowed || bot.FreeForAll || bot.Team != side) continue;
                    if (members.Count >= RoleAssignment.MaxMembers) break;
                    members.Add(new BotTeamMember { Id = bot.GetInstanceID(), Position = bot.transform.position,
                        IsCarrier = bot.isBombCarrier, Engaged = bot.HasVisibleContact, HoldingDefuse = bot.HoldingDefuse,
                        HasSmoke = bot.HasSmokeUtility, HasFlash = bot.HasFlashUtility,
                        PlantProgress = bot.isBombCarrier ? bot.CarrierPlantProgress : 0f });
                    botHolding |= bot.HoldingDefuse;
                    Transform site = bot.isBombCarrier && bot.targetBombsite != null ? bot.targetBombsite : bot.LegacyPlanSite;
                    if (site == null) continue;
                    int which = bot.targetSiteName == "B" || game != null && site == game.bombSiteB ? 1 : 0;
                    if (game != null && game.CurrentGameMode == GameMode.Wingman) which = 0;
                    if (game == null)
                    {
                        if (which == 0) { context.HasSiteA = true; context.SiteA = site.position; }
                        else { context.HasSiteB = true; context.SiteB = site.position; }
                    }
                    else if (which == 0 && !context.HasSiteA)
                    { context.HasSiteA = true; context.SiteA = site.position; }
                    else if (which == 1 && !context.HasSiteB)
                    { context.HasSiteB = true; context.SiteB = site.position; }
                    if (bot.isBombCarrier)
                    {
                        context.AttackSite = which; attackSite = which;
                        knowsLoose[team] = false;
                    }
                }
                context.HasObjectives = (context.HasSiteA || context.HasSiteB) &&
                    (game == null || game.CurrentGameMode != GameMode.Deathmatch);
                context.AttackSite = context.ValidSite(context.AttackSite);
                context.BombPlanted = bomb != null && context.HasObjectives;
                context.PlantedSite = context.ValidSite(bomb != null && bomb.siteName == "B" ? 1 : 0);
                context.KnowsBombPosition = knowsBomb[team]; context.BombPosition = bombPositions[team];
                context.KnowsLooseBomb = knowsLoose[team] && now < looseUntil[team]; context.LooseBombPosition = loosePositions[team];
                context.HasContact = contactUntil[team] > now;
                context.ContactPosition = contacts[team]; context.ContactUntil = contactUntil[team];
                if (team == 0 && now < plantSoundUntil)
                {
                    context.HasContact = true;
                    context.ContactPosition = plantSoundPosition;
                    context.ContactUntil = plantSoundUntil;
                }
                context.UrgentDefuse = bomb != null && bomb.TimeRemaining <= bomb.defuseDuration + 1.2f;
                context.HumanDefusing = team == 0 && bomb != null && bomb.IsDefusing && !botHolding &&
                    game != null && game.LocalPlayerTeam == "CT";
                assignments[team].Update(now, context, members, anchors);
            }
        }
    }
}
