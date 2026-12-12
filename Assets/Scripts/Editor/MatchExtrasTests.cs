using System;
using CS2Prototype.Core;

public static class MatchExtrasTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

#if UNITY_EDITOR
    private static void SceneContracts()
    {
        var state = new RoomMatchSnapshot { round = 4, pauseTeam = "T", pausesUsed = 2, pauseRemaining = 12.5f,
            liftHeight = 2.75f, liftUp = true };
        var copy = UnityEngine.JsonUtility.FromJson<RoomMatchSnapshot>(UnityEngine.JsonUtility.ToJson(state.Copy()));
        Check(copy.pauseTeam == "T" && copy.pausesUsed == 2 && copy.pauseRemaining == 12.5f &&
            copy.liftHeight == 2.75f && copy.liftUp, "Room snapshot preserves host clocks and lift direction");
        var root = new UnityEngine.GameObject("Arena test");
        root.transform.position = new UnityEngine.Vector3(500,0,500);
        try
        {
            var maps = MirageArenaCatalog.Extend(new[] { root.AddComponent<MapDefinition>() }, root.transform);
            foreach (string id in new[] { "torre", "expresso" })
            {
                var map = Array.Find(maps, item => item.mapId == id);
                Check(map != null, "Missing " + id);
                MirageArenaCatalog.EnsureBuilt(map);
                map.gameObject.SetActive(true);
                UnityEngine.Physics.SyncTransforms();
                Check(map.waypoints.Length > 22 && map.ctBotSpawnPoints.Length == 5 &&
                    map.tBotSpawnPoints.Length == 5, "Bot routes and spawns");
                foreach (var marker in new[] { map.ctSpawnPoint, map.tSpawnPoint, map.bombSiteA, map.bombSiteB })
                    Check(UnityEngine.Physics.Raycast(marker.position + UnityEngine.Vector3.up * .25f,
                        UnityEngine.Vector3.down, .65f), "Missing support for " + marker.name);
                if (id == "torre") Check(Math.Abs(map.bombSiteA.position.y - map.bombSiteB.position.y - MatchExtras.Top) < .001f,
                    "Lift and upper deck mismatch");
                map.gameObject.SetActive(false);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
#endif

    public static void RunAll()
    {
#if UNITY_EDITOR
        SceneContracts();
#endif
        int spent = 0;
        Check(!MatchExtras.TryPause(ref spent, "spectator", false), "Spectators cannot spend a timeout");
        Check(MatchExtras.TryPause(ref spent, "CT", false), "First timeout");
        Check(!MatchExtras.TryPause(ref spent, "T", true), "Swapping sides cannot restore a timeout");
        Check(MatchExtras.TryPause(ref spent, "CT", true), "Other team keeps its timeout");
        float host = MatchExtras.PauseSeconds;
        Check(!MatchExtras.TickPause(ref host, 12, true), "Premature host resume");
        float guest = host;
        Check(!MatchExtras.TickPause(ref guest, 20, false) && guest == 0, "Guest waits for host");
        Check(MatchExtras.TickPause(ref host, 18, true), "Host resumes at deadline");

        float height = MatchExtras.LiftStep(0, true, .75f);
        float joined = height;
        for (int i=0; i<50; i++) height = MatchExtras.LiftStep(height, true, .02f);
        Check(Math.Abs(height - MatchExtras.LiftStep(joined,true,1)) < .001f, "Mid-trip resync");
        Check(MatchExtras.LiftStep(height,true,10) == MatchExtras.Top &&
            MatchExtras.LiftStep(height,false,10) == 0, "Both landings clamp");

        var totals = new UtilityTotals();
        totals.Flash(1,1,8,true);
        totals.Flash(1,1,8,true);
        totals.Flash(1,1,9,false);
        totals.Flash(1,1,10,true);
        totals.Flash(2,1,8,true);
        totals.Applied(12,true,"HE");
        totals.Applied(3.5f,true,"Incendiary");
        totals.Applied(44,false,"HE");
        totals.Applied(10,true,"Other");
        Check(totals.Flashes == 3 && totals.Damage == 15.5f, "Team filter and per-throw deduplication");

        double now = 0;
        var time = DateTime.UtcNow;
        var session = new MatchReviewSession("clocks", "torre", false, false, () => now, time);
        session.ObserveRound(1);
        now = 50;
        session.ObserveRound(2);
        now = 53;
        session.Objective(true, "A");
        session.LocalUtility(7, "HE", 0, 0);
        session.LocalUtility(0, "Flash", 42, 6);
        session.LocalUtility(0, "Flash", 42, 6);
        now = 54;
        session.RecordLocalKill(2,"bot");
        now = 61;
        session.Objective(false,"CT");
        Check(session.TrySeal(MatchReviewEnd.Completed,2,0,true,time,out var record), "Seal journal");
        Check(record.events[2].kind == MatchReviewEventKind.Plant && record.events[2].seconds == 3 &&
            record.events[3].kind == MatchReviewEventKind.Kill && record.events[4].kind == MatchReviewEventKind.Defuse &&
            record.events[4].seconds == 11, "Round-relative timeline");
        Check(record.flashHits == 1 && record.grenadeDamage == 7, "Persist utility totals");
        var online = new MatchReviewSession("room", "torre", true, false, () => now, time);
        online.ObserveRound(1);
        online.LocalUtility(99,"HE",0,0);
        online.Objective(true,"fake");
        var final = new MatchReviewHostFinal { sessionId = "confirmed", mapId = "torre", ownerPeerId = 1,
            utilityKnown = true, grenadeDamage = 19, flashHits = 2, roundClock = true };
        final.canonicalEvents.Add(new MatchReviewEvent { round = 1, seconds = 2, kind = MatchReviewEventKind.Kill });
        Check(online.TrySeal(MatchReviewEnd.Completed,0,0,false,time,out var confirmed,final) &&
            confirmed.flashHits == 2 && confirmed.grenadeDamage == 19 && confirmed.events.Count == 2 &&
            confirmed.events[0].kind == MatchReviewEventKind.Kill, "Only host totals and events survive");
        var full = new MatchReviewSession("full-review", "torre", true, false, () => now, time);
        final.eventsTruncated = true;
        while (final.canonicalEvents.Count < MatchReviewRecord.MaxEvents)
            final.canonicalEvents.Add(new MatchReviewEvent { round = 2, seconds = 2, kind = MatchReviewEventKind.Kill });
        Check(full.TrySeal(MatchReviewEnd.Completed, 0, 0, false, time, out var bounded, final) &&
            bounded.events.Count == MatchReviewRecord.MaxEvents && bounded.eventsTruncated &&
            bounded.events[bounded.events.Count - 1].kind == MatchReviewEventKind.SessionEnded &&
            bounded.firstRound == 1 && bounded.lastRound == 2, "Full host journal preserves its terminal event and round range");
    }
}
