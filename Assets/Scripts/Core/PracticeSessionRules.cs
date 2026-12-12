using System;
using UnityEngine;

namespace CS2Prototype.Core
{
    public static class PracticeSessionRules
    {
        public static bool Allowed(bool training, bool onlineMatch, bool transportActive) =>
            training && !onlineMatch && !transportActive;
        public static bool ToolsAllowed(bool offlinePractice, bool focused, bool running, bool menuOpen, bool buyOpen) =>
            offlinePractice && focused && running && !menuOpen && !buyOpen;

        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        public static bool Bounded(Vector3 value) => Finite(value) &&
            Mathf.Abs(value.x) <= 10000f && Mathf.Abs(value.y) <= 10000f && Mathf.Abs(value.z) <= 10000f;

        public static float ObservedMilliseconds(double start, double end)
        {
            if (double.IsNaN(start) || double.IsInfinity(start) || double.IsNaN(end) || double.IsInfinity(end) || end < start)
                return 0f;
            double observed = (end - start) * 1000.0;
            return double.IsInfinity(observed) || observed > float.MaxValue ? 0f : (float)observed;
        }
    }

    public enum RetakeDifficulty { Easy = 0, Normal = 1, Pro = 2 }

    /// <summary>Post-plant retake scenario parameters. <see cref="site"/> "" rotates A/B each attempt.</summary>
    [Serializable]
    public struct RetakeSettings
    {
        public RetakeDifficulty difficulty;
        public int enemyCount;
        public float bombSeconds;
        public bool hasKit;
        public bool alliedBot;
        public int formation;
        public bool alternateRifle;
        public string site;

        public static RetakeSettings ForDifficulty(RetakeDifficulty difficulty)
        {
            switch (difficulty)
            {
                case RetakeDifficulty.Easy:
                    return new RetakeSettings { difficulty = difficulty, enemyCount = 2, bombSeconds = 40f, hasKit = true, alliedBot = true, site = "" };
                case RetakeDifficulty.Pro:
                    return new RetakeSettings { difficulty = difficulty, enemyCount = 4, bombSeconds = 30f, hasKit = true, alliedBot = true, site = "" };
                default:
                    return new RetakeSettings { difficulty = RetakeDifficulty.Normal, enemyCount = 3, bombSeconds = 35f, hasKit = true, alliedBot = true, site = "" };
            }
        }

        public RetakeSettings Clamped()
        {
            var copy = this;
            copy.difficulty = (int)difficulty < 0 || (int)difficulty > 2 ? RetakeDifficulty.Normal : difficulty;
            copy.enemyCount = RetakeRules.ClampEnemyCount(enemyCount);
            copy.bombSeconds = RetakeRules.ClampBombSeconds(bombSeconds);
            copy.formation = Mathf.Clamp(formation, 0, 3);
            copy.site = RetakeRules.NormalizeSite(site);
            return copy;
        }

        // Mirrors the GameManager bot profiles (SpawnBots defaults .52s / 3.5°).
        public float BotFireInterval => difficulty == RetakeDifficulty.Easy ? .70f :
            difficulty == RetakeDifficulty.Pro ? .38f : .52f;
        public float BotInaccuracyDeg => difficulty == RetakeDifficulty.Easy ? 5.5f :
            difficulty == RetakeDifficulty.Pro ? 2.2f : 3.5f;
        // The game has no defuse-kit item (base defuse is 5s); the scenario bomb gets the kit at setup.
        public float DefuseDuration => hasKit ? 2.5f : BombInteractionRules.DefuseSeconds;
    }

    public static class RetakeRules
    {
        public const int MinEnemies = 1, MaxEnemies = 5;
        public const float MinBombSeconds = 15f, MaxBombSeconds = 40f, DefaultBombSeconds = 35f;

        public static RetakeDifficulty NextDifficulty(RetakeDifficulty difficulty) =>
            (int)difficulty < 0 || (int)difficulty > 2 ? RetakeDifficulty.Normal :
            (RetakeDifficulty)(((int)difficulty + 1) % 3);

        public static string DifficultyLabel(RetakeDifficulty difficulty) => difficulty switch
        {
            RetakeDifficulty.Easy => "FÁCIL",
            RetakeDifficulty.Pro => "PRO",
            _ => "NORMAL"
        };

        public static int ClampEnemyCount(int value) => Math.Clamp(value, MinEnemies, MaxEnemies);
        public static float ClampBombSeconds(float value) => PracticeSessionRules.Finite(value) ?
            Mathf.Clamp(value, MinBombSeconds, MaxBombSeconds) : DefaultBombSeconds;
        public static string NormalizeSite(string site) =>
            string.Equals(site, "B", StringComparison.OrdinalIgnoreCase) ? "B" :
            string.Equals(site, "A", StringComparison.OrdinalIgnoreCase) ? "A" : "";
    }

    [Serializable]
    public struct PracticePose
    {
        public Vector3 feet;
        public float yaw;
        public float pitch;
        public bool crouched;

        public bool IsValid => PracticeSessionRules.Bounded(feet) && PracticeSessionRules.Finite(yaw) &&
            Mathf.Abs(yaw) <= 360f && PracticeSessionRules.Finite(pitch) && Mathf.Abs(pitch) <= 88f;
    }
}
