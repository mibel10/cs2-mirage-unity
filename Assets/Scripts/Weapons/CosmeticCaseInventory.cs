using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    public static class CosmeticCaseCatalog
    {
        public const int TicketCount = 10000;
        public const int DropCount = 8;
        private static readonly int[] Weights = { 2800, 2400, 1600, 1200, 800, 600, 400, 200 };
        public static WeaponSkinId SkinAt(int index)
        {
            if (index < 0 || index >= DropCount) throw new ArgumentOutOfRangeException(nameof(index));
            return (WeaponSkinId)(6 + index);
        }
        public static int WeightAt(int index)
        {
            if (index < 0 || index >= DropCount) throw new ArgumentOutOfRangeException(nameof(index));
            return Weights[index];
        }

        public static WeaponSkinId Roll(int ticket)
        {
            if (ticket < 0 || ticket >= TicketCount) throw new ArgumentOutOfRangeException(nameof(ticket));
            for (int i = 0; i < Weights.Length; i++)
            {
                if (ticket < Weights[i]) return SkinAt(i);
                ticket -= Weights[i];
            }
            throw new InvalidOperationException("Invalid cosmetic drop table.");
        }
    }

    /// <summary>Local cosmetic collection with deterministic IDs, ownership validation, and corruption-safe persistence.</summary>
    public static class CosmeticCaseInventory
    {
        private const string LegacyKey = "Mirage.CosmeticCollection.v1";
        private const string FileName = "cosmetic_inventory_v2.json";
        private const int SaveVersion = 2;
        private const int MaxOpened = 100000000;

        [Serializable]
        private sealed class Save
        {
            public int version = SaveVersion;
            public int unlocked = 63; // The six existing finishes remain available.
            public int opened;
            public int lastSkin;
            public List<int> ownedSkinIds = new List<int>();
            public List<string> grantedIds = new List<string>();
        }

        private static Save state;
        private static bool loaded;
        private static string lastError;
        public static event Action Changed;
        public static string LastError => lastError;
        private static string SavePath => Path.Combine(Application.persistentDataPath, FileName);

        private static Save State
        {
            get
            {
                if (!loaded) Load();
                return state;
            }
        }

        public static int OpenedCount => State.opened;
        public static WeaponSkinId LastReward => (WeaponSkinId)State.lastSkin;

        public static bool Owns(WeaponSkinId skin) => Owns((int)skin);
        public static bool Owns(int skinId)
        {
            if (!WeaponSkinManager.IsValid(skinId)) return false;
            Save s = State;
            if ((s.unlocked & (1 << skinId)) != 0) return true;
            return s.ownedSkinIds != null && s.ownedSkinIds.Contains(skinId);
        }

        public static IReadOnlyList<int> GetOwnedSkinIds()
        {
            Save s = State;
            var list = new List<int>(WeaponSkinManager.Count);
            for (int i = 0; i < WeaponSkinManager.Count; i++)
            {
                if (Owns(i)) list.Add(i);
            }
            return list;
        }

        public static bool CanEquipSkin(WeaponSkinId skin) => Owns(skin);

        public static WeaponSkinId OpenFreeCase()
        {
            return OpenCaseWithTicket(UnityEngine.Random.Range(0, CosmeticCaseCatalog.TicketCount), "free_case");
        }

        /// <summary>Deterministic case open for tests/server-authoritative hooks. ticket must be in [0, TicketCount).</summary>
        public static WeaponSkinId OpenCaseWithTicket(int ticket, string source = "case")
        {
            if (ticket < 0 || ticket >= CosmeticCaseCatalog.TicketCount)
                throw new ArgumentOutOfRangeException(nameof(ticket));
            WeaponSkinId reward = CosmeticCaseCatalog.Roll(ticket);
            Save s = Copy(State);
            int maskBit = 1 << (int)reward;
            bool wasOwned = (s.unlocked & maskBit) != 0 || (s.ownedSkinIds != null && s.ownedSkinIds.Contains((int)reward));

            s.unlocked |= maskBit;
            EnsureOwnedList(s);
            if (!s.ownedSkinIds.Contains((int)reward)) s.ownedSkinIds.Add((int)reward);
            s.opened = s.opened < MaxOpened ? s.opened + 1 : MaxOpened;
            s.lastSkin = (int)reward;

            string grantId = BuildGrantId(source, s.opened, ticket, (int)reward);
            if (s.grantedIds == null) s.grantedIds = new List<string>();
            if (!s.grantedIds.Contains(grantId))
            {
                s.grantedIds.Add(grantId);
                if (s.grantedIds.Count > 256) s.grantedIds.RemoveRange(0, s.grantedIds.Count - 256);
            }

            Normalize(s);
            // Persist the actual reward BEFORE the UI animation/reveal; a UI failure must not reroll it.
            if (!Persist(s))
            {
                // Keep in-memory state consistent even if disk write failed.
                state = s;
                loaded = true;
                Changed?.Invoke();
                return reward;
            }

            state = s;
            loaded = true;
            Changed?.Invoke();
            return reward;
        }

        public static bool TryGrantSkin(WeaponSkinId skin, string grantId, out bool changed)
        {
            changed = false;
            if (!WeaponSkinManager.IsValid((int)skin)) return false;
            if (string.IsNullOrWhiteSpace(grantId)) return false;
            grantId = SanitizeId(grantId, 96);

            Save s = Copy(State);
            if (s.grantedIds == null) s.grantedIds = new List<string>();
            if (s.grantedIds.Contains(grantId))
            {
                // Idempotent: duplicate grant ignored safely.
                return true;
            }

            EnsureOwnedList(s);
            int beforeMask = s.unlocked;
            s.unlocked |= 1 << (int)skin;
            if (!s.ownedSkinIds.Contains((int)skin)) s.ownedSkinIds.Add((int)skin);
            s.grantedIds.Add(grantId);
            if (s.grantedIds.Count > 256) s.grantedIds.RemoveRange(0, s.grantedIds.Count - 256);
            Normalize(s);

            changed = beforeMask != s.unlocked || !OwnsInternalBeforePersist(State, (int)skin);
            Persist(s);
            state = s;
            loaded = true;
            if (changed) Changed?.Invoke();
            return true;
        }

        private static bool OwnsInternalBeforePersist(Save s, int skinId)
        {
            if (s == null || !WeaponSkinManager.IsValid(skinId)) return false;
            if ((s.unlocked & (1 << skinId)) != 0) return true;
            return s.ownedSkinIds != null && s.ownedSkinIds.Contains(skinId);
        }

        public static void Load()
        {
            Save loadedSave = null;
            lastError = null;

            // Primary: file.
            if (TryReadFile(SavePath, out Save fileSave, out string fileError))
            {
                loadedSave = fileSave;
            }
            else if (File.Exists(SavePath))
            {
                if (TryReadFile(SavePath + ".bak", out Save bak, out _))
                {
                    loadedSave = bak;
                    lastError = "Inventário cosmético recuperado do backup.";
                }
                else
                {
                    lastError = "Não foi possível ler o inventário cosmético.";
                    QuarantineCorrupt(SavePath);
                }
            }

            // Legacy migration from PlayerPrefs when file is absent/unreadable.
            if (loadedSave == null)
            {
                string raw = PlayerPrefs.GetString(LegacyKey, "");
                if (!string.IsNullOrEmpty(raw))
                {
                    try
                    {
                        var legacy = JsonUtility.FromJson<Save>(raw);
                        if (legacy != null) loadedSave = legacy;
                    }
                    catch (Exception) { /* ignore corrupt legacy */ }
                }
            }

            state = Normalize(loadedSave ?? new Save());
            loaded = true;

            // If we recovered/migrated from legacy or backup, persist normalized state.
            if (loadedSave != null && !File.Exists(SavePath) && lastError == null)
            {
                Persist(state);
            }
        }

        public static void ResetForTesting()
        {
            state = Normalize(new Save());
            loaded = true;
            lastError = null;
        }

        private static bool Persist(Save save)
        {
            try
            {
                Normalize(save);
                string json = JsonUtility.ToJson(save, true);
                string dir = Path.GetDirectoryName(SavePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(SavePath))
                {
                    bool healthy = TryReadFile(SavePath, out _, out _);
                    File.Replace(tmp, SavePath, healthy ? SavePath + ".bak" : null);
                }
                else File.Move(tmp, SavePath);

                // Mirror to legacy PlayerPrefs for backward compatibility with older readers.
                PlayerPrefs.SetString(LegacyKey, JsonUtility.ToJson(save));
                PlayerPrefs.Save();
                lastError = null;
                return true;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                try
                {
                    PlayerPrefs.SetString(LegacyKey, JsonUtility.ToJson(Normalize(save)));
                    PlayerPrefs.Save();
                }
                catch (Exception) { /* best effort */ }
                return false;
            }
        }

        private static bool TryReadFile(string path, out Save save, out string error)
        {
            save = null;
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                if (new FileInfo(path).Length > 256 * 1024) throw new InvalidDataException("Inventário cosmético excede limite.");
                var parsed = JsonUtility.FromJson<Save>(File.ReadAllText(path));
                if (parsed == null) throw new InvalidDataException("Inventário cosmético inválido.");
                save = Normalize(parsed);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void QuarantineCorrupt(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                string quarantine = path + ".corrupt";
                if (!File.Exists(quarantine)) File.Copy(path, quarantine, false);
            }
            catch (Exception) { /* best effort */ }
        }

        private static Save Normalize(Save s)
        {
            if (s == null) s = new Save();
            if (s.version <= 0) s.version = SaveVersion;
            if (s.version > SaveVersion) s.version = SaveVersion;
            int validMask = (1 << WeaponSkinManager.Count) - 1;
            s.unlocked = (s.unlocked & validMask) | 63; // baseline defaults always owned
            s.opened = Math.Max(0, Math.Min(MaxOpened, s.opened));
            if (!WeaponSkinManager.IsValid(s.lastSkin)) s.lastSkin = 0;

            EnsureOwnedList(s);
            var dedup = new List<int>(s.ownedSkinIds.Count);
            for (int i = 0; i < s.ownedSkinIds.Count; i++)
            {
                int id = s.ownedSkinIds[i];
                if (!WeaponSkinManager.IsValid(id)) continue;
                if (dedup.Contains(id)) continue;
                dedup.Add(id);
                s.unlocked |= 1 << id;
            }
            // Ensure mask and list agree.
            for (int i = 0; i < WeaponSkinManager.Count; i++)
            {
                if (((s.unlocked & (1 << i)) != 0) && !dedup.Contains(i)) dedup.Add(i);
            }
            dedup.Sort();
            s.ownedSkinIds = dedup;

            if (s.grantedIds == null) s.grantedIds = new List<string>();
            s.grantedIds.RemoveAll(string.IsNullOrWhiteSpace);
            for (int i = 0; i < s.grantedIds.Count; i++) s.grantedIds[i] = SanitizeId(s.grantedIds[i], 96);
            if (s.grantedIds.Count > 256) s.grantedIds.RemoveRange(0, s.grantedIds.Count - 256);

            s.version = SaveVersion;
            return s;
        }

        private static void EnsureOwnedList(Save s)
        {
            if (s.ownedSkinIds == null) s.ownedSkinIds = new List<int>();
        }

        private static Save Copy(Save s)
        {
            Normalize(s);
            return new Save
            {
                version = s.version,
                unlocked = s.unlocked,
                opened = s.opened,
                lastSkin = s.lastSkin,
                ownedSkinIds = s.ownedSkinIds != null ? new List<int>(s.ownedSkinIds) : new List<int>(),
                grantedIds = s.grantedIds != null ? new List<string>(s.grantedIds) : new List<string>()
            };
        }

        private static string BuildGrantId(string source, int opened, int ticket, int skinId)
        {
            string safeSource = SanitizeId(source, 24);
            return safeSource + ":" + opened + ":" + ticket + ":" + skinId;
        }

        private static string SanitizeId(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return "id";
            if (value.Length > max) value = value.Substring(0, max);
            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == ':' || c == '.';
                if (!ok) chars[i] = '_';
            }
            return new string(chars);
        }
    }
}
