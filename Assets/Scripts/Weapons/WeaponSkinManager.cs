using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    public enum WeaponSkinId
    {
        Default = 0,
        DopplerSapphire = 1,
        Fade = 2,
        Asiimov = 3,
        CrimsonWeb = 4,
        GoldArabesque = 5,
        ArcticCircuit = 6,
        CopperCarbon = 7,
        VerdantCamo = 8,
        Monochrome = 9,
        NeonPulse = 10,
        SolarFlare = 11,
        VioletStorm = 12,
        ReactorCore = 13
    }

    public static class WeaponSkinManager
    {
        public const int Count = 14;
        private const string PrefKey = "CS2_ActiveSkin";
        private static readonly Dictionary<WeaponSkinId, Material> CachedMaterials = new Dictionary<WeaponSkinId, Material>();
        private static bool _loaded;

        public static WeaponSkinId ActiveSkin { get; private set; } = WeaponSkinId.Default;
        public static event Action<WeaponSkinId> OnSkinChanged;

        public static void LoadSavedSkin()
        {
            if (_loaded) return;
            _loaded = true;
            int saved = 0;
            try { saved = PlayerPrefs.GetInt(PrefKey, 0); }
            catch (Exception) { saved = 0; }

            WeaponSkinId candidate = IsValid(saved) ? (WeaponSkinId)saved : WeaponSkinId.Default;
            if (!CosmeticCaseInventory.Owns(candidate))
                candidate = WeaponSkinId.Default;

            ActiveSkin = candidate;
            // Normalize persisted state if it was invalid/corrupt.
            if (saved != (int)ActiveSkin)
            {
                try
                {
                    PlayerPrefs.SetInt(PrefKey, (int)ActiveSkin);
                    PlayerPrefs.Save();
                }
                catch (Exception) { /* best effort */ }
            }
        }

        public static bool CanEquip(WeaponSkinId skin)
        {
            return IsValid((int)skin) && CosmeticCaseInventory.Owns(skin);
        }

        public static bool TrySetSkin(WeaponSkinId skin)
        {
            if (!CanEquip(skin)) return false;
            _loaded = true;
            if (ActiveSkin == skin)
            {
                // Keep persisted state consistent.
                try { PlayerPrefs.SetInt(PrefKey, (int)skin); PlayerPrefs.Save(); } catch (Exception) { }
                return true;
            }
            ActiveSkin = skin;
            try
            {
                PlayerPrefs.SetInt(PrefKey, (int)skin);
                PlayerPrefs.Save();
            }
            catch (Exception)
            {
                // In-memory equip still applied; caller gets a deterministic state.
            }
            OnSkinChanged?.Invoke(skin);
            return true;
        }

        public static void SetSkin(WeaponSkinId skin)
        {
            TrySetSkin(skin);
        }

        public static string GetSkinDisplayName(WeaponSkinId skin)
        {
            switch (skin)
            {
                case WeaponSkinId.DopplerSapphire: return "Doppler Sapphire";
                case WeaponSkinId.Fade: return "Fade (100%)";
                case WeaponSkinId.Asiimov: return "Asiimov";
                case WeaponSkinId.CrimsonWeb: return "Crimson Web";
                case WeaponSkinId.GoldArabesque: return "Gold Arabesque";
                case WeaponSkinId.ArcticCircuit: return "Arctic Circuit";
                case WeaponSkinId.CopperCarbon: return "Copper Carbon";
                case WeaponSkinId.VerdantCamo: return "Verdant Camo";
                case WeaponSkinId.Monochrome: return "Monochrome";
                case WeaponSkinId.NeonPulse: return "Neon Pulse";
                case WeaponSkinId.SolarFlare: return "Solar Flare";
                case WeaponSkinId.VioletStorm: return "Violet Storm";
                case WeaponSkinId.ReactorCore: return "Reactor Core";
                default: return "Default (Factory New)";
            }
        }

        public static Material GetSkinMaterial(WeaponSkinId skin)
        {
            if (skin == WeaponSkinId.Default || !IsValid((int)skin)) return null;
            if (CachedMaterials.TryGetValue(skin, out Material existing) && existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            Material mat = new Material(shader);
            Texture2D tex = BuildSkinTexture(skin, 128);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            mat.color = Color.white;

            float metallic = (skin == WeaponSkinId.GoldArabesque || skin == WeaponSkinId.DopplerSapphire || skin == WeaponSkinId.Fade) ? 0.85f : 0.25f;
            float smooth = (skin == WeaponSkinId.GoldArabesque || skin == WeaponSkinId.DopplerSapphire || skin == WeaponSkinId.Fade) ? 0.88f : 0.55f;

            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smooth);

            CachedMaterials[skin] = mat;
            return mat;
        }

        private static Texture2D BuildSkinTexture(WeaponSkinId skin, int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = "Mirage finish: " + skin,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear
            };
            for (int y = 0; y < size; y++)
            {
                float ny = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (float)x / size;
                    Color c = Color.white;

                    switch (skin)
                    {
                        case WeaponSkinId.DopplerSapphire:
                            float swirl = Mathf.PerlinNoise(nx * 5f, ny * 5f);
                            c = Color.Lerp(new Color(0.03f, 0.08f, 0.42f), new Color(0.12f, 0.45f, 1.0f), swirl);
                            break;

                        case WeaponSkinId.Fade:
                            float t = Mathf.Clamp01((nx + ny) * 0.5f);
                            if (t < 0.35f) c = Color.Lerp(new Color(0.35f, 0.12f, 0.72f), new Color(0.92f, 0.16f, 0.52f), t / 0.35f);
                            else if (t < 0.72f) c = Color.Lerp(new Color(0.92f, 0.16f, 0.52f), new Color(1.0f, 0.56f, 0.12f), (t - 0.35f) / 0.37f);
                            else c = Color.Lerp(new Color(1.0f, 0.56f, 0.12f), new Color(1.0f, 0.88f, 0.25f), (t - 0.72f) / 0.28f);
                            break;

                        case WeaponSkinId.Asiimov:
                            bool orangeBand = (x + y) % 48 < 14;
                            bool blackStripe = (x + y) % 48 >= 14 && (x + y) % 48 < 20;
                            c = orangeBand ? new Color(0.98f, 0.42f, 0.06f) : (blackStripe ? new Color(0.09f, 0.09f, 0.10f) : new Color(0.94f, 0.94f, 0.96f));
                            break;

                        case WeaponSkinId.CrimsonWeb:
                            float web = Mathf.Abs(Mathf.Sin((nx * 6f + ny * 3f) * Mathf.PI)) * Mathf.Abs(Mathf.Sin((nx * 3f - ny * 6f) * Mathf.PI));
                            c = web < 0.06f ? new Color(0.06f, 0.02f, 0.02f) : new Color(0.68f, 0.06f, 0.07f);
                            break;

                        case WeaponSkinId.GoldArabesque:
                            float g = Mathf.PerlinNoise(nx * 8f, ny * 8f) * 0.2f;
                            c = new Color(0.92f - g * 0.3f, 0.74f - g * 0.3f, 0.20f + g * 0.2f);
                            break;
                        case WeaponSkinId.ArcticCircuit:
                            bool circuit = (x % 28 < 3 && y % 37 < 28) || (y % 37 < 3 && x % 28 < 23);
                            c = circuit ? new Color(.12f, .68f, .86f) : new Color(.77f, .86f, .89f);
                            break;
                        case WeaponSkinId.CopperCarbon:
                            float weave = ((x / 5 + y / 5) % 2 == 0 ? .07f : .15f);
                            c = (x + y) % 53 < 7 ? new Color(.79f, .38f, .18f) : new Color(weave, weave * 1.08f, weave * 1.16f);
                            break;
                        case WeaponSkinId.VerdantCamo:
                            float leaf = Mathf.PerlinNoise(nx * 12, ny * 12);
                            c = leaf < .36f ? new Color(.12f, .20f, .15f) : leaf > .59f ? new Color(.53f, .62f, .35f) : new Color(.24f, .39f, .24f);
                            break;
                        case WeaponSkinId.Monochrome:
                            c = (x / 17 + y / 29) % 3 == 0 ? new Color(.83f, .86f, .88f) : new Color(.11f, .15f, .19f);
                            break;
                        case WeaponSkinId.NeonPulse:
                            float pulse = Mathf.Abs(Mathf.Sin(nx * 22 + Mathf.Sin(ny * 11) * 2));
                            c = pulse > .95f ? new Color(.23f, 1, .74f) : new Color(.04f, .12f, .16f);
                            break;
                        case WeaponSkinId.SolarFlare:
                            float flare = Mathf.PerlinNoise(nx * 5, ny * 7);
                            c = Color.Lerp(new Color(.72f, .13f, .08f), new Color(1, .78f, .18f), flare);
                            break;
                        case WeaponSkinId.VioletStorm:
                            float lightning = Mathf.Abs(Mathf.Sin(nx * 28 + Mathf.PerlinNoise(nx * 7, ny * 6) * 8));
                            c = lightning > .975f ? new Color(.76f, .83f, 1) : Color.Lerp(new Color(.13f, .05f, .29f), new Color(.50f, .20f, .66f), ny);
                            break;
                        case WeaponSkinId.ReactorCore:
                            bool hazard = (x + y * 2) % 47 < 10;
                            c = hazard ? new Color(.98f, .64f, .13f) : (x % 32 < 2 || y % 32 < 2)
                                ? new Color(.29f, .88f, .71f) : new Color(.08f, .18f, .22f);
                            break;
                    }
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply(true, true);
            return tex;
        }

        public static bool IsValid(int id) => id >= 0 && id < Count;

        public static Color Accent(WeaponSkinId skin) => skin switch
        {
            WeaponSkinId.ReactorCore => new Color32(240, 178, 83, 255),
            WeaponSkinId.VioletStorm => new Color32(184, 137, 240, 255),
            WeaponSkinId.SolarFlare => new Color32(249, 136, 78, 255),
            WeaponSkinId.NeonPulse => new Color32(95, 229, 183, 255),
            WeaponSkinId.ArcticCircuit => new Color32(116, 197, 229, 255),
            WeaponSkinId.CopperCarbon => new Color32(198, 125, 85, 255),
            WeaponSkinId.VerdantCamo => new Color32(148, 179, 106, 255),
            _ => new Color32(171, 184, 200, 255)
        };
    }
}
