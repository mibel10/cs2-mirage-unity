using System;
using System.Collections.Generic;
using CS2Prototype.AI;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only pure regressions for offline team assignment and bounded navigation helpers.</summary>
public static class BotTeamTests
{
    private static int passed;

    [MenuItem("CS2 Prototype/Run Bot Team Tests")]
    public static void RunAll()
    {
        passed = 0;
        TestTeamIdentityAndOnlineGate(); TestRolesAndObjectiveRotation(); TestAssignmentHysteresis();
        TestRoleRotationAfterLoss(); TestDestinationHysteresis(); TestPerceptionBounds();
        TestPathBudget(); TestFiniteAndEnemyFiltering();
        Debug.Log($"[BotTeamTests] {passed} PASSED, 0 FAILED.");
    }

    private static void Check(bool valid, string name)
    {
        if (!valid) throw new Exception("[BotTeamTests] FAIL: " + name);
        passed++;
    }

    private static BotTeamMember Member(int id, float x, float z, bool carrier = false, bool engaged = false)
        => new BotTeamMember { Id = id, Position = new Vector3(x, 0, z), IsCarrier = carrier, Engaged = engaged };

    private static BotTeamContext Sites(bool bombPlanted = false)
        => new BotTeamContext
        {
            Team = BotTeam.CounterTerrorists, Round = 2, AttackSite = 0, PlantedSite = 1,
            HasObjectives = true, HasSiteA = true, HasSiteB = true,
            SiteA = new Vector3(0, 0, 0), SiteB = new Vector3(20, 0, 0), BombPlanted = bombPlanted,
            BombPosition = new Vector3(20, 0, 0), KnowsBombPosition = bombPlanted
        };

    private static void TestTeamIdentityAndOnlineGate()
    {
        Check(BotTeamRules.FromName("CT_Bot_1") == BotTeam.CounterTerrorists, "Explicit CT identity");
        Check(BotTeamRules.FromName("T_Bot_1") == BotTeam.Terrorists, "Explicit T identity");
        Check(BotTeamRules.AreOpponents(BotTeam.CounterTerrorists, BotTeam.Terrorists, false, 1, 2), "Opposing teams targetable");
        Check(!BotTeamRules.AreOpponents(BotTeam.CounterTerrorists, BotTeam.CounterTerrorists, false, 1, 2), "Allies never targetable");
        Check(!BotTeamRules.AllowsLocalSimulation(true, true), "Online transport never enables local bot simulation");
        Check(BotTeamRules.AllowsLocalSimulation(false, false), "Offline simulation remains available");
    }

