using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;

/// <summary>
/// Automated Competitive Integration & Regression Test Suite.
/// Run via Unity CLI: -executeMethod CompetitiveTestSuite.RunAllTests
/// </summary>
public static class CompetitiveTestSuite
{
    private static int _passed;
    private static int _failed;

    public static void BuildSceneAndRunTests()
    {
        AutoSceneBuilder.BuildAndSaveScene();
        RunAllTests();
    }

    public static void BuildSceneTestAndAndroid()
    {
        AutoSceneBuilder.BuildAndSaveScene();
        RunAllTests();
        AutoSceneBuilder.BuildForAndroid();
    }

    [MenuItem("CS2 Prototype/Run Automated Competitive Tests")]
    public static void RunAllTests()
    {
        using (CompetitiveRankManager.BeginIsolatedTesting())
        {
            _passed = 0;
            _failed = 0;

            Debug.Log("=== [CompetitiveTestSuite] STARTING AUTOMATED TESTS ===");

            TestMr12HalftimeOvertimeAndDuplicateProtection();
            TestCompetitiveEloRankingAndDuplicateProtection();
            TestNetworkTelemetryAndInviteCodeParsing();
            TestWeaponGunplayMathAndGraphicProfiles();
            TestSceneIntegrityAndProbes();
            TestNewFeatureSystems();

            Debug.Log($"=== [CompetitiveTestSuite] FINISHED: {_passed} PASSED, {_failed} FAILED ===");
            if (_failed > 0)
            {
                throw new Exception($"CompetitiveTestSuite failed with {_failed} failed assertions.");
            }
        }
    }

    private static void Assert(bool condition, string name)
    {
        if (condition)
        {
            _passed++;
            Debug.Log($"[PASS] {name}");
        }
        else
        {
            _failed++;
            Debug.LogError($"[FAIL] {name}");
        }
    }

    private static void TestMr12HalftimeOvertimeAndDuplicateProtection()
    {
        CompetitiveMatchRules rules = new CompetitiveMatchRules();
        rules.ResetMatch(12, true);

        // Play 12 rounds: CT wins 8, T wins 4 -> triggers Halftime!
        for (int i = 0; i < 12; i++)
        {
            rules.StartNextRound();
            rules.SetLive();
            bool ctWon = i < 8;
            rules.RecordKill(ctWon ? "Alice" : "Bob", true);
            bool ok = rules.TryResolveRound(ctWon, RoundWinReason.Elimination, out RoundMvpInfo mvp, out MatchResultSummary sum);
            Assert(ok && !sum.matchFinished, $"MR12 Round {i + 1} resolved cleanly");
            // Duplicate round-end call MUST be rejected!
            bool dup = rules.TryResolveRound(!ctWon, RoundWinReason.BombExploded, out _, out _);
            Assert(!dup, $"MR12 Round {i + 1} duplicate end rejected");
        }

        Assert(rules.Phase == MatchPhase.Halftime && rules.HalftimePending, "Halftime triggered after round 12");

        // Next round swaps sides (CT 8:4 T -> CT 4:8 T)
        rules.StartNextRound();
        Assert(rules.SidesSwapped && rules.CtScore == 4 && rules.TScore == 8, "Halftime side-swap preserved and swapped scores");

        // Bring match to 12-12 tie -> triggers Overtime!
        for (int i = 0; i < 8; i++)
        {
            if (i > 0) rules.StartNextRound();
            rules.SetLive();
            rules.TryResolveRound(true, RoundWinReason.BombDefused, out _, out _); // CT reaches 12
        }
        for (int i = 0; i < 4; i++)
        {
            rules.StartNextRound();
            rules.SetLive();
            rules.TryResolveRound(false, RoundWinReason.BombExploded, out _, out _); // T reaches 12
        }
        Assert(rules.CtScore == 12 && rules.TScore == 12 && rules.IsOvertime, "12-12 tie entered Overtime");

        // Win 4 OT rounds (swapping after 3) -> MatchEnd
        MatchResultSummary finalSum = default;
        for (int i = 0; i < 4; i++)
        {
            rules.StartNextRound();
            rules.SetLive();
            // After 3 OT rounds, sides swap, so keep same team winning!
            bool ctWon = i < 3;
            rules.TryResolveRound(ctWon, RoundWinReason.Elimination, out _, out finalSum);
        }
        Assert(rules.Phase == MatchPhase.MatchEnd && finalSum.matchFinished && finalSum.wentToOvertime, "Overtime finished cleanly with MatchEnd");
    }

