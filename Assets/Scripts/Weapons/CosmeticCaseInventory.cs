using System;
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

    /// <summary>Local cosmetic collection, never match money or a claim of online entitlement.</summary>
    public static class CosmeticCaseInventory
    {
        private const string Key = "Mirage.CosmeticCollection.v1";
        [Serializable]
        private sealed class Save
        {
            public int version = 1;
            public int unlocked = 63; // The six existing finishes remain available.
            public int opened;
            public int lastSkin;
        }
        private static Save state;
        public static event Action Changed;

        private static Save State
        {
            get
            {
                if (state != null) return state;
                try { state = JsonUtility.FromJson<Save>(PlayerPrefs.GetString(Key, "")); }
                catch (ArgumentException) { state = null; }
                if (state == null || state.version != 1) state = new Save();
                state.unlocked = (state.unlocked & ((1 << WeaponSkinManager.Count) - 1)) | 63;
                state.opened = Math.Max(0, state.opened);
                if (!WeaponSkinManager.IsValid(state.lastSkin)) state.lastSkin = 0;
                return state;
            }
        }

        public static int OpenedCount => State.opened;
        public static WeaponSkinId LastReward => (WeaponSkinId)State.lastSkin;
        public static bool Owns(WeaponSkinId skin) => WeaponSkinManager.IsValid((int)skin) &&
            (State.unlocked & (1 << (int)skin)) != 0;

        public static WeaponSkinId OpenFreeCase()
        {
            WeaponSkinId reward = CosmeticCaseCatalog.Roll(UnityEngine.Random.Range(0, CosmeticCaseCatalog.TicketCount));
            var next = new Save { unlocked = State.unlocked | (1 << (int)reward),
                opened = State.opened < int.MaxValue ? State.opened + 1 : int.MaxValue, lastSkin = (int)reward };
            // Persist the actual reward BEFORE the reel starts; hiding the UI never rerolls it.
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(next));
            PlayerPrefs.Save();
            state = next;
            Changed?.Invoke();
            return reward;
        }
    }
}
