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
        public int xpDelta;
        public int season;
    }

    [Serializable]
    public class ChallengeProgressEntry
    {
        public string id;
        public int progress;
        public int target;
        public bool completed;
        public string completedUtc;
    }

    [Serializable]
    public class CompetitiveProfileData
    {
        public int version = 2;
        public int season = 1;
        public string seasonStartedUtc = "";
        public int mmr = 1000;
        public int placementMatchesPlayed = 0;
        public int totalWins = 0;
        public int totalLosses = 0;
        public int totalKills = 0;
        public int totalDeaths = 0;
        public int totalHeadshots = 0;
        public int totalBombsDefused = 0;
        public int abandons = 0;
        public int xp = 0;
        public int level = 1;
        public int seasonXp = 0;
        public int seasonMatches = 0;
        public int seasonWins = 0;
        public int seasonLosses = 0;
        public int seasonBestMmr = 1000;
        public List<string> recordedMatchIds = new List<string>();
        public List<string> unlockedAchievements = new List<string>();
        public List<MatchHistoryRecord> history = new List<MatchHistoryRecord>();
        public List<ChallengeProgressEntry> challengeProgress = new List<ChallengeProgressEntry>();
    }

    public sealed class MatchRecordedEventArgs
    {
        public string MatchId;
        public bool Won;
        public bool Draw;
        public bool Abandon;
        public int MmrDelta;
        public int MmrAfter;
        public int XpDelta;
        public int LevelAfter;
        public RankDivision DivisionAfter;
    }

    /// <summary>
    /// Persistent competitive progression/ranking system:
    /// MMR/Elo, placements, divisions, XP/level, season stats, achievements/challenge hooks,
    /// match history, duplicate protection, and corruption-safe persistence.
    /// </summary>
    public static class CompetitiveRankManager
    {
        public const int PlacementRequired = 5;
        public const int ProfileVersion = 2;
        public const int MaxHistory = 30;
        public const int MaxRecordedMatchIds = 200;
        public const int MaxAchievements = 256;
        public const int MaxChallenges = 128;
        public const int MaxLevel = 500;
        public const int XpPerMatchWin = 120;
        public const int XpPerMatchLoss = 60;
        public const int XpPerMatchDraw = 80;
        public const int XpPerKill = 4;
        public const int XpPerHeadshot = 2;
        public const int XpPerDefuse = 10;

        private static CompetitiveProfileData _profile;
        private static bool _isolated;
        private static string _isolatedPath;
        private static bool _persistenceLocked;
        private static string SavePath => _isolated ? _isolatedPath : Path.Combine(Application.persistentDataPath, "competitive_profile.json");
        public static string LastPersistenceError { get; private set; }

        public static event Action<MatchRecordedEventArgs> OnMatchRecorded;
        public static event Action<string> OnAchievementUnlocked;
        public static event Action<int, int> OnLevelChanged; // oldLevel, newLevel

        public static CompetitiveProfileData Profile
        {
            get
            {
                if (_profile == null) Load();
                return _profile;
            }
        }

        public static RankDivision CurrentDivision => GetDivisionForMmr(Profile.mmr, Profile.placementMatchesPlayed);
        public static int GetLevel() => Profile.level;
        public static int GetXp() => Profile.xp;
        public static int GetSeason() => Profile.season;
        public static float GetWinRate()
        {
            int total = Profile.totalWins + Profile.totalLosses;
            return total <= 0 ? 0f : (float)Profile.totalWins / total;
        }
        public static float GetKdRatio()
        {
            int deaths = Math.Max(1, Profile.totalDeaths);
            return (float)Profile.totalKills / deaths;
        }

        public static int GetXpForLevel(int level)
        {
            level = Math.Max(1, level);
            // Smooth curve: 500 base + 75 per level, deterministic.
            return 500 + (level - 1) * 75;
        }

        public static int GetXpToNextLevel()
        {
            CompetitiveProfileData p = Profile;
            if (p.level >= MaxLevel) return 0;
            return Math.Max(0, GetXpForLevel(p.level) - p.xp);
        }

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
        /// Calculates Elo delta, awards XP/season stats, and records a match result with strict duplicate-match protection.
        /// Returns false if matchId was already recorded or invalid.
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
            Trim(p.recordedMatchIds, MaxRecordedMatchIds);

            double expected = 1.0 / (1.0 + Math.Pow(10.0, (Clamp(opponentAvgMmr, 100, 10000) - p.mmr) / 400.0));
            double actual = draw ? 0.5 : (won ? 1.0 : 0.0);
            int kFactor = p.placementMatchesPlayed < PlacementRequired ? 42 : 26;

            // Performance modifier bounded to [-6, +8] based on K/D impact
            int safeKills = Counter(kills);
            int safeDeaths = Counter(deaths);
            int perfBonus = Math.Max(-6, Math.Min(8, (safeKills - safeDeaths) / 2));
            mmrDelta = (int)Math.Round(kFactor * (actual - expected)) + perfBonus;
            if (mmrDelta > 200) mmrDelta = 200;
            if (mmrDelta < -200) mmrDelta = -200;

            p.mmr = Clamp(p.mmr + mmrDelta, 100, 10000);
            p.placementMatchesPlayed = Counter(p.placementMatchesPlayed + 1);
            p.seasonMatches = Counter(p.seasonMatches + 1);
            if (won) { p.totalWins = Counter(p.totalWins + 1); p.seasonWins = Counter(p.seasonWins + 1); }
            else if (!draw) { p.totalLosses = Counter(p.totalLosses + 1); p.seasonLosses = Counter(p.seasonLosses + 1); }
            if (p.mmr > p.seasonBestMmr) p.seasonBestMmr = p.mmr;

            p.totalKills = Counter(p.totalKills + safeKills);
            p.totalDeaths = Counter(p.totalDeaths + safeDeaths);
            p.totalHeadshots = Counter(p.totalHeadshots + Counter(headshots));
            p.totalBombsDefused = Counter(p.totalBombsDefused + Counter(defuses));

            int xpDelta = CalculateMatchXp(won, draw, safeKills, Counter(headshots), Counter(defuses));
            int oldLevel = p.level;
            AddXpInternal(p, xpDelta);

            p.history.Insert(0, new MatchHistoryRecord
            {
                matchId = matchId,
                timestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm"),
                mapName = SafeName(mapName, "UNKNOWN"),
                result = draw ? "DRAW" : (won ? "WIN" : "LOSS"),
                ctScore = Counter(ctScore),
                tScore = Counter(tScore),
                kills = safeKills,
                deaths = safeDeaths,
                mmrDelta = mmrDelta,
                mmrAfter = p.mmr,
                xpDelta = xpDelta,
                season = p.season
            });
            TrimEnd(p.history, MaxHistory);

            EvaluateAchievements(p, won);
            EvaluateMatchChallenges(p, won, draw, safeKills, Counter(headshots), Counter(defuses));
            Save();

            if (p.level != oldLevel) OnLevelChanged?.Invoke(oldLevel, p.level);
            OnMatchRecorded?.Invoke(new MatchRecordedEventArgs
            {
                MatchId = matchId,
                Won = won,
                Draw = draw,
                Abandon = false,
                MmrDelta = mmrDelta,
                MmrAfter = p.mmr,
                XpDelta = xpDelta,
                LevelAfter = p.level,
                DivisionAfter = CurrentDivision
            });
            return true;
        }

        public static int ApplyAbandonPenalty(string matchId, string mapName)
        {
            if (string.IsNullOrWhiteSpace(matchId)) return 0;
            CompetitiveProfileData p = Profile;
            NormalizeProfile(p);
            if (p.recordedMatchIds.Contains(matchId)) return 0;
            p.recordedMatchIds.Add(matchId);
            Trim(p.recordedMatchIds, MaxRecordedMatchIds);

            p.abandons = Counter(p.abandons + 1);
            p.seasonMatches = Counter(p.seasonMatches + 1);
            p.seasonLosses = Counter(p.seasonLosses + 1);
            p.totalLosses = Counter(p.totalLosses + 1);
            int penalty = -(30 + Math.Min(60, (p.abandons - 1) * 15));
            p.mmr = Clamp(p.mmr + penalty, 100, 10000);

            p.history.Insert(0, new MatchHistoryRecord
            {
                matchId = matchId,
                timestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm"),
                mapName = SafeName(mapName, "UNKNOWN"),
                result = "ABANDON",
                mmrDelta = penalty,
                mmrAfter = p.mmr,
                xpDelta = 0,
                season = p.season
            });
            TrimEnd(p.history, MaxHistory);
            Save();

            OnMatchRecorded?.Invoke(new MatchRecordedEventArgs
            {
                MatchId = matchId,
                Won = false,
                Draw = false,
                Abandon = true,
                MmrDelta = penalty,
                MmrAfter = p.mmr,
                XpDelta = 0,
                LevelAfter = p.level,
                DivisionAfter = CurrentDivision
            });
            return penalty;
        }

        public static int AddXp(int amount, string reason = null)
        {
            if (amount == 0) return 0;
            CompetitiveProfileData p = Profile;
            NormalizeProfile(p);
            int oldLevel = p.level;
            int applied = AddXpInternal(p, amount);
            Save();
            if (p.level != oldLevel) OnLevelChanged?.Invoke(oldLevel, p.level);
            return applied;
        }

        public static bool TryRecordChallengeProgress(string challengeId, int amount, int target, out bool completedNow)
        {
            completedNow = false;
            if (string.IsNullOrWhiteSpace(challengeId) || amount <= 0 || target <= 0) return false;
            CompetitiveProfileData p = Profile;
            NormalizeProfile(p);
            challengeId = SafeId(challengeId, 64);
            target = Clamp(target, 1, 100000000);

            ChallengeProgressEntry entry = null;
            for (int i = 0; i < p.challengeProgress.Count; i++)
            {
                if (p.challengeProgress[i] != null && string.Equals(p.challengeProgress[i].id, challengeId, StringComparison.Ordinal))
                {
                    entry = p.challengeProgress[i];
                    break;
                }
            }
            if (entry == null)
            {
                entry = new ChallengeProgressEntry { id = challengeId, progress = 0, target = target, completed = false, completedUtc = "" };
                p.challengeProgress.Add(entry);
                TrimEnd(p.challengeProgress, MaxChallenges);
            }

            if (entry.completed)
            {
                entry.target = target;
                return true;
            }

            entry.target = target;
            long next = (long)entry.progress + amount;
            entry.progress = next > 100000000L ? 100000000 : (int)next;
            if (entry.progress >= entry.target)
            {
                entry.progress = entry.target;
                entry.completed = true;
                entry.completedUtc = DateTime.UtcNow.ToString("o");
                completedNow = true;
                Unlock(p, "CHALLENGE_" + challengeId.ToUpperInvariant());
            }
            Save();
            return true;
        }

        public static ChallengeProgressEntry GetChallengeProgress(string challengeId)
        {
            if (string.IsNullOrWhiteSpace(challengeId)) return null;
            CompetitiveProfileData p = Profile;
            for (int i = 0; i < p.challengeProgress.Count; i++)
            {
                ChallengeProgressEntry e = p.challengeProgress[i];
                if (e != null && string.Equals(e.id, challengeId, StringComparison.Ordinal))
                    return new ChallengeProgressEntry { id = e.id, progress = e.progress, target = e.target, completed = e.completed, completedUtc = e.completedUtc };
            }
            return null;
        }

        public static List<MatchHistoryRecord> GetMatchHistorySnapshot(int max = 30)
        {
            CompetitiveProfileData p = Profile;
            max = Clamp(max, 0, MaxHistory);
            var list = new List<MatchHistoryRecord>(Math.Min(max, p.history.Count));
            for (int i = 0; i < p.history.Count && i < max; i++)
            {
                MatchHistoryRecord src = p.history[i];
                if (src == null) continue;
                list.Add(new MatchHistoryRecord
                {
                    matchId = src.matchId,
                    timestampUtc = src.timestampUtc,
                    mapName = src.mapName,
                    result = src.result,
                    ctScore = src.ctScore,
                    tScore = src.tScore,
                    kills = src.kills,
                    deaths = src.deaths,
                    mmrDelta = src.mmrDelta,
                    mmrAfter = src.mmrAfter,
                    xpDelta = src.xpDelta,
                    season = src.season
                });
            }
            return list;
        }

        public static bool HasRecordedMatch(string matchId)
        {
            if (string.IsNullOrWhiteSpace(matchId)) return false;
            return Profile.recordedMatchIds.Contains(matchId);
        }

        /// <summary>Explicit season reset. Keeps identity/stats history-safe by archiving season counters and incrementing season.</summary>
        public static bool ResetSeason(int newSeason = 0, bool resetMmrToBaseline = false)
        {
            CompetitiveProfileData p = Profile;
            NormalizeProfile(p);
            int targetSeason = newSeason > 0 ? Clamp(newSeason, 1, 9999) : Clamp(p.season + 1, 1, 9999);
            if (targetSeason == p.season && !resetMmrToBaseline) return false;
            p.season = targetSeason;
            p.seasonStartedUtc = DateTime.UtcNow.ToString("o");
            p.seasonXp = 0;
            p.seasonMatches = 0;
            p.seasonWins = 0;
            p.seasonLosses = 0;
            p.seasonBestMmr = p.mmr;
            p.placementMatchesPlayed = 0;
            if (resetMmrToBaseline)
            {
                p.mmr = 1000;
                p.seasonBestMmr = 1000;
            }
            Save();
            return true;
        }

        private static int CalculateMatchXp(bool won, bool draw, int kills, int headshots, int defuses)
        {
            int baseXp = draw ? XpPerMatchDraw : (won ? XpPerMatchWin : XpPerMatchLoss);
            long total = (long)baseXp + (long)Math.Max(0, kills) * XpPerKill + (long)Math.Max(0, headshots) * XpPerHeadshot + (long)Math.Max(0, defuses) * XpPerDefuse;
            if (total < 0) return 0;
            if (total > 5000) return 5000;
            return (int)total;
        }

        private static int AddXpInternal(CompetitiveProfileData p, int amount)
        {
            if (amount == 0) return 0;
            long xp = (long)p.xp + amount;
            if (xp < 0) xp = 0;
            if (xp > 100000000) xp = 100000000;

            // If negative XP was applied, clamp level down only by recomputing from floor (never below 1).
            int level = Math.Max(1, p.level);
            int applied = (int)(xp - p.xp);
            p.xp = (int)xp;
            long seasonXp = (long)p.seasonXp + Math.Max(0, amount);
            p.seasonXp = seasonXp > 100000000L ? 100000000 : (int)seasonXp;

            while (level < MaxLevel)
            {
                int need = GetXpForLevel(level);
                if (p.xp < need) break;
                p.xp -= need;
                level++;
            }
            if (level >= MaxLevel)
            {
                level = MaxLevel;
                int cap = GetXpForLevel(MaxLevel);
                if (p.xp > cap) p.xp = cap;
            }

            // Negative adjustment: keep level/xp consistent and non-corrupt.
            while (p.xp < 0 && level > 1)
            {
                level--;
                p.xp += GetXpForLevel(level);
            }
            if (p.xp < 0) p.xp = 0;

            p.level = level;
            return applied;
        }

        private static void EvaluateAchievements(CompetitiveProfileData p, bool won)
        {
            if (won && p.totalWins >= 1) Unlock(p, "PRIMEIRA_VITORIA");
            if (p.totalHeadshots >= 10) Unlock(p, "MESTRE_HEADSHOT");
            if (p.totalBombsDefused >= 1) Unlock(p, "DESARMADOR");
            if (p.mmr >= 1550) Unlock(p, "ELITE_TACTICAL");
            if (p.totalWins >= 25) Unlock(p, "VETERANO_25");
            if (p.level >= 10) Unlock(p, "NIVEL_10");
            if (p.seasonWins >= 10) Unlock(p, "TEMPORADA_10_VITORIAS");
        }

        private static void EvaluateMatchChallenges(CompetitiveProfileData p, bool won, bool draw, int kills, int headshots, int defuses)
        {
            // Built-in challenge hooks (safe defaults). External systems can call TryRecordChallengeProgress.
            TryRecordChallengeProgressInternal(p, "matches_played", 1, 100);
            if (won) TryRecordChallengeProgressInternal(p, "wins", 1, 50);
            if (kills > 0) TryRecordChallengeProgressInternal(p, "kills", kills, 500);
            if (headshots > 0) TryRecordChallengeProgressInternal(p, "headshots", headshots, 100);
            if (defuses > 0) TryRecordChallengeProgressInternal(p, "defuses", defuses, 25);
            if (!draw && won && kills >= 20) Unlock(p, "PARTIDA_DOMINANTE");
        }

        private static void TryRecordChallengeProgressInternal(CompetitiveProfileData p, string id, int amount, int target)
        {
            if (p == null || string.IsNullOrEmpty(id) || amount <= 0) return;
            ChallengeProgressEntry entry = null;
            for (int i = 0; i < p.challengeProgress.Count; i++)
            {
                var e = p.challengeProgress[i];
                if (e != null && string.Equals(e.id, id, StringComparison.Ordinal)) { entry = e; break; }
            }
            if (entry == null)
            {
                if (p.challengeProgress.Count >= MaxChallenges) return;
                entry = new ChallengeProgressEntry { id = id, target = target, progress = 0, completed = false, completedUtc = "" };
                p.challengeProgress.Add(entry);
            }
            if (entry.completed) return;
            entry.target = target;
            long next = (long)entry.progress + amount;
            entry.progress = next > 100000000L ? 100000000 : (int)next;
            if (entry.progress >= entry.target)
            {
                entry.progress = entry.target;
                entry.completed = true;
                entry.completedUtc = DateTime.UtcNow.ToString("o");
                Unlock(p, "CHALLENGE_" + id.ToUpperInvariant());
            }
        }

        private static void Unlock(CompetitiveProfileData p, string id)
        {
            if (string.IsNullOrWhiteSpace(id) || p == null) return;
            id = SafeId(id, 64);
            if (p.unlockedAchievements.Contains(id)) return;
            p.unlockedAchievements.Add(id);
            TrimEnd(p.unlockedAchievements, MaxAchievements);
            OnAchievementUnlocked?.Invoke(id);
        }

        public static void Load()
        {
            string path = SavePath;
            CompetitiveProfileData loaded = null;
            LastPersistenceError = null;
            _persistenceLocked = false;

            if (path != null)
            {
                bool primaryExists = File.Exists(path);
                bool loadedPrimary = primaryExists && TryReadProfile(path, out loaded, out _);
                bool backupExists = File.Exists(path + ".bak");

                if (!loadedPrimary && backupExists && TryReadProfile(path + ".bak", out loaded, out _))
                {
                    LastPersistenceError = "Perfil competitivo recuperado do backup.";
                }
                else if (primaryExists && !loadedPrimary)
                {
                    LastPersistenceError = "Não foi possível ler o perfil competitivo.";
                    if (!backupExists)
                    {
                        // Preserve corrupt primary evidence before allowing a fresh profile to be saved.
                        bool quarantined = QuarantineCorruptPrimary(path);
                        _persistenceLocked = !quarantined;
                        if (quarantined)
                            LastPersistenceError += " Cópia de segurança do arquivo corrompido criada.";
                    }
                }
                else if (!primaryExists && backupExists)
                {
                    LastPersistenceError = "Não foi possível ler o backup do perfil competitivo.";
                }
            }

            _profile = NormalizeProfile(loaded);

            // If we quarantined a corrupt primary with no backup, keep a fresh in-memory profile
            // but do not persist until a successful explicit recovery/save path is possible.
            // (Locked state is only meaningful for disk-backed mode.)
            if (path == null) _persistenceLocked = false;
        }

        private static bool QuarantineCorruptPrimary(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                string quarantine = path + ".corrupt";
                if (!File.Exists(quarantine))
                    File.Copy(path, quarantine, false);
                return File.Exists(quarantine);
            }
            catch (Exception)
            {
                // Best effort: locking still prevents overwrite.
                return false;
            }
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
            if (_persistenceLocked)
            {
                LastPersistenceError = "Salvamento bloqueado: perfil primário corrompido sem backup confiável.";
                return;
            }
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
            _persistenceLocked = false;
            LastPersistenceError = null;
        }

        /// <summary>Normalizes incomplete/legacy JSON without erasing valid history or changing its IDs.</summary>
        public static CompetitiveProfileData NormalizeProfile(CompetitiveProfileData profile)
        {
            var p = profile ?? new CompetitiveProfileData();
            p.recordedMatchIds ??= new List<string>();
            p.unlockedAchievements ??= new List<string>();
            p.history ??= new List<MatchHistoryRecord>();
            p.challengeProgress ??= new List<ChallengeProgressEntry>();
            p.recordedMatchIds.RemoveAll(string.IsNullOrWhiteSpace);
            p.unlockedAchievements.RemoveAll(string.IsNullOrWhiteSpace);
            p.history.RemoveAll(item => item == null);
            p.challengeProgress.RemoveAll(item => item == null || string.IsNullOrWhiteSpace(item.id));
            Trim(p.recordedMatchIds, MaxRecordedMatchIds);
            TrimEnd(p.unlockedAchievements, MaxAchievements);
            TrimEnd(p.challengeProgress, MaxChallenges);
            if (p.history.Count > MaxHistory) p.history.RemoveRange(MaxHistory, p.history.Count - MaxHistory);
            p.version = Math.Max(1, p.version <= 0 ? ProfileVersion : p.version);
            p.season = Clamp(p.season, 1, 9999);
            p.seasonStartedUtc = SafeName(p.seasonStartedUtc, "");
            p.mmr = Clamp(p.mmr, 100, 10000);
            p.placementMatchesPlayed = Counter(p.placementMatchesPlayed);
            p.totalWins = Counter(p.totalWins); p.totalLosses = Counter(p.totalLosses);
            p.totalKills = Counter(p.totalKills); p.totalDeaths = Counter(p.totalDeaths);
            p.totalHeadshots = Counter(p.totalHeadshots); p.totalBombsDefused = Counter(p.totalBombsDefused);
            p.abandons = Counter(p.abandons);
            p.xp = Clamp(p.xp, 0, 100000000);
            p.level = Clamp(p.level <= 0 ? 1 : p.level, 1, MaxLevel);
            p.seasonXp = Clamp(p.seasonXp, 0, 100000000);
            p.seasonMatches = Counter(p.seasonMatches);
            p.seasonWins = Counter(p.seasonWins);
            p.seasonLosses = Counter(p.seasonLosses);
            p.seasonBestMmr = Clamp(p.seasonBestMmr <= 0 ? p.mmr : p.seasonBestMmr, 100, 10000);
            if (p.seasonBestMmr < p.mmr) p.seasonBestMmr = p.mmr;

            foreach (var item in p.history)
            {
                item.matchId = SafeName(item.matchId, "");
                item.timestampUtc = SafeName(item.timestampUtc, "");
                item.mapName = SafeName(item.mapName, "UNKNOWN");
                item.result = SafeName(item.result, "UNKNOWN");
                item.kills = Counter(item.kills); item.deaths = Counter(item.deaths);
                item.ctScore = Counter(item.ctScore); item.tScore = Counter(item.tScore);
                item.mmrDelta = Clamp(item.mmrDelta, -10000, 10000);
                item.mmrAfter = Clamp(item.mmrAfter <= 0 ? p.mmr : item.mmrAfter, 100, 10000);
                item.xpDelta = Clamp(item.xpDelta, -100000, 100000);
                item.season = item.season <= 0 ? p.season : Clamp(item.season, 1, 9999);
            }

            for (int i = 0; i < p.challengeProgress.Count; i++)
            {
                ChallengeProgressEntry c = p.challengeProgress[i];
                c.id = SafeId(c.id, 64);
                c.target = Clamp(c.target <= 0 ? 1 : c.target, 1, 100000000);
                c.progress = Clamp(c.progress, 0, 100000000);
                if (c.progress > c.target) c.progress = c.target;
                c.completed = c.completed || c.progress >= c.target;
                if (c.completed && c.progress < c.target) c.progress = c.target;
                c.completedUtc = SafeName(c.completedUtc, "");
            }

            // Reconcile level/xp to deterministic bounds without erasing progress.
            EnsureLevelConsistency(p);
            return p;
        }

        private static void EnsureLevelConsistency(CompetitiveProfileData p)
        {
            if (p.level < 1) p.level = 1;
            if (p.level > MaxLevel) p.level = MaxLevel;
            if (p.xp < 0) p.xp = 0;
            // Do not auto-level-up from xp here (would double-apply); only clamp overflow.
            int need = GetXpForLevel(p.level);
            if (p.level < MaxLevel && p.xp >= need)
            {
                // Keep deterministic: convert overflow into levels.
                while (p.level < MaxLevel && p.xp >= GetXpForLevel(p.level))
                {
                    p.xp -= GetXpForLevel(p.level);
                    p.level++;
                }
            }
            if (p.level >= MaxLevel)
            {
                int cap = GetXpForLevel(MaxLevel);
                if (p.xp > cap) p.xp = cap;
            }
        }

        private static int Counter(int value) => Clamp(value, 0, 100000000);
        private static int Clamp(int value, int min, int max) => value < min ? min : (value > max ? max : value);
        private static string SafeName(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback ?? "";
            value = value.Trim();
            return value.Length <= 96 ? value : value.Substring(0, 96);
        }
        private static string SafeId(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return "unknown";
            var chars = new List<char>(value.Length);
            for (int i = 0; i < value.Length && chars.Count < max; i++)
            {
                char c = value[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.';
                chars.Add(ok ? c : '_');
            }
            return chars.Count == 0 ? "unknown" : new string(chars.ToArray());
        }
        private static void Trim<T>(List<T> list, int count)
        {
            if (list.Count > count) list.RemoveRange(0, list.Count - count);
        }
        private static void TrimEnd<T>(List<T> list, int count)
        {
            if (list.Count > count) list.RemoveRange(count, list.Count - count);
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
            var scope = new TestingScope(_profile, _isolated, _isolatedPath, LastPersistenceError, _persistenceLocked,
                OnMatchRecorded, OnAchievementUnlocked, OnLevelChanged);
            _isolated = true; _isolatedPath = fixtureFile; _profile = null; LastPersistenceError = null; _persistenceLocked = false;
            OnMatchRecorded = null; OnAchievementUnlocked = null; OnLevelChanged = null;
            return scope;
        }

        private sealed class TestingScope : IDisposable
        {
            private readonly CompetitiveProfileData _previous;
            private readonly bool _wasIsolated;
            private readonly string _path, _error;
            private readonly bool _locked;
            private readonly Action<MatchRecordedEventArgs> _onMatch;
            private readonly Action<string> _onAch;
            private readonly Action<int, int> _onLevel;
            private bool _disposed;
            public TestingScope(CompetitiveProfileData previous, bool wasIsolated, string path, string error, bool locked,
                Action<MatchRecordedEventArgs> onMatch, Action<string> onAch, Action<int, int> onLevel)
            { _previous = previous; _wasIsolated = wasIsolated; _path = path; _error = error; _locked = locked; _onMatch = onMatch; _onAch = onAch; _onLevel = onLevel; }
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _profile = _previous; _isolated = _wasIsolated; _isolatedPath = _path; LastPersistenceError = _error; _persistenceLocked = _locked;
                OnMatchRecorded = _onMatch; OnAchievementUnlocked = _onAch; OnLevelChanged = _onLevel;
            }
        }
    }
}