    private static void TestCompetitiveEloRankingAndDuplicateProtection()
    {
        CompetitiveRankManager.ResetForTesting();
        Assert(CompetitiveRankManager.CurrentDivision == RankDivision.Unranked, "Starts Unranked during placement");

        bool r1 = CompetitiveRankManager.TryRecordMatchResult("match_test_001", "DE_MIRAGE", true, false, 1000, 13, 8, 22, 12, 9, 2, out int d1);
        Assert(r1 && d1 > 0, "Win increases Elo MMR");

        // Duplicate match ID MUST be rejected
        bool dup = CompetitiveRankManager.TryRecordMatchResult("match_test_001", "DE_MIRAGE", true, false, 1000, 13, 8, 22, 12, 9, 2, out int dDup);
        Assert(!dup && dDup == 0, "Duplicate match ID rejected");

        // Complete 5 placement matches -> calibrated division
        for (int i = 2; i <= 5; i++)
        {
            CompetitiveRankManager.TryRecordMatchResult("match_test_00" + i, "DE_VERTIGO", true, false, 1050, 13, 9, 20, 10, 8, 1, out _);
        }
        Assert(CompetitiveRankManager.CurrentDivision != RankDivision.Unranked, "Calibrated after 5 placement matches");

        int beforeAbandon = CompetitiveRankManager.Profile.mmr;
        int pen = CompetitiveRankManager.ApplyAbandonPenalty("match_abandon_01", "DE_CACHE");
        Assert(pen < 0 && CompetitiveRankManager.Profile.mmr < beforeAbandon, "Abandon penalty reduces MMR");
    }

    private static void TestNetworkTelemetryAndInviteCodeParsing()
    {
        long clock = 0;
        long milliseconds(int n) => n * System.Diagnostics.Stopwatch.Frequency / 1000;
        NetworkTelemetry tel = new NetworkTelemetry(() => clock);
        Assert(!tel.HasPingSample && !tel.HasPacketLossSample, "No telemetry fabricated before probes");
        Assert(!tel.RecordPongReceived(999), "Unsolicited pong ignored");
        int[] latencies = { 20, 50, 100, 150 };
        for (int i = 0; i < latencies.Length; i++)
        {
            tel.RecordPingSent(i);
            clock += milliseconds(latencies[i]);
            Assert(tel.RecordPongReceived(i) && !tel.RecordPongReceived(i), "Probe measured exactly once");
        }
        Assert(tel.HasPingSample && tel.HasPacketLossSample && tel.PingMs > 0f && tel.JitterMs > 0f,
            "Telemetry measures RTT and jitter over multiple successful probes");
        Assert(tel.PacketLossPercent == 0f, "Successful probes do not count as loss");
        tel.RecordPingSent(20);
        Assert(tel.PacketLossPercent == 0f, "An in-flight probe is not a lost probe");
        clock += milliseconds(5000);
        tel.RecordPingSent(21);
        Assert(Mathf.Approximately(tel.PacketLossPercent, 20f), "Only an expired probe counts toward loss");
        tel.Reset();
        Assert(!tel.HasPingSample && !tel.HasPacketLossSample && !tel.RecordPongReceived(21),
            "Session reset discards previous measurements and outstanding probes");

        tel.SimulatedPacketLossPercent = 5f;
        int drops = 0;
        for (int i = 0; i < 1000; i++) if (tel.ShouldSimulateDrop()) drops++;
        Assert(drops > 15 && drops < 100, $"Simulated 5% packet loss within bounds ({drops}/1000)");

        // Invite code parse test
        bool parsed = OnlineMultiplayerManager.TryParseInviteCode(" ab-abc123 ", out string oid, out string code);
        Assert(parsed && oid == "" && code == "ABC123", "Convite aberto Unity Relay normalizado");
        Assert(!OnlineMultiplayerManager.TryParseInviteCode("ABC123", out _, out _), "Código EAC bruto não entra no modo aberto");
        Assert(!OnlineMultiplayerManager.TryParseInviteCode("CS2-6f69645f3132337c4142434445", out _, out _), "Convite antigo rejeitado");
        Assert(!OnlineMultiplayerManager.TryParseInviteCode("INVALID-CODE", out _, out _), "Invalid invite code rejected");
    }

