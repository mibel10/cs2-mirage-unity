using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CS2Prototype.Core
{
    public enum RankDivision
    {
        Unranked = 0,
        Bronze = 1,
        Prata = 2,
        Ouro = 3,
        Platina = 4,
        Diamante = 5,
        Mestre = 6,
        Elite = 7
    }

    [Serializable]
    public class MatchHistoryRecord
    {
        public string matchId;
        public string timestampUtc;
        public string mapName;
        public string result; // "WIN", "LOSS", "DRAW", "ABANDON"
        public int ctScore;
        public int tScore;
        public int kills;
        public int deaths;
        public int mmrDelta;
        public int mmrAfter;
    }

    [Serializable]
    public class CompetitiveProfileData
    {
        public int season = 1;
        public int mmr = 1000;
        public int placementMatchesPlayed = 0;
        public int totalWins = 0;
        public int totalLosses = 0;
        public int totalKills = 0;
        public int totalDeaths = 0;
        public int totalHeadshots = 0;
        public int totalBombsDefused = 0;
        public int abandons = 0;
        public List<string> recordedMatchIds = new List<string>();
        public List<string> unlockedAchievements = new List<string>();
        public List<MatchHistoryRecord> history = new List<MatchHistoryRecord>();
    }

    /// <summary>
    /// Persistent Elo/MMR Competitive Ranking System:
    /// Placement matches (5), Divisions (Bronze -> Elite), promotion/demotion,
    /// duplicate match protection, proportional abandon penalties, achievements, and match history.
    /// </summary>
    public static class CompetitiveRankManager
    {
        public const int PlacementRequired = 5;
        private static CompetitiveProfileData _profile;
        private static bool _isolated;
        private static string _isolatedPath;
        private static string SavePath => _isolated ? _isolatedPath : Path.Combine(Application.persistentDataPath, "competitive_profile.json");
        public static string LastPersistenceError { get; private set; }

        public static CompetitiveProfileData Profile
        {
            get
            {
                if (_profile == null) Load();
                return _profile;
            }
        }

        public static RankDivision CurrentDivision => GetDivisionForMmr(Profile.mmr, Profile.placementMatchesPlayed);

        public static RankDivision GetDivisionForMmr(int mmr, int placementsPlayed)
        {
            if (placementsPlayed < PlacementRequired) return RankDivision.Unranked;
            if (mmr < 900) return RankDivision.Bronze;
            if (mmr < 1100) return RankDivision.Prata;
            if (mmr < 1300) return RankDivision.Ouro;
            if (mmr < 1550) return RankDivision.Platina;
            if (mmr < 1800) return RankDivision.Diamante;
            if (mmr < 2100) return RankDivision.Mestre;
            return RankDivision.Elite;
        }

        public static string GetDivisionLabel(RankDivision div)
        {
            switch (div)
            {
                case RankDivision.Unranked: return $"POSICIONAMENTO ({Profile.placementMatchesPlayed}/{PlacementRequired})";
                case RankDivision.Bronze: return "BRONZE";
                case RankDivision.Prata: return "PRATA";
                case RankDivision.Ouro: return "OURO";
                case RankDivision.Platina: return "PLATINA";
                case RankDivision.Diamante: return "DIAMANTE";
                case RankDivision.Mestre: return "MESTRE";
                case RankDivision.Elite: return "ELITE";
                default: return "BRONZE";
            }
        }

        /// <summary>
        /// Calculates Elo delta and records a match result with strict duplicate-match protection.
        /// Returns false if matchId was already recorded.
        /// </summary>
        public static bool TryRecordMatchResult(string matchId, string mapName, bool won, bool draw, int opponentAvgMmr, int ctScore, int tScore, int kills, int deaths, int headshots, int defuses, out int mmrDelta)
        {
            mmrDelta = 0;
            if (string.IsNullOrWhiteSpace(matchId)) return false;

            CompetitiveProfileData p = Profile;
            NormalizeProfile(p);
            if (p.recordedMatchIds.Contains(matchId))
            {
                return false; // Duplicate result rejected
            }

            p.recordedMatchIds.Add(matchId);
            if (p.recordedMatchIds.Count > 200) p.recordedMatchIds.RemoveAt(0);

            double expected = 1.0 / (1.0 + Math.Pow(10.0, (opponentAvgMmr - p.mmr) / 400.0));
            double actual = draw ? 0.5 : (won ? 1.0 : 0.0);
            int kFactor = p.placementMatchesPlayed < PlacementRequired ? 42 : 26;

            // Performance modifier bounded to [-6, +8] based on K/D impact
            int perfBonus = Math.Max(-6, Math.Min(8, (kills - deaths) / 2));
            mmrDelta = (int)Math.Round(kFactor * (actual - expected)) + perfBonus;

            p.mmr = Math.Max(100, p.mmr + mmrDelta);
            p.placementMatchesPlayed++;
            if (won) p.totalWins++;
            else if (!draw) p.totalLosses++;

            p.totalKills += Math.Max(0, kills);
            p.totalDeaths += Math.Max(0, deaths);
            p.totalHeadshots += Math.Max(0, headshots);
            p.totalBombsDefused += Math.Max(0, defuses);

            p.history.Insert(0, new MatchHistoryRecord
            {
                matchId = matchId,
                timestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm"),
                mapName = mapName,
                result = draw ? "DRAW" : (won ? "WIN" : "LOSS"),
                ctScore = ctScore,
                tScore = tScore,
                kills = kills,
                deaths = deaths,
                mmrDelta = mmrDelta,
                mmrAfter = p.mmr
            });
            if (p.history.Count > 30) p.history.RemoveAt(p.history.Count - 1);

            EvaluateAchievements(p, won);
            Save();
            return true;
        }

        public static int ApplyAbandonPenalty(string matchId, string mapName)
        {
            CompetitiveProfileData p = Profile;
            NormalizeProfile(p);
            if (!string.IsNullOrEmpty(matchId) && p.recordedMatchIds.Contains(matchId)) return 0;
            if (!string.IsNullOrEmpty(matchId)) p.recordedMatchIds.Add(matchId);

            p.abandons++;
            int penalty = -(30 + Math.Min(60, (p.abandons - 1) * 15));
            p.mmr = Math.Max(100, p.mmr + penalty);
            p.history.Insert(0, new MatchHistoryRecord
            {
                matchId = matchId ?? Guid.NewGuid().ToString("N"),
                timestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm"),
                mapName = mapName,
                result = "ABANDON",
                mmrDelta = penalty,
                mmrAfter = p.mmr
            });
            Trim(p.recordedMatchIds, 200);
            if (p.history.Count > 30) p.history.RemoveRange(30, p.history.Count - 30);
            Save();
            return penalty;
        }

        private static void EvaluateAchievements(CompetitiveProfileData p, bool won)
        {
            if (won && p.totalWins >= 1) Unlock(p, "PRIMEIRA_VITORIA");
            if (p.totalHeadshots >= 10) Unlock(p, "MESTRE_HEADSHOT");
            if (p.totalBombsDefused >= 1) Unlock(p, "DESARMADOR");
            if (p.mmr >= 1550) Unlock(p, "ELITE_TACTICAL");
        }

        private static void Unlock(CompetitiveProfileData p, string id)
        {
            if (!p.unlockedAchievements.Contains(id))
            {
                p.unlockedAchievements.Add(id);
            }
        }

        public static void Load()
        {
            string path = SavePath;
            CompetitiveProfileData loaded = null;
            LastPersistenceError = null;
            if (path != null)
            {
                bool primaryExists = File.Exists(path);
                bool loadedPrimary = primaryExists && TryReadProfile(path, out loaded, out _);
                if (!loadedPrimary && File.Exists(path + ".bak") &&
                    TryReadProfile(path + ".bak", out loaded, out _))
                    LastPersistenceError = "Perfil competitivo recuperado do backup.";
                else if (primaryExists && !loadedPrimary)
                    LastPersistenceError = "Não foi possível ler o perfil competitivo.";
                else if (!primaryExists && File.Exists(path + ".bak"))
                    LastPersistenceError = "Não foi possível ler o backup do perfil competitivo.";
            }
            _profile = NormalizeProfile(loaded);
        }

        private static bool TryReadProfile(string path, out CompetitiveProfileData loaded, out string error)
        {
            loaded = null;
            error = null;
            try
            {
                if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Perfil excede 1 MiB.");
                // JsonUtility pode aceitar {} como objeto. Exigir MMR identifica o formato
                // sem quebrar arquivos legados em que as coleções ainda não existem.
                var profile = new CompetitiveProfileData { mmr = int.MinValue };
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), profile);
                if (profile.mmr == int.MinValue) throw new InvalidDataException("Perfil sem MMR.");
                loaded = profile;
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static void Save()
        {
            if (SavePath == null) return; // Isolated in-memory tests cannot touch a real user's profile.
            try
            {
                string json = JsonUtility.ToJson(NormalizeProfile(Profile), true);
                string directory = Path.GetDirectoryName(SavePath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                string pending = SavePath + ".tmp";
                File.WriteAllText(pending, json);
                if (File.Exists(SavePath))
                {
                    bool healthy = TryReadProfile(SavePath, out _, out _);
                    File.Replace(pending, SavePath, healthy ? SavePath + ".bak" : null);
                }
                else File.Move(pending, SavePath);
                LastPersistenceError = null;
            }
            catch (Exception ex) { LastPersistenceError = ex.Message; }
        }

        public static void ResetForTesting()
        {
            if (!_isolated) throw new InvalidOperationException("Use BeginIsolatedTesting antes de criar fixtures de rank.");
            _profile = new CompetitiveProfileData();
        }

        /// <summary>Normalizes incomplete/legacy JSON without erasing valid history or changing its IDs.</summary>
        public static CompetitiveProfileData NormalizeProfile(CompetitiveProfileData profile)
        {
            var p = profile ?? new CompetitiveProfileData();
            p.recordedMatchIds ??= new List<string>();
            p.unlockedAchievements ??= new List<string>();
            p.history ??= new List<MatchHistoryRecord>();
            p.recordedMatchIds.RemoveAll(string.IsNullOrWhiteSpace);
            p.unlockedAchievements.RemoveAll(string.IsNullOrWhiteSpace);
            p.history.RemoveAll(item => item == null);
            Trim(p.recordedMatchIds, 200);
            Trim(p.unlockedAchievements, 256);
            if (p.history.Count > 30) p.history.RemoveRange(30, p.history.Count - 30);
            p.season = Math.Max(1, p.season);
            p.mmr = Math.Max(100, Math.Min(10000, p.mmr));
            p.placementMatchesPlayed = Counter(p.placementMatchesPlayed);
            p.totalWins = Counter(p.totalWins); p.totalLosses = Counter(p.totalLosses);
            p.totalKills = Counter(p.totalKills); p.totalDeaths = Counter(p.totalDeaths);
            p.totalHeadshots = Counter(p.totalHeadshots); p.totalBombsDefused = Counter(p.totalBombsDefused);
            p.abandons = Math.Max(0, Math.Min(1000000, p.abandons));
            foreach (var item in p.history)
            {
                item.kills = Counter(item.kills); item.deaths = Counter(item.deaths);
                item.ctScore = Counter(item.ctScore); item.tScore = Counter(item.tScore);
            }
            return p;
        }

        private static int Counter(int value) => Math.Max(0, Math.Min(100000000, value));
        private static void Trim<T>(List<T> list, int count)
        {
            if (list.Count > count) list.RemoveRange(0, list.Count - count);
        }

        /// <summary>Restores the exact previous in-memory profile/path even after an assertion throws.
        /// Null path means no disk IO. A supplied fixture path must not be the production profile.</summary>
        public static IDisposable BeginIsolatedTesting(string fixtureFile = null)
        {
            string production = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "competitive_profile.json"));
            if (fixtureFile != null)
            {
                fixtureFile = Path.GetFullPath(fixtureFile);
                if (string.Equals(fixtureFile, production, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("O perfil real não pode ser usado por testes.", nameof(fixtureFile));
            }
            var scope = new TestingScope(_profile, _isolated, _isolatedPath, LastPersistenceError);
            _isolated = true; _isolatedPath = fixtureFile; _profile = null; LastPersistenceError = null;
            return scope;
        }

        private sealed class TestingScope : IDisposable
        {
            private readonly CompetitiveProfileData _previous;
            private readonly bool _wasIsolated;
            private readonly string _path, _error;
            private bool _disposed;
            public TestingScope(CompetitiveProfileData previous, bool wasIsolated, string path, string error)
            { _previous = previous; _wasIsolated = wasIsolated; _path = path; _error = error; }
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _profile = _previous; _isolated = _wasIsolated; _isolatedPath = _path; LastPersistenceError = _error;
            }
        }
    }
}
