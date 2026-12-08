using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CS2Prototype.Core;
using CS2Prototype.UI;
using UnityEditor;
using UnityEngine;

/// <summary>Batch entry: -executeMethod MatchReviewTests.RunAll. Uses only memory/unique temporary
/// fixture files; never reads/writes the user's competitive profile or live review journal.</summary>
public static class MatchReviewTests
{
    private static int _passed;
    private static readonly DateTime Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    [MenuItem("CS2 Prototype/Tests/Match Review and Save Isolation")]
    public static void RunAll()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Execute as regressões fora de Play Mode.");
        _passed = 0;
        TestLocalObservations();
        TestOnlineUnknownsAndTerminal();
        TestLimitsAndCopies();
        TestReviewGatesAndRecap();
        TestStoresAndRankNormalization();
        Debug.Log($"[MatchReviewTests] {_passed} PASSED, 0 FAILED; production saves untouched.");
    }

    private static MatchReviewRecord Completed(string id = "fixture")
    {
        var session = new MatchReviewSession(id, "reactor", false, false, () => 0, Epoch);
        session.ObserveRound(1);
        session.TrySeal(MatchReviewEnd.Completed, 13, 4, true, Epoch, out var result);
        return result;
    }

    private static void TestLocalObservations()
    {
        double time = 10;
        var session = new MatchReviewSession("local-observed", "reactor", false, false, () => time, Epoch);
        Check(session.ObserveRound(1) && !session.ObserveRound(1), "Round observation is not duplicated");
        Check(session.RecordLocalDamage(1, 12.5f, false, "Bot") && session.RecordLocalDamage(1, 87.5f, false, "Bot"), "Actual applied PV accepted");
        Check(session.RecordLocalDamage(1, 30, true, "Bot") && !session.RecordLocalDamage(1, float.NaN, true, "Bot"), "Damage is finite and observed");
        Check(!session.RecordConfirmedReceipt(1, 45), "Local session does not mix network receipts");
        session.RecordLocalKill(1, "Bot"); time = 18.25;
        session.RecordLocalDeath(1, new Vector3(0, 5.1f, 2), "Bot / AK");
        Check(session.TrySeal(MatchReviewEnd.Completed, 13, 4, true, Epoch.AddSeconds(8.25), out var result), "Local terminal snapshot created");
        Check(result.damageDealt == 100 && result.damageReceived == 30 && result.kills == 1 && result.deaths == 1,
            "Review retains actual damage, kill and death totals");
        Check(result.ownDeaths.Count == 1 && result.ownDeaths[0].callout == "A · superior" && result.durationSeconds == 8.25f,
            "Death records real local position/height/time");
        Check(!result.IsPartial && result.scoreKnown && result.damageDealtComplete, "Full local coverage labelled only from beginning");
        Check(!session.RecordLocalDamage(1, 100, false, "Bot") && !session.RecordLocalDeath(1, Vector3.zero, "Bot") &&
            !session.TrySeal(MatchReviewEnd.Completed, 0, 0, true, Epoch, out _), "Sealed session rejects late damage/deaths and duplicate finals");
        var partial = new MatchReviewSession("late-local", "mirage", false, true, () => 0, Epoch);
        partial.ObserveRound(8);
        partial.TrySeal(MatchReviewEnd.LeftSession, 5, 3, false, Epoch, out var abandoned);
        Check(abandoned.IsPartial && abandoned.startedLate && !abandoned.scoreKnown && !abandoned.killsKnown &&
            !abandoned.deathsKnown && !abandoned.damageDealtKnown && !abandoned.damageReceivedKnown && abandoned.end == MatchReviewEnd.LeftSession,
            "Abandon/late join is partial, never a fabricated full match");
    }

    private static void TestOnlineUnknownsAndTerminal()
    {
        var session = new MatchReviewSession("owner-receipts", "reactor", true, false, () => 0, Epoch);
        session.ObserveRound(3);
        Check(!session.RecordLocalDamage(3, 100, false, "Bot") && !session.RecordLocalKill(3, "Bot") &&
            !session.RecordLocalDeath(3, Vector3.zero, "Bot"), "Online never trusts local damage/kills/deaths");
        Check(session.RecordConfirmedReceipt(3, 25.5f) && !session.RecordConfirmedReceipt(2, 25) &&
            !session.RecordConfirmedReceipt(3, float.PositiveInfinity), "Only finite current-round confirmed PV receipts");
        Check(!session.TrySeal(MatchReviewEnd.Completed, 13, 1, true, Epoch, out _), "No online completion without terminal host summary");
        Check(session.TrySeal(MatchReviewEnd.Disconnected, 0, 0, false, Epoch, out var partial), "Interrupted online observation is preserved");
        Check(partial.damageDealt == 25.5f && partial.damageDealtKnown && !partial.damageDealtComplete &&
            !partial.killsKnown && !partial.deathsKnown && !partial.damageReceivedKnown && partial.ownDeaths.Count == 0,
            "HP_APPLIED does not invent hits, targets, deaths or full coverage");

        var finalSession = new MatchReviewSession("host-final", "reactor", true, true, () => 0, Epoch);
        finalSession.ObserveRound(3); finalSession.RecordConfirmedReceipt(3, 25);
        var host = new MatchReviewHostFinal { sessionId = "host-match-id", mapId = "reactor", ownerPeerId = 3,
            scoreKnown = true, ctScore = 13, tScore = 8, killsKnown = true, kills = 8, deathsKnown = true, deaths = 2,
            damageDealtKnown = true, damageDealt = 432.5f, damageReceivedKnown = true, damageReceived = 91,
            canonicalEvents = new List<MatchReviewEvent> { new MatchReviewEvent { kind = MatchReviewEventKind.Kill,
                round = 2, seconds = 8, detail = "host-confirmed owner kill" } },
            ownDeaths = new List<MatchReviewDeath> { new MatchReviewDeath { round = 2, seconds = 5, localPosition = new Vector3(0, .1f, 2) } } };
        Check(host.IsValid(), "Bounded host final DTO validates");
        Check(finalSession.TrySeal(MatchReviewEnd.Completed, 0, 0, false, Epoch, out var final, host), "Host-authenticated integration final accepted by model");
        Check(final.sessionId == host.sessionId && final.damageDealt == 432.5f && final.damageReceived == 91 &&
            final.kills == 8 && final.deaths == 2 && final.damageDealtComplete && final.damageReceivedKnown,
            "Host totals replace partial receipts, absent fields stay unavailable");
        Check(final.events.Count == 2 && final.canonicalEvents.Count == 1 && final.events[0].kind == MatchReviewEventKind.Kill &&
            final.events[1].kind == MatchReviewEventKind.SessionEnded,
            "Canonical host-confirmed events replace receipts and retain the terminal marker");
        Check(final.ownDeaths.Count == 1 && final.deathsTruncated && final.ownDeaths[0].callout == "B · inferior",
            "Only supplied owner death points are presented; missing points remain explicit");
        host.ownDeaths[0].localPosition = Vector3.one * 999;
        Check(final.ownDeaths[0].localPosition.x == 0, "Final detached from mutable transport DTO");
        Check(!host.IsValid(), "Out-of-map final positions are rejected");
    }

    private static void TestLimitsAndCopies()
    {
        var session = new MatchReviewSession("bounded", "mirage", false, false, () => 0, Epoch);
        session.ObserveRound(1);
        for (int i = 0; i < 400; i++) session.RecordLocalDamage(1, 1, false, "Bot");
        for (int i = 0; i < 150; i++) session.RecordLocalDeath(1, new Vector3(25, .1f, -10), "Bot");
        session.TrySeal(MatchReviewEnd.Completed, 13, 0, true, Epoch, out var record);
        Check(record.events.Count == MatchReviewRecord.MaxEvents && record.eventsTruncated && record.damageDealt == 400,
            "Bounded event details do not truncate ordinary totals");
        Check(record.ownDeaths.Count == MatchReviewRecord.MaxDeaths && record.deathsTruncated && record.deaths == 150,
            "Spatial death list bounded independently from real death count");
        var memory = new MatchReviewStore(null);
        Check(memory.Add(record) && !memory.Add(record), "Journal duplicate protection");
        record.damageDealt = 999;
        Check(memory.Get(0).damageDealt == 400, "Store detaches caller snapshots");
        var copy = memory.Get(0); copy.ownDeaths.Clear();
        Check(memory.Get(0).ownDeaths.Count == MatchReviewRecord.MaxDeaths, "Reading cannot mutate journal state");
        for (int i = 0; i < 20; i++) memory.Add(Completed("bounded-" + i));
        Check(memory.Count == MatchReviewStore.MaxRecords && memory.Get(0).sessionId == "bounded-19", "Journal retains only latest twelve terminal sessions");
        var live = Completed(); live.terminal = false;
        Check(!memory.Add(live), "Live review data is never persisted");
    }

    private static void TestReviewGatesAndRecap()
    {
        foreach (GameManager.LocalRoundPhase phase in Enum.GetValues(typeof(GameManager.LocalRoundPhase)))
            Check(MatchReviewCollector.CanPresent(phase) == (phase == GameManager.LocalRoundPhase.Idle || phase == GameManager.LocalRoundPhase.MatchOver),
                "Presentation gate excludes live/freeze/spectator/post-round/hold / " + phase);
        var fixture = new GameObject("MatchReviewUiFixture", typeof(RectTransform));
        try
        {
            var graphicObject = new GameObject("Death map", typeof(RectTransform), typeof(CanvasRenderer), typeof(MatchReviewDeathMap));
            graphicObject.transform.SetParent(fixture.transform, false);
            var graphic = graphicObject.GetComponent<MatchReviewDeathMap>();
            var record = Completed(); record.terminal = false;
            Check(!graphic.Bind(record), "Spatial renderer rejects non-terminal data");
            record.terminal = true;
            record.deaths = 2;
            record.ownDeaths.Add(new MatchReviewDeath { round = 1, seconds = 0, localPosition = new Vector3(0, 0, 2) });
            record.ownDeaths.Add(new MatchReviewDeath { round = 1, seconds = 0, localPosition = new Vector3(0, 5, 2) });
            Check(graphic.Bind(record), "Spatial renderer accepts a bounded terminal snapshot");
            graphic.SetFloor(-1); Check(graphic.VisibleDeathCount == 1, "Lower death separate from overlapping A");
            graphic.SetFloor(0); Check(graphic.VisibleDeathCount == 1, "Upper A death separate from B");

            var extras = fixture.AddComponent<MirageHudExtras>();
            var recapObject = new GameObject("Death recap", typeof(RectTransform), typeof(CanvasGroup));
            recapObject.transform.SetParent(fixture.transform, false);
            var group = recapObject.GetComponent<CanvasGroup>();
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Text));
            textObject.transform.SetParent(recapObject.transform, false);
            Set(extras, "_recapPanel", group); Set(extras, "_recap", textObject.GetComponent<UnityEngine.UI.Text>());
            Set(extras, "_layer", (RectTransform)fixture.transform); Set(extras, "_nextProbe", float.MaxValue);
            var friends = (UnityEngine.UI.Text[])Get(extras, "_friends");
            for (int i = 0; i < friends.Length; i++)
            {
                var friend = new GameObject("Unused teammate", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Text));
                friend.transform.SetParent(fixture.transform, false); friends[i] = friend.GetComponent<UnityEngine.UI.Text>();
            }
            Invoke(extras, "OnDied", null, "Bot", "AK", false);
            Check(group.gameObject.activeSelf && group.alpha == 1 && textObject.activeSelf, "B01 death recap opens visibly");
            Set(extras, "_recapUntil", -1f); Invoke(extras, "LateUpdate");
            Check(!group.gameObject.activeSelf && group.alpha == 0, "B01 recap expires by unscaled time and hides entire panel");
            Invoke(extras, "OnDied", null, "Bot", "AK", false);
            Check(group.gameObject.activeSelf && group.alpha == 1 && textObject.activeSelf, "B01 subsequent death reopens text");
            Invoke(extras, "ClearRecap");
            Check(!group.gameObject.activeSelf, "B01 respawn/reset clears recap");
        }
        finally { UnityEngine.Object.DestroyImmediate(fixture); }
    }

    private static void TestStoresAndRankNormalization()
    {
        string directory = Path.Combine(Application.temporaryCachePath, "MirageReviewTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string reviewPath = Path.Combine(directory, "reviews.json");
            var store = new MatchReviewStore(reviewPath);
            Check(store.Add(Completed("saved")) && store.LastError == null, "Review writes isolated journal");
            var reloaded = new MatchReviewStore(reviewPath);
            Check(reloaded.Count == 1 && reloaded.Get(0).sessionId == "saved", "Review survives isolated reload");
            store.Add(Completed("second"));
            Check(File.Exists(reviewPath + ".bak"), "Atomic replace preserves recoverable previous journal");
            File.WriteAllText(reviewPath, "{broken-json");
            var bad = new MatchReviewStore(reviewPath);
            Check(bad.Count == 1 && bad.Get(0).sessionId == "saved" && bad.LastError != null &&
                File.ReadAllText(reviewPath) == "{broken-json", "Recover review backup without rewriting a corrupt primary on load");
            string goodBackup = File.ReadAllText(reviewPath + ".bak");
            File.WriteAllText(reviewPath, "{}");
            Check(new MatchReviewStore(reviewPath).Count == 1, "Empty object cannot hide the valid backup");
            Check(bad.Add(Completed("recovered")) && File.ReadAllText(reviewPath + ".bak") == goodBackup,
                "Repair primary without promoting corrupt data over a healthy backup");
            string unavailable = Path.Combine(directory, "not-a-directory");
            File.WriteAllText(unavailable, "fixture");
            var diskFailure = new MatchReviewStore(Path.Combine(unavailable, "reviews.json"));
            Check(!diskFailure.Add(Completed("memory-only")) && diskFailure.Count == 1 && diskFailure.LastError != null,
                "Add does not report disk success when review is kept only in memory");

            using (CompetitiveRankManager.BeginIsolatedTesting())
            {
                var sentinel = CompetitiveRankManager.Profile;
                sentinel.mmr = 1234;
                try
                {
                    using (CompetitiveRankManager.BeginIsolatedTesting())
                    {
                        CompetitiveRankManager.ResetForTesting();
                        CompetitiveRankManager.TryRecordMatchResult("fixture", "REATOR", true, false, 1000, 13, 4, 10, 2, 0, 0, out _);
                        throw new InvalidOperationException("expected-fixture-exception");
                    }
                }
                catch (InvalidOperationException ex) { if (ex.Message != "expected-fixture-exception") throw; }
                Check(ReferenceEquals(sentinel, CompetitiveRankManager.Profile) && sentinel.mmr == 1234 && sentinel.history.Count == 0,
                    "B08 nested failing suite restores exact in-memory profile via finally");
                string profilePath = Path.Combine(directory, "rank.json");
                File.WriteAllText(profilePath, "{\"mmr\":1400,\"history\":null,\"recordedMatchIds\":null,\"unlockedAchievements\":null}");
                using (CompetitiveRankManager.BeginIsolatedTesting(profilePath))
                {
                    CompetitiveRankManager.Load();
                    Check(CompetitiveRankManager.Profile.mmr == 1400 && CompetitiveRankManager.Profile.history != null &&
                        CompetitiveRankManager.Profile.recordedMatchIds != null && CompetitiveRankManager.Profile.unlockedAchievements != null,
                        "R01 explicit null collections normalize without losing valid MMR");
                    Check(CompetitiveRankManager.TryRecordMatchResult("after-null", "REATOR", true, false, 1000, 13, 4, 3, 1, 0, 0, out _),
                        "R01 normalized isolated profile accepts a real record path");
                    Check(File.ReadAllText(profilePath + ".bak").Contains("null"), "Legacy original retained in backup on next save");
                    File.WriteAllText(profilePath, "not-json");
                    CompetitiveRankManager.Load();
                    Check(CompetitiveRankManager.LastPersistenceError != null && CompetitiveRankManager.Profile.mmr == 1400 &&
                        File.ReadAllText(profilePath) == "not-json", "Recover rank without rewriting its invalid primary on load");
                    string rankBackup = File.ReadAllText(profilePath + ".bak");
                    CompetitiveRankManager.Save();
                    Check(CompetitiveRankManager.LastPersistenceError == null &&
                        File.ReadAllText(profilePath + ".bak") == rankBackup, "Rank repair preserves the valid backup");
                }
                Check(ReferenceEquals(sentinel, CompetitiveRankManager.Profile), "B08 file-isolated scope also restores sentinel memory");
            }
            var incomplete = CompetitiveRankManager.NormalizeProfile(new CompetitiveProfileData {
                mmr = -100, history = new List<MatchHistoryRecord> { null, new MatchHistoryRecord { kills = -1 } },
                recordedMatchIds = null, unlockedAchievements = null });
            Check(incomplete.mmr == 100 && incomplete.history.Count == 1 && incomplete.history[0].kills == 0, "R01 invalid ranges/null history entries normalized");
        }
        finally
        {
            // Only this unique fixture directory; never enumerate/delete production save locations.
            foreach (string path in Directory.GetFiles(directory)) File.Delete(path);
            Directory.Delete(directory);
        }
    }

    private static void Set(object target, string field, object value) => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    private static object Get(object target, string field) => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    private static void Invoke(object target, string method, params object[] args) => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    private static void Check(bool valid, string name)
    {
        if (!valid) throw new Exception("[MatchReviewTests] FAIL: " + name);
        _passed++;
    }
}