    private static void TestWeaponGunplayMathAndGraphicProfiles()
    {
        var scout = WeaponDatabase.GetDefinition(WeaponId.Scout);
        var awp = WeaponDatabase.GetDefinition(WeaponId.AWP);
        var ak = WeaponDatabase.GetDefinition(WeaponId.AK47);
        var m4 = WeaponDatabase.GetDefinition(WeaponId.M4A4);

        Assert(scout.baseDamage < 100f && scout.baseDamage * 2f >= 100f, "Scout kills in 2 body shots");
        Assert(awp.baseDamage >= 100f, "AWP kills in 1 body shot");
        Assert(ak.baseDamage * 4f * ak.armorPenetration >= 100f, "AK-47 1-taps helmet");
        Assert(m4.baseDamage * 4f * m4.armorPenetration < 100f, "M4A4 helmet dinks (<100 dmg)");
        Assert(ak.sprayPattern != null && m4.sprayPattern != null && ak.sprayPattern[5].y != m4.sprayPattern[5].y, "AK-47 and M4A4 have distinct spray patterns");
        Assert(GameSettingsManager.QualityNames.Length == 5 && GameSettingsManager.QualityNames[0] == "POTATO", "5 graphic profiles (POTATO..ULTRA) configured");
    }

    private static void TestSceneIntegrityAndProbes()
    {
        if (Application.isPlaying)
        {
            Assert(false, "Scene integrity check must run in Edit Mode (Application.isPlaying)");
            return;
        }

        const string scenePath = "Assets/Scenes/CS2Prototype.unity";
        Scene previousScene = SceneManager.GetActiveScene();

        // Reuse the scene if it is already loaded (active or additive) so the
        // finally block never closes a scene the user opened themselves.
        Scene scene = default;
        bool alreadyOpen = false;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene loaded = SceneManager.GetSceneAt(i);
            if (loaded.IsValid() && loaded.isLoaded && loaded.path == scenePath)
            {
                scene = loaded;
                alreadyOpen = true;
                break;
            }
        }