    private static void TestRolesAndObjectiveRotation()
    {
        var assignment = new RoleAssignment();
        var members = new List<BotTeamMember> { Member(1, -4, 0, true), Member(2, -2, 1), Member(3, -2, -1), Member(4, -1, 3), Member(5, -1, -3) };
        var anchors = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(3, 0, 3), new Vector3(-3, 0, -3), new Vector3(20, 0, 0) };
        BotTeamContext t = Sites(); t.Team = BotTeam.Terrorists;
        Check(assignment.Update(0, t, members, anchors), "Initial T assignment");
        var roles = new HashSet<BotTeamRole>(); var destinations = new HashSet<Vector3>();
        for (int i = 1; i <= 5; i++)
            if (assignment.TryGetPlan(i, out BotTeamPlan plan)) { roles.Add(plan.Role); if (plan.HasDestination) destinations.Add(plan.Destination); }
        Check(roles.Contains(BotTeamRole.Carrier), "Carrier role assigned");
        Check(roles.Contains(BotTeamRole.Entry), "Entry role assigned");
        Check(roles.Contains(BotTeamRole.Support), "Support role assigned");
        Check(destinations.Count >= 3, "Team destinations are dispersed");
    }

    private static void TestAssignmentHysteresis()
    {
        var assignment = new RoleAssignment();
        var members = new List<BotTeamMember> { Member(1, 0, 0), Member(2, 3, 0), Member(3, -3, 0) };
        var anchors = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(20, 0, 0) };
        BotTeamContext context = Sites(); context.HasContact = true; context.ContactPosition = context.SiteB; context.ContactUntil = 10;
        Check(assignment.Update(0, context, members, anchors), "Hysteresis baseline");
        Check(assignment.RotationSite < 0, "Contact does not rotate immediately");
        Check(assignment.Update(1.1f, context, members, anchors), "Hysteresis dwell elapsed");
        Check(assignment.RotationSite == 1, "Rotation selects observed site after dwell");
    }

    private static void TestRoleRotationAfterLoss()
    {
        var assignment = new RoleAssignment();
        var members = new List<BotTeamMember> { Member(11, 0, 0), Member(12, 4, 0), Member(13, 8, 0), Member(14, 12, 0) };
        var anchors = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(20, 0, 0) };
        BotTeamContext context = Sites(true); context.UrgentDefuse = true;
        Check(assignment.Update(0, context, members, anchors), "Initial defuser election");
        int firstDefuser = -1; int initialDefuserCount = 0;
        for (int i = 0; i < members.Count; i++)
            if (assignment.TryGetPlan(members[i].Id, out BotTeamPlan plan) && plan.Role == BotTeamRole.Defuser) { firstDefuser = members[i].Id; initialDefuserCount++; }
        Check(initialDefuserCount == 1, "Exactly one initial defuser");
        members.RemoveAll(member => member.Id == firstDefuser);
        Check(assignment.Update(1, context, members, anchors), "Reassignment after defuser loss");
        int replacementCount = 0;
        for (int i = 0; i < members.Count; i++)
            if (assignment.TryGetPlan(members[i].Id, out BotTeamPlan plan) && plan.Role == BotTeamRole.Defuser) replacementCount++;
        Check(replacementCount == 1, "Exactly one replacement defuser");
    }

    private static void TestDestinationHysteresis()
    {
        var assignment = new RoleAssignment();
        var members = new List<BotTeamMember> { Member(21, -4, 0, true), Member(22, -2, 1), Member(23, -2, -1) };
        var anchors = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(4, 0, 4), new Vector3(-4, 0, -4) };
        BotTeamContext context = Sites(); context.Team = BotTeam.Terrorists;
        Check(assignment.Update(0, context, members, anchors), "Destination baseline");
        Check(assignment.TryGetPlan(21, out BotTeamPlan before), "Carrier baseline plan");
        Check(assignment.Update(.6f, context, members, anchors), "Destination stable tick");
        Check(assignment.TryGetPlan(21, out BotTeamPlan after) && before.Destination == after.Destination,
            "Destination hysteresis prevents oscillation");
        Check(!assignment.Update(.8f, context, members, anchors), "Decision cadence is bounded");
    }

    private static void TestPerceptionBounds()
    {
        Check(BotTeamRules.ValidObservation(Vector3.zero, new Vector3(4, 0, 0), 5, 1, 3), "Visible sample within range");
        Check(!BotTeamRules.ValidObservation(Vector3.zero, new Vector3(6, 0, 0), 5, 1, 3), "Out-of-range sample rejected");
        Check(!BotTeamRules.ValidObservation(Vector3.zero, new Vector3(1, 0, 0), 5, 1, 5), "Long-lived hidden sample rejected");
        Check(!BotTeamRules.ValidObservation(Vector3.zero, new Vector3(float.NaN, 0, 0), 5, 1, 3), "Non-finite sample rejected");
    }

    private static void TestPathBudget()
    {
        var budget = new BotPathBudget(2, 3);
        Check(budget.TryPlan(7) && budget.TryPlan(7) && !budget.TryPlan(7), "Plan budget is hard bounded");
        Check(budget.TryGeometry(7) && budget.TryGeometry(7) && budget.TryGeometry(7) && !budget.TryGeometry(7), "Geometry budget is hard bounded");
        Check(budget.TryPlan(8) && budget.PlansUsed == 1 && budget.GeometryUsed == 0, "Budget resets per frame");
    }

    private static void TestFiniteAndEnemyFiltering()
    {
        Check(!BotTeamRules.Finite(new Vector3(float.NaN, 0, 0)), "Non-finite observation rejected");
        Check(!BotTeamRules.Finite(new Vector3(0, float.PositiveInfinity, 0)), "Infinite destination rejected");
        Check(BotTeamRules.AreOpponents(BotTeam.Unknown, BotTeam.Terrorists, true, 1, 2), "FFA retains observed candidate policy");
        Check(!BotTeamRules.AreOpponents(BotTeam.Unknown, BotTeam.Terrorists, false, 1, 2), "Unknown team never receives hidden target access");
    }
}
