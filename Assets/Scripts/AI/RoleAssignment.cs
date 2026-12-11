using System.Collections.Generic;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.AI
{
    /// <summary>Bounded, deterministic team planning, independent of scenes, physics and UI.</summary>
    public sealed class RoleAssignment
    {
        public const int MaxMembers = 16, MaxAnchors = 64;
        public const float DecisionInterval = .5f, RotationDwell = 1f, RotationHold = 4f;
        private sealed class Slot
        {
            internal int Id, Lane;
            internal BotTeamRole Role;
            internal int Site = -1;
            internal BotTeamPhase Phase;
            internal Vector3 Destination;
            internal bool HasDestination;
            internal float DestinationUntil;
            internal BotTeamPlan Plan;
        }

        private readonly List<BotTeamMember> roster = new List<BotTeamMember>(MaxMembers);
        private readonly List<Slot> slots = new List<Slot>(MaxMembers);
        private readonly List<Vector3> reserved = new List<Vector3>(MaxMembers);
        private readonly BotTeamRole[] roles = new BotTeamRole[MaxMembers];
        private readonly int[] sites = new int[MaxMembers];
        private float nextDecision, pendingSince, rotationUntil;
        private int round = int.MinValue, pendingSite = -1, rotationSite = -1, defuserId;
        private BotTeam team;
        // Item 107 fake plant: 0 none, 1 going, 2 planting, 3 aborted (rotate
        // to the other site), 4 converted to a real plant (CT contact seen).
        private const int FakeGoing = 1, FakePlanting = 2, FakeAborted = 3, FakeConverted = 4;
        private int fakePhase, fakeSite, currentObjectiveSite;
        // Item 102 execute utility designation for this decision tick.
        private int utilityThrowerId, utilityFlashId;
        private Vector3 utilityStand, utilityTarget, flashStand, flashTarget;
        public int RebuildCount { get; private set; }
        public int MemberCount => roster.Count;
        public int RotationSite => rotationSite;

        public bool TryGetPlan(int id, out BotTeamPlan plan)
        {
            foreach (Slot slot in slots)
                if (slot.Id == id) { plan = slot.Plan; return true; }
            plan = default; return false;
        }

        public bool Update(float now, BotTeamContext context, IReadOnlyList<BotTeamMember> members, IReadOnlyList<Vector3> anchors)
        {
            if (!BotTeamRules.Finite(now) || now < nextDecision) return false;
            nextDecision = now + DecisionInterval;
            if (round != context.Round || team != context.Team)
            {
                round = context.Round; team = context.Team; slots.Clear(); defuserId = 0;
                pendingSite = rotationSite = -1; rotationUntil = 0;
                fakePhase = 0; fakeSite = 0; currentObjectiveSite = 0;
            }
            context.HasSiteA &= BotTeamRules.Finite(context.SiteA);
            context.HasSiteB &= BotTeamRules.Finite(context.SiteB);
            context.HasObjectives &= context.HasSiteA || context.HasSiteB;
            context.KnowsBombPosition &= BotTeamRules.Finite(context.BombPosition);
            context.KnowsLooseBomb &= BotTeamRules.Finite(context.LooseBombPosition);
            context.HasContact &= BotTeamRules.Finite(context.ContactPosition) && BotTeamRules.Finite(context.ContactUntil);
            roster.Clear(); reserved.Clear();
            if (members != null)
                for (int i = 0; i < Mathf.Min(members.Count, MaxMembers); i++)
                {
                    BotTeamMember member = members[i];
                    if (member.Id == 0 || !BotTeamRules.Finite(member.Position) || Contains(member.Id)) continue;
                    roster.Add(member);
                }
            roster.Sort((a, b) => a.Id.CompareTo(b.Id));
            for (int i = slots.Count - 1; i >= 0; i--)
                if (!Contains(slots[i].Id)) slots.RemoveAt(i);
            foreach (BotTeamMember member in roster)
                if (FindSlot(member.Id) == null)
                {
                    int lane = 0;
                    while (LaneUsed(lane)) lane++;
                    slots.Add(new Slot { Id = member.Id, Lane = lane });
                }
            for (int i = 0; i < roster.Count; i++) { roles[i] = BotTeamRole.None; sites[i] = context.ValidSite(0); }
            UpdateRotation(now, context);
            UpdateFakePlant(now, context);
            AssignRoles(context);
            DesignateUtility(context);
            RebuildCount++;
            for (int i = 0; i < roster.Count; i++) BuildDestination(i, now, context, anchors);
            return true;
        }

        private bool Contains(int id)
        {
            foreach (BotTeamMember member in roster) if (member.Id == id) return true;
            return false;
        }
        private Slot FindSlot(int id)
        {
            foreach (Slot slot in slots) if (slot.Id == id) return slot;
            return null;
        }

        private bool LaneUsed(int lane)
        {
            foreach (Slot slot in slots) if (slot.Lane == lane) return true;
            return false;
        }

        private void UpdateRotation(float now, BotTeamContext context)
        {
            int candidate = -1;
            if (context.HasContact && context.ContactUntil > now && BotTeamRules.Finite(context.ContactPosition))
            {
                float a = context.HasSiteA ? (context.SiteA - context.ContactPosition).sqrMagnitude : float.PositiveInfinity;
                float b = context.HasSiteB ? (context.SiteB - context.ContactPosition).sqrMagnitude : float.PositiveInfinity;
                if (Mathf.Min(a, b) <= 22f * 22f) candidate = a <= b ? 0 : 1;
            }
            if (candidate != pendingSite) { pendingSite = candidate; pendingSince = now; }
            if (candidate >= 0 && now - pendingSince >= RotationDwell && now >= rotationUntil && candidate != rotationSite)
            { rotationSite = candidate; rotationUntil = now + RotationHold; }
            if (candidate < 0 && now >= rotationUntil) rotationSite = -1;
        }

        // Item 107: deterministic per-round fake plant. The carrier heads to
        // the attacked site and starts planting; once the plant is partially
        // done (>= FakePlantAbortProgress) with no CT contact info near that
        // site, the plant aborts and the whole T side rotates to the other
        // site. If a fresh CT contact near the fake site exists instead, the
        // fake converts into a real plant (no rotation).
        private void UpdateFakePlant(float now, BotTeamContext context)
        {
            int carrier = -1;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].IsCarrier) { carrier = i; break; }
            if (fakePhase == 0)
            {
                if (context.Team == BotTeam.Terrorists && carrier >= 0 && !context.BombPlanted &&
                    context.HasObjectives && context.HasSiteA && context.HasSiteB &&
                    BotTeamRules.ShouldFakePlant(context.Round))
                {
                    fakeSite = context.ValidSite(context.AttackSite);
                    fakePhase = FakeGoing;
                }
                return;
            }
            if (carrier < 0) { fakePhase = FakeConverted; return; } // carrier lost: no fake this round
            if (fakePhase == FakeGoing && roster[carrier].PlantProgress > .001f) fakePhase = FakePlanting;
            if (fakePhase != FakePlanting || roster[carrier].PlantProgress < BotTeamRules.FakePlantAbortProgress) return;
            Vector3 sitePos = context.SitePosition(fakeSite);
            bool ctNear = context.HasContact && context.ContactUntil > now &&
                BotTeamRules.Finite(context.ContactPosition) &&
                (sitePos - context.ContactPosition).sqrMagnitude <= 22f * 22f;
            fakePhase = ctNear ? FakeConverted : FakeAborted;
        }

        // Item 102: designate one Support bot carrying a smoke as the execute
        // thrower (registered lineup for this map/site) and the Entry bot
        // carrying a flash as the entry-flash thrower.
        private void DesignateUtility(BotTeamContext c)
        {
            utilityThrowerId = utilityFlashId = 0;
            utilityStand = utilityTarget = flashStand = flashTarget = default;
            if (c.Team != BotTeam.Terrorists || c.BombPlanted || !c.HasObjectives) return;
            int site = currentObjectiveSite;
            Vector3 sitePos = c.SitePosition(site);
            for (int i = 0; i < roster.Count; i++)
            {
                if (roles[i] == BotTeamRole.Support && roster[i].HasSmoke && !roster[i].IsCarrier &&
                    BotUtilitySpots.TryResolve(c.MapId, site, UtilityType.Smoke, sitePos, roster[i].Position,
                        out Vector3 stand, out Vector3 target, out _))
                { utilityThrowerId = roster[i].Id; utilityStand = stand; utilityTarget = target; break; }
            }
            for (int i = 0; i < roster.Count; i++)
            {
                if (roles[i] == BotTeamRole.Entry && roster[i].HasFlash &&
                    BotUtilitySpots.TryResolve(c.MapId, site, UtilityType.Flash, sitePos, roster[i].Position,
                        out Vector3 stand, out Vector3 target, out _))
                { utilityFlashId = roster[i].Id; flashStand = stand; flashTarget = target; break; }
            }
        }

        private int Assign(BotTeamRole role, int site, bool preserve = true)
        {
            if (preserve)
                for (int i = 0; i < roster.Count; i++)
                {
                    Slot slot = FindSlot(roster[i].Id);
                    if (roles[i] == BotTeamRole.None && slot.Role == role && slot.Site == site)
                    { roles[i] = role; sites[i] = site; return i; }
                }
            for (int i = 0; i < roster.Count; i++)
                if (roles[i] == BotTeamRole.None) { roles[i] = role; sites[i] = site; return i; }
            return -1;
        }

        private void AssignRoles(BotTeamContext c)
        {
            if (!c.HasObjectives || c.Team == BotTeam.Unknown)
            {
                for (int i = 0; i < roster.Count; i++) roles[i] = BotTeamRole.Skirmisher;
                return;
            }
            int objectiveSite = c.ValidSite(c.BombPlanted ? c.PlantedSite : c.AttackSite);
            // Item 107: while faking, the attacked site is the fake one; after
            // the abort the whole side rotates to the other site.
            if (!c.BombPlanted && fakePhase == FakeAborted) objectiveSite = fakeSite == 0 ? 1 : 0;
            else if (!c.BombPlanted && fakePhase != 0 && fakePhase != FakeConverted) objectiveSite = c.ValidSite(fakeSite);
            currentObjectiveSite = objectiveSite;
            if (c.BombPlanted && c.Team == BotTeam.CounterTerrorists)
            {
                int elected = ElectDefuser(c);
                if (elected >= 0) { roles[elected] = BotTeamRole.Defuser; sites[elected] = objectiveSite; }
                Assign(BotTeamRole.Entry, objectiveSite);
                Assign(BotTeamRole.Support, objectiveSite);
            }
            else if (c.Team == BotTeam.Terrorists)
            {
                for (int i = 0; i < roster.Count; i++)
                    if (!c.BombPlanted && roster[i].IsCarrier)
                    { roles[i] = BotTeamRole.Carrier; sites[i] = objectiveSite; break; }
                bool carrier = false;
                for (int i = 0; i < roster.Count; i++) carrier |= roles[i] == BotTeamRole.Carrier;
                if (!c.BombPlanted && !carrier && c.KnowsLooseBomb)
                {
                    int nearest = Nearest(c.LooseBombPosition, false);
                    for (int i = 0; i < roster.Count; i++)
                        if (FindSlot(roster[i].Id).Role == BotTeamRole.RecoverBomb && nearest >= 0 &&
                            Vector3.Distance(roster[i].Position, c.LooseBombPosition) <=
                            Vector3.Distance(roster[nearest].Position, c.LooseBombPosition) + 5f) { nearest = i; break; }
                    if (nearest >= 0) { roles[nearest] = BotTeamRole.RecoverBomb; sites[nearest] = objectiveSite; }
                }
                if (!c.BombPlanted) Assign(BotTeamRole.Entry, objectiveSite);
                Assign(BotTeamRole.Support, objectiveSite);
            }
            else
            {
                Assign(BotTeamRole.Defender, c.ValidSite(0));
                if (c.HasSiteA && c.HasSiteB) Assign(BotTeamRole.Defender, 1);
                Assign(BotTeamRole.Rotator, rotationSite >= 0 ? rotationSite : c.ValidSite(0));
                Assign(BotTeamRole.Support, rotationSite >= 0 ? rotationSite : c.ValidSite(1));
            }
            for (int i = 0; i < roster.Count; i++)
                if (roles[i] == BotTeamRole.None)
                { roles[i] = BotTeamRole.Cover; sites[i] = c.Team == BotTeam.Terrorists || c.BombPlanted ? objectiveSite : c.ValidSite(i % 2); }
        }

        private int Nearest(Vector3 target, bool skipEngaged)
        {
            int best = -1; float distance = float.PositiveInfinity;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roles[i] != BotTeamRole.None || skipEngaged && roster[i].Engaged) continue;
                float d = Vector3.Distance(roster[i].Position, target);
                if (d < distance) { best = i; distance = d; }
            }
            return best;
        }

        private int ElectDefuser(BotTeamContext c)
        {
            Vector3 target = c.KnowsBombPosition ? c.BombPosition : c.SitePosition(c.ValidSite(c.PlantedSite));
            int incumbent = -1;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].Id == defuserId || roster[i].HoldingDefuse)
                {
                    incumbent = i;
                    if (roster[i].HoldingDefuse) { defuserId = roster[i].Id; return i; }
                }
            if (c.HumanDefusing) { defuserId = 0; return -1; }
            int candidate = Nearest(target, !c.UrgentDefuse);
            if (candidate < 0) candidate = Nearest(target, false);
            if (incumbent >= 0 && (!roster[incumbent].Engaged || c.UrgentDefuse) &&
                (candidate < 0 || Vector3.Distance(roster[incumbent].Position, target) <=
                    Vector3.Distance(roster[candidate].Position, target) + 5f)) candidate = incumbent;
            defuserId = candidate >= 0 ? roster[candidate].Id : 0;
            return candidate;
        }

        private void BuildDestination(int index, float now, BotTeamContext c, IReadOnlyList<Vector3> anchors)
        {
            BotTeamMember member = roster[index]; Slot slot = FindSlot(member.Id);
            BotTeamRole role = roles[index]; int site = sites[index];
            BotTeamPhase phase = !c.HasObjectives ? BotTeamPhase.Patrol : c.BombPlanted ?
                c.Team == BotTeam.CounterTerrorists ? BotTeamPhase.Retake : BotTeamPhase.PostPlant :
                role == BotTeamRole.RecoverBomb ? BotTeamPhase.Recover :
                c.Team == BotTeam.Terrorists ? BotTeamPhase.Attack : BotTeamPhase.Defend;
            if (role == BotTeamRole.Skirmisher)
            {
                slot.Role = role; slot.Phase = phase; slot.Site = site; slot.HasDestination = false;
                slot.Plan = new BotTeamPlan(role, phase, default, default, false, false, slot.Lane, site, RebuildCount);
                return;
            }
            Vector3 objective = c.BombPlanted && c.KnowsBombPosition ? c.BombPosition : c.SitePosition(site);
            // Persistent lanes, not a random angle each decision. All destinations remain sampled values.
            Vector3 arc = Quaternion.Euler(0, slot.Lane * 137.508f, 0) * Vector3.forward;
            Vector3 desired = objective + arc * (c.BombPlanted ? 7f : 6f);
            Vector3 look = objective + arc * 16f;
            bool exact = role == BotTeamRole.Defuser || role == BotTeamRole.Carrier || role == BotTeamRole.RecoverBomb ||
                member.Id == utilityThrowerId || member.Id == utilityFlashId;
            bool hold = role == BotTeamRole.Cover || role == BotTeamRole.Defender || role == BotTeamRole.Rotator ||
                c.BombPlanted && role == BotTeamRole.Support;
            if (exact) desired = role == BotTeamRole.RecoverBomb ? c.LooseBombPosition : objective;
            if (role == BotTeamRole.Entry) { desired = objective + arc * 2.5f; look = objective; }
            if (role == BotTeamRole.Carrier || role == BotTeamRole.Support)
            {
                for (int i = 0; i < roster.Count; i++)
                    if (roles[i] == BotTeamRole.Entry)
                    {
                        Vector3 approach = objective - roster[i].Position; approach.y = 0;
                        if (approach.sqrMagnitude > 64f && (member.Position - objective).sqrMagnitude > 49f)
                        {
                            // Carrier follows the entry; support stays behind and offset to trade, not on its feet.
                            Vector3 right = Vector3.Cross(Vector3.up, approach.normalized);
                            desired = roster[i].Position - approach.normalized * (role == BotTeamRole.Carrier ? 3f : 4.5f) +
                                right * (role == BotTeamRole.Carrier ? 1.5f : -2.5f);
                        }
                        look = objective; break;
                    }
            }
            if (role == BotTeamRole.Rotator && rotationSite < 0 && c.HasSiteA && c.HasSiteB)
                desired = Vector3.Lerp(c.SiteA, c.SiteB, .5f);
            // Item 102: designated throwers go to the lineup stand point; the
            // carrier-follow offset above must not move them off it.
            if (member.Id == utilityThrowerId) { desired = utilityStand; look = utilityTarget; }
            else if (member.Id == utilityFlashId) { desired = flashStand; look = flashTarget; }
            if (c.HasContact && c.ContactUntil > now && BotTeamRules.Finite(c.ContactPosition))
            {
                look = c.ContactPosition;
                if (role == BotTeamRole.Rotator && rotationSite >= 0) desired = c.SitePosition(rotationSite) + arc * 5f;
            }
            bool changed = slot.Role != role || slot.Phase != phase || slot.Site != site;
            bool canMove = changed || !slot.HasDestination || now >= slot.DestinationUntil &&
                (slot.Destination - desired).sqrMagnitude > (exact ? 2.25f : 16f);
            if (canMove)
            {
                slot.Destination = exact ? desired : SelectAnchor(desired, anchors, reserved, slot.Id);
                slot.DestinationUntil = now + (hold ? 3f : 1.25f);
                slot.HasDestination = BotTeamRules.Finite(slot.Destination);
            }
            if (slot.HasDestination) reserved.Add(slot.Destination);
            slot.Role = role; slot.Phase = phase; slot.Site = site;
            bool isThrower = member.Id == utilityThrowerId, isFlasher = member.Id == utilityFlashId;
            slot.Plan = new BotTeamPlan(role, phase, slot.Destination, look, slot.HasDestination,
                hold, slot.Lane, site, RebuildCount,
                slot.HasDestination && (isThrower || isFlasher),
                isThrower ? utilityTarget : isFlasher ? flashTarget : default,
                isFlasher ? UtilityType.Flash : UtilityType.Smoke,
                role == BotTeamRole.Carrier && (fakePhase == FakeGoing || fakePhase == FakePlanting));
        }

        private Vector3 SelectAnchor(Vector3 desired, IReadOnlyList<Vector3> anchors, List<Vector3> occupied, int ownId)
        {
            Vector3 best = desired; float score = float.PositiveInfinity;
            if (anchors == null) return best;
            for (int i = 0; i < Mathf.Min(anchors.Count, MaxAnchors); i++)
            {
                Vector3 point = anchors[i];
                // Keep authored floor identity. Movement still performs full support/clearance checks.
                if (!BotTeamRules.Finite(point) || Mathf.Abs(point.y - desired.y) > 1.8f ||
                    (point - desired).sqrMagnitude > 18f * 18f) continue;
                float cost = (point - desired).sqrMagnitude;
                foreach (Vector3 used in occupied)
                    if ((used - point).sqrMagnitude < 12.25f) cost += 1000f;
                foreach (Slot other in slots)
                    if (other.Id != ownId && other.HasDestination && (other.Destination - point).sqrMagnitude < 12.25f)
                        cost += 1000f;
                if (cost < score) { score = cost; best = point; }
            }
            return best;
        }
    }
}
