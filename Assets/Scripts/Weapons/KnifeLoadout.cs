using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    // Presentation only. All four models still use WeaponId.Knife and its host-validated stats.
    public enum KnifeModelId { Karambit = 0, Butterfly = 1, Stiletto = 2, Classic = 3 }

    /// <summary>Persistent knife loadout/inventory with deterministic IDs and ownership validation.</summary>
    public static class KnifeLoadout
    {
        public const int Count = 4;
        private const string LegacyPreference = "Mirage.KnifeModel";
        private const string FileName = "knife_inventory_v1.json";
        private const int SaveVersion = 1;
        private const int DefaultOwnedMask = (1 << Count) - 1; // all current knives owned by default

        [Serializable]
        private sealed class Save
        {
            public int version = SaveVersion;
            public int selected = (int)KnifeModelId.Karambit;
            public int ownedMask = DefaultOwnedMask;
            public List<int> ownedIds = new List<int>();
            public List<string> grantedIds = new List<string>();
        }

        private static bool loaded;
        private static Save state;
        private static string lastError;
        public static event Action<KnifeModelId> Changed;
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

        public static KnifeModelId Selected
        {
            get
            {
                Save s = State;
                return IsValid(s.selected) ? (KnifeModelId)s.selected : KnifeModelId.Karambit;
            }
        }

        public static bool IsValid(int id) => id >= 0 && id < Count;

        public static string Name(KnifeModelId id) => id switch
        {
            KnifeModelId.Butterfly => "Butterfly Knife",
            KnifeModelId.Stiletto => "Stiletto Knife",
            KnifeModelId.Classic => "Classic Knife",
            _ => "Karambit"
        };

        public static bool Owns(KnifeModelId id) => Owns((int)id);
        public static bool Owns(int id)
        {
            if (!IsValid(id)) return false;
            Save s = State;
            if ((s.ownedMask & (1 << id)) != 0) return true;
            return s.ownedIds != null && s.ownedIds.Contains(id);
        }

        public static IReadOnlyList<int> GetOwnedIds()
        {
            var list = new List<int>(Count);
            for (int i = 0; i < Count; i++) if (Owns(i)) list.Add(i);
            return list;
        }

        public static bool CanEquip(KnifeModelId id) => Owns(id);

        public static bool TrySelect(KnifeModelId id)
        {
            if (!CanEquip(id)) return false;
            Save s = State;
            if (s.selected == (int)id)
            {
                Persist(s);
                return true;
            }
            s.selected = (int)id;
            Normalize(s);
            Persist(s);
            state = s;
            loaded = true;
            Changed?.Invoke(id);
            return true;
        }

        public static void Select(KnifeModelId id)
        {
            TrySelect(id);
        }

        public static bool TryGrant(KnifeModelId id, string grantId, out bool changed)
        {
            changed = false;
            if (!IsValid((int)id) || string.IsNullOrWhiteSpace(grantId)) return false;
            grantId = SanitizeId(grantId, 96);
            Save s = Copy(State);
            if (s.grantedIds == null) s.grantedIds = new List<string>();
            if (s.grantedIds.Contains(grantId)) return true; // idempotent
            bool before = OwnsInternal(s, (int)id);
            s.ownedMask |= 1 << (int)id;
            if (s.ownedIds == null) s.ownedIds = new List<int>();
            if (!s.ownedIds.Contains((int)id)) s.ownedIds.Add((int)id);
            s.grantedIds.Add(grantId);
            if (s.grantedIds.Count > 128) s.grantedIds.RemoveRange(0, s.grantedIds.Count - 128);
            Normalize(s);
            changed = !before && OwnsInternal(s, (int)id);
            Persist(s);
            state = s;
            loaded = true;
            return true;
        }

        public static void Load()
        {
            Save loadedSave = null;
            lastError = null;

            if (TryReadFile(SavePath, out Save fileSave, out _))
            {
                loadedSave = fileSave;
            }
            else if (File.Exists(SavePath))
            {
                if (TryReadFile(SavePath + ".bak", out Save bak, out _))
                {
                    loadedSave = bak;
                    lastError = "Inventário de facas recuperado do backup.";
                }
                else
                {
                    lastError = "Não foi possível ler o inventário de facas.";
                    QuarantineCorrupt(SavePath);
                }
            }

            if (loadedSave == null)
            {
                int legacy = 0;
                try { legacy = PlayerPrefs.GetInt(LegacyPreference, 0); } catch (Exception) { legacy = 0; }
                loadedSave = new Save { selected = legacy, ownedMask = DefaultOwnedMask, ownedIds = DefaultOwnedIds() };
            }

            state = Normalize(loadedSave);
            loaded = true;
            if (!File.Exists(SavePath) && lastError == null)
                Persist(state);
        }

        public static void ResetForTesting()
        {
            state = Normalize(new Save { selected = 0, ownedMask = DefaultOwnedMask, ownedIds = DefaultOwnedIds() });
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

                // Mirror legacy preference for compatibility.
                PlayerPrefs.SetInt(LegacyPreference, save.selected);
                PlayerPrefs.Save();
                lastError = null;
                return true;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                try { PlayerPrefs.SetInt(LegacyPreference, Normalize(save).selected); PlayerPrefs.Save(); } catch (Exception) { }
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
                if (new FileInfo(path).Length > 64 * 1024) throw new InvalidDataException("Inventário de facas excede limite.");
                var parsed = JsonUtility.FromJson<Save>(File.ReadAllText(path));
                if (parsed == null) throw new InvalidDataException("Inventário de facas inválido.");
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
            catch (Exception) { }
        }

        private static Save Normalize(Save s)
        {
            if (s == null) s = new Save();
            if (s.version <= 0) s.version = SaveVersion;
            s.version = SaveVersion;
            int validMask = (1 << Count) - 1;
            s.ownedMask = (s.ownedMask & validMask) | DefaultOwnedMask; // default knives remain owned

            if (s.ownedIds == null) s.ownedIds = new List<int>();
            var dedup = new List<int>(s.ownedIds.Count);
            for (int i = 0; i < s.ownedIds.Count; i++)
            {
                int id = s.ownedIds[i];
                if (!IsValid(id) || dedup.Contains(id)) continue;
                dedup.Add(id);
                s.ownedMask |= 1 << id;
            }
            for (int i = 0; i < Count; i++)
            {
                if (((s.ownedMask & (1 << i)) != 0) && !dedup.Contains(i)) dedup.Add(i);
            }
            dedup.Sort();
            s.ownedIds = dedup;

            if (s.grantedIds == null) s.grantedIds = new List<string>();
            s.grantedIds.RemoveAll(string.IsNullOrWhiteSpace);
            for (int i = 0; i < s.grantedIds.Count; i++) s.grantedIds[i] = SanitizeId(s.grantedIds[i], 96);
            if (s.grantedIds.Count > 128) s.grantedIds.RemoveRange(0, s.grantedIds.Count - 128);

            if (!IsValid(s.selected) || !OwnsInternal(s, s.selected))
                s.selected = (int)KnifeModelId.Karambit;
            return s;
        }

        private static bool OwnsInternal(Save s, int id)
        {
            if (s == null || !IsValid(id)) return false;
            if ((s.ownedMask & (1 << id)) != 0) return true;
            return s.ownedIds != null && s.ownedIds.Contains(id);
        }

        private static Save Copy(Save s)
        {
            Normalize(s);
            return new Save
            {
                version = s.version,
                selected = s.selected,
                ownedMask = s.ownedMask,
                ownedIds = s.ownedIds != null ? new List<int>(s.ownedIds) : new List<int>(),
                grantedIds = s.grantedIds != null ? new List<string>(s.grantedIds) : new List<string>()
            };
        }

        private static List<int> DefaultOwnedIds()
        {
            var list = new List<int>(Count);
            for (int i = 0; i < Count; i++) list.Add(i);
            return list;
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
