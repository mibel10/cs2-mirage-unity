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
        GoldArabesque = 5
    }

    public static class WeaponSkinManager
    {
        public static WeaponSkinId ActiveSkin { get; private set; } = WeaponSkinId.Default;
        public static event Action<WeaponSkinId> OnSkinChanged;

        private static readonly Dictionary<WeaponSkinId, Material> CachedMaterials = new Dictionary<WeaponSkinId, Material>();
        private static bool _loaded;

        public static void LoadSavedSkin()
        {
            if (_loaded) return;
            _loaded = true;
            ActiveSkin = (WeaponSkinId)PlayerPrefs.GetInt("CS2_ActiveSkin", 0);
        }

        public static void SetSkin(WeaponSkinId skin)
        {
            _loaded = true;
            ActiveSkin = skin;
            PlayerPrefs.SetInt("CS2_ActiveSkin", (int)skin);
            PlayerPrefs.Save();
            OnSkinChanged?.Invoke(skin);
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
                default: return "Default (Factory New)";
            }
        }

        public static Material GetSkinMaterial(WeaponSkinId skin)
        {
            if (skin == WeaponSkinId.Default) return null;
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
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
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
                    }
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
