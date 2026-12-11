using System;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Player;
using UnityEngine;

/// <summary>Batch/static entry point. No scene generation, rank writes, Unity startup or external build invocation.</summary>
public static class PracticeTrainingTests
{
    public static void RunAll()
    {
        int checks = 0;
        void Check(bool valid, string name)
        {
            if (!valid) throw new InvalidOperationException("[PracticeTrainingTests] " + name);
            checks++;
        }
        for (int mask = 0; mask < 8; mask++)
            Check(PracticeSessionRules.Allowed((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0) == (mask == 1),
                "Tools require training AND no online match/transport: " + mask);
        Check(PracticeSessionRules.ToolsAllowed(true, true, true, false, false), "Focused running offline practice accepts actions");
        Check(!PracticeSessionRules.ToolsAllowed(false, true, true, false, false), "Ordinary match rejects practice actions");
        Check(!PracticeSessionRules.ToolsAllowed(true, false, true, false, false), "Focus loss blocks actions");
        Check(!PracticeSessionRules.ToolsAllowed(true, true, false, false, false), "Paused clock blocks actions");
        Check(!PracticeSessionRules.ToolsAllowed(true, true, true, true, false), "Pause/settings modal blocks training hotkeys");
        Check(!PracticeSessionRules.ToolsAllowed(true, true, true, false, true), "Shop blocks training hotkeys");
        Check(Mathf.Abs(PracticeSessionRules.ObservedMilliseconds(0, .02) - 20) < .01f, "A 20 ms observation is not fabricated as 50 ms");
        Check(PracticeSessionRules.ObservedMilliseconds(0, 8) == 8000, "An 8 second observation is not truncated to 5 seconds");
        Check(PracticeSessionRules.ObservedMilliseconds(double.NaN, 8) == 0 &&
            PracticeSessionRules.ObservedMilliseconds(8, 1) == 0, "Invalid clocks cannot enter reaction averages");
        Check(!new PracticePose { feet = new Vector3(float.PositiveInfinity, 0, 0) }.IsValid, "Non-finite saved pose is rejected");
        checks += MovementTrainingTests.RunAll();
        checks += UtilityTrainingTests.RunAll();
        Debug.Log($"[PracticeTrainingTests] {checks} checks completed; no scene or competitive profile was changed.");
    }

    // Optional native-Unity fixture group; deliberately separate from the sample/data runner above.
    public static void RunUnityGateFixtures()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Execute as fixtures fora de Play Mode.");
        var root = new GameObject("Practice gate fixture"); root.SetActive(false);
        var player = new GameObject("Player"); player.SetActive(false);
        try
        {
            var game = root.AddComponent<GameManager>();
            var capsule = player.AddComponent<CharacterController>();
            capsule.height = 1.8f; capsule.radius = .35f; capsule.center = new Vector3(0, .9f, 0);
            var movement = player.AddComponent<PlayerMovement>();
            if (game.IsOfflinePractice || game.TryResetPracticePlayer() ||
                game.TryChangePracticeMap("reator") || game.TryRestorePracticePose(new PracticePose()) ||
                game.TryStartClassicPractice(TrainingChallengeType.Reflex30s, 1) ||
                movement.RestorePracticePose(game, Vector3.zero, 0, 0, false))
                throw new InvalidOperationException("An ordinary game fixture accepted a practice action.");
            if (GrenadeBehavior.DamageSourceName(player) != "Você" || GrenadeBehavior.DamageSourceName(null) != "Utilitário")
                throw new InvalidOperationException("Offline utility attribution differs from weapon attribution.");
            Debug.Log("[PracticeTrainingTests] Native fixture gates and utility attribution passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