        try
        {
            if (!alreadyOpen)
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            Assert(scene.IsValid() && scene.isLoaded, "CS2Prototype.unity opens cleanly");

            T FindInScene<T>() where T : Component
            {
                T[] found = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null && found[i].gameObject.scene == scene)
                        return found[i];
                }
                return null;
            }

            int CountInScene<T>() where T : Component
            {
                int count = 0;
                T[] found = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null && found[i].gameObject.scene == scene)
                        count++;
                }
                return count;
            }

            GameManager gm = FindInScene<GameManager>();
            Assert(gm != null && gm.maps != null && gm.maps.Length == 4, "GameManager has all 4 maps (Mirage, Vertigo, Cache, Training)");
            Assert(FindInScene<SpectatorController>() != null, "SpectatorController attached to Player");
            Assert(FindInScene<TrainingArenaController>() != null, "TrainingArenaController present in Training map");
            Assert(FindInScene<OnlineMultiplayerManager>() != null, "OnlineMultiplayerManager present");
            Assert(CountInScene<ReflectionProbe>() >= 4, "ReflectionProbes configured across all 4 maps");
            Assert(CountInScene<LightProbeGroup>() >= 4, "LightProbeGroups configured across all 4 maps");
        }
        finally
        {
            if (!alreadyOpen && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, true);

            if (previousScene.IsValid() && previousScene.isLoaded)
                SceneManager.SetActiveScene(previousScene);
        }
    }

    private static void TestNewFeatureSystems()
    {
        // Tagging
        Assert(TaggingSystem.CalculateSlowRatio(1.0f) < 1f, "Tagging slows movement");
        // Localized damage
        var dmg = DamageCalculator.Calculate(36f, HitboxRegion.Head, 100f, 0.775f, true);
        Assert(dmg.finalDamage > 0f && dmg.isHeadshot, "Localized headshot damage");
        // Utility inventory
        var inv = new UtilityInventory();
        Assert(inv.Add(UtilityType.Smoke) && inv.Add(UtilityType.Flash) && inv.Add(UtilityType.Flash), "Utility slots allow 2 flashes");
        Assert(!inv.Add(UtilityType.Flash), "Utility enforces per-type limit");
        // Loss bonus
        var lb = new LossBonusTracker();
        lb.RecordLoss(); lb.RecordLoss();
        Assert(lb.GetBonus() == 1900, "Two round losses reach the second tier");
        lb.RecordLoss();
        Assert(lb.GetBonus() == 2400, "The third loss advances the tier");
        lb.RecordWin();
        Assert(lb.GetBonus() == 1900, "A round won lowers the loss tier by one");
        lb.Reset();
        Assert(lb.GetBonus() == 1400, "A fresh half starts at the base tier");
        // Surface friction
        Assert(SurfaceFriction.GetFrictionMultiplier(SurfaceType.Ice) < SurfaceFriction.GetFrictionMultiplier(SurfaceType.Concrete), "Ice reduces friction");
        // Flashbang
        var flash = new Flashbang();
        Assert(Mathf.Abs(flash.CalculateBlindAmount(Vector3.zero, new Vector3(0,0,5), Vector3.forward) - 0.6667f) < 0.001f, "Flashbang blind calc ~0.67 facing flash at 5m");
        Assert(flash.CalculateBlindAmount(Vector3.zero, new Vector3(0,0,5), Vector3.back) == 0f, "Flashbang no blind when looking away");
        Assert(flash.CalculateBlindAmount(Vector3.zero, new Vector3(0,0,100), Vector3.forward) == 0f, "Flashbang no blind outside radius");
        // Frag
        var frag = new FragGrenade();
        Assert(frag.CalculateDamage(0f, false) > 0f && frag.CalculateDamage(100f, false) == 0f, "Frag damage falloff");
        // Economy cap
        Assert(EconomyManager.ClampMoney(20000) == 16000, "Money cap enforced");
        // Game modes
        var dm = GameModeRules.ForMode(GameMode.Deathmatch);
        Assert(!dm.hasBomb && dm.playersPerTeam == 0, "Deathmatch rules");
        var wm = GameModeRules.ForMode(GameMode.Wingman);
        Assert(wm.activeBombsites == 1 && wm.playersPerTeam == 2, "Wingman rules");
        // Ping resolver
        Assert(PingContextResolver.Resolve(true, false, false, false) == PingType.Enemy, "Ping enemy resolve");
        // Audio occlusion
        Assert(AudioOcclusion.GetLowPassCutoff(FloorRelation.Below) < AudioOcclusion.GetLowPassCutoff(FloorRelation.SameFloor), "Vertical audio occlusion");
        // HUD modular
        var hud = new ModularHudSystem();
        var w = new HudWidget { name = "radar" };
        hud.AddWidget(w);
        hud.SetScale("radar", 1.5f);
        Assert(w.scale == 1.5f, "HUD modular scale");
        // Warmup queue
        var q = new WarmupQueueMachine();
        q.StartSearching();
        Assert(q.CanPlayLocally, "Warmup queue allows local play");
        // Factions
        Assert(FactionInfo.GetDisplayName(Faction.Vanguard) == "Vanguard", "Faction display");
        // Draw time
        var def = WeaponDatabase.GetDefinition(WeaponId.LMG);
        Assert(DrawTimeCalculator.Calculate(def) > 0f, "Draw time by weight");
        // Game feel
        Assert(GameFeel.HitStopDuration(50f) > 0f, "Game feel hitstop");
        // Reconnect snapshot
        var snap = new ReconnectSnapshot { roundNumber = 3 };
        var bytes = snap.ToBytes();
        Assert(ReconnectSnapshot.FromBytes(bytes).roundNumber == 3, "Reconnect snapshot roundtrip");
    }
}
