using System;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    // Presentation only. All four models still use WeaponId.Knife and its host-validated stats.
    public enum KnifeModelId { Karambit = 0, Butterfly = 1, Stiletto = 2, Classic = 3 }

    public static class KnifeLoadout
    {
        public const int Count = 4;
        private const string Preference = "Mirage.KnifeModel";
        private static bool loaded;
        private static KnifeModelId selected;
        public static event Action<KnifeModelId> Changed;

        public static KnifeModelId Selected
        {
            get
            {
                if (!loaded)
                {
                    loaded = true;
                    int saved = PlayerPrefs.GetInt(Preference, 0);
                    selected = IsValid(saved) ? (KnifeModelId)saved : KnifeModelId.Karambit;
                }
                return selected;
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

        public static void Select(KnifeModelId id)
        {
            if (!IsValid((int)id) || Selected == id) return;
            selected = id;
            PlayerPrefs.SetInt(Preference, (int)id);
            PlayerPrefs.Save();
            Changed?.Invoke(id);
        }
    }
}
