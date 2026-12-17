using System;
using UnityEngine;

namespace CS2Prototype.Core
{
    public static class GameSettingsManager
    {
        public static event Action OnSettingsChanged;

        // Graphics (0=POTATO, 1=Baixo, 2=Médio, 3=Alto, 4=Ultra)
        public static int QualityLevel { get; private set; } = 3;
        public static bool ShadowsEnabled { get; private set; } = true;
        public static bool VSyncEnabled { get; private set; } = false;
        private const int DesktopFpsDefault = 3; // 240 FPS
        private const int MobileFpsDefault = 1; // 60 FPS
        public static int FpsCapIndex { get; private set; } = DesktopFpsDefault;
        public static bool IsFullscreen { get; private set; } = true;

        // Crosshair
        public static int CrosshairColorIndex { get; private set; } = 0;
        public static float CrosshairSize { get; private set; } = 10f;
        public static float CrosshairThickness { get; private set; } = 2f;
        public static float CrosshairGap { get; private set; } = 6f;
        public static bool CrosshairDynamic { get; private set; } = true;
        public static bool CrosshairDot { get; private set; } = false;
        public static bool CrosshairOutline { get; private set; } = true;
        public static float TeamMarkerOpacity { get; private set; } = 0.75f;
        public static float TeamMarkerRange { get; private set; } = 30f;
        public static bool RadarCalloutsEnabled { get; private set; } = true;
        public static float RadarZoom { get; private set; } = 1f;
        public static CrosshairProfile CurrentCrosshairProfile => new CrosshairProfile(CrosshairColorIndex,
            CrosshairSize, CrosshairThickness, CrosshairGap, CrosshairDynamic, CrosshairDot, CrosshairOutline);

        // Useful CS2 Extras
        public static bool ShowFps { get; private set; } = true;
        public static bool LeftHandedViewmodel { get; private set; } = false;
        public static bool ShowSpeedometer { get; private set; } = true;
        public static int TouchControlsMode { get; private set; } = 0; // 0=Auto, 1=On, 2=Off
        public static readonly string[] TouchModeNames = { "AUTO (MOBILE)", "ALWAYS ON", "OFF" };

        public static readonly string[] ColorNames = { "GREEN", "CYAN", "YELLOW", "RED", "WHITE", "MAGENTA" };
        public static readonly Color[] Colors = {
            new Color(0.15f, 1f, 0.25f, 0.95f),
            new Color(0.15f, 0.95f, 1f, 0.95f),
            new Color(1f, 0.92f, 0.15f, 0.95f),
            new Color(1f, 0.22f, 0.20f, 0.95f),
            new Color(1f, 1f, 1f, 0.95f),
            new Color(1f, 0.25f, 0.85f, 0.95f)
        };

        public static readonly int[] FpsCaps = { 30, 60, 144, 240, -1 };
        public static readonly string[] FpsCapNames = { "30 FPS", "60 FPS", "144 FPS", "240 FPS", "UNLIMITED" };
        public static readonly string[] QualityNames = { "POTATO", "BAIXO", "MÉDIO", "ALTO", "ULTRA" };

        private static bool _loaded;
        private static float _nextCrosshairSaveAt;

        public static Color CurrentCrosshairColor => Colors[Mathf.Clamp(CrosshairColorIndex, 0, Colors.Length - 1)];

        public static void LoadAndApply()
        {
            if (!_loaded)
            {
                _loaded = true;
                QualityLevel = Mathf.Clamp(PlayerPrefs.GetInt("CS2_Set_Quality", 3), 0, QualityNames.Length - 1);
                ShadowsEnabled = PlayerPrefs.GetInt("CS2_Set_Shadows", 1) == 1;
                VSyncEnabled = PlayerPrefs.GetInt("CS2_Set_VSync", 0) == 1;
                int fpsDefault = Application.isMobilePlatform ? MobileFpsDefault : DesktopFpsDefault;
                FpsCapIndex = ValidateIndex(PlayerPrefs.GetInt("CS2_Set_FpsCap", fpsDefault), FpsCaps.Length, fpsDefault);
                IsFullscreen = PlayerPrefs.GetInt("CS2_Set_Fullscreen", 1) == 1;

                CrosshairColorIndex = ValidateIndex(PlayerPrefs.GetInt("CS2_Set_CHColor", 0), Colors.Length);
                CrosshairSize = ValidateRange(PlayerPrefs.GetFloat("CS2_Set_CHSize", 10f), 4f, 22f, 10f);
                CrosshairThickness = ValidateRange(PlayerPrefs.GetFloat("CS2_Set_CHThick", 2f), 1f, 6f, 2f);
                CrosshairGap = ValidateRange(PlayerPrefs.GetFloat("CS2_Set_CHGap", 6f), 0f, 18f, 6f);
                CrosshairDynamic = PlayerPrefs.GetInt("CS2_Set_CHDyn", 1) == 1;
                CrosshairDot = PlayerPrefs.GetInt("CS2_Set_CHDot", 0) == 1;
                CrosshairOutline = PlayerPrefs.GetInt("CS2_Set_CHOutline", 1) == 1;
                TeamMarkerOpacity = ValidateRange(PlayerPrefs.GetFloat("CS2_Set_TeamMarkerOpacity", 0.75f), 0f, 1f, 0.75f);
                TeamMarkerRange = ValidateRange(PlayerPrefs.GetFloat("CS2_Set_TeamMarkerRange", 30f), 10f, 60f, 30f);
                RadarCalloutsEnabled = PlayerPrefs.GetInt("CS2_Set_RadarCallouts", 1) == 1;
                RadarZoom = ValidateRange(PlayerPrefs.GetFloat("CS2_Set_RadarZoom", 1f), 1f, 2f, 1f);

                ShowFps = PlayerPrefs.GetInt("CS2_Set_ShowFps", 1) == 1;
                SetModel(new Vector3(PlayerPrefs.GetFloat("VM_X"), PlayerPrefs.GetFloat("VM_Y"),
                    PlayerPrefs.GetFloat("VM_Z")), PlayerPrefs.GetFloat("VM_Size",1), false);
                LeftHandedViewmodel = PlayerPrefs.GetInt("CS2_Set_LeftHand", 0) == 1;
                ShowSpeedometer = PlayerPrefs.GetInt("CS2_Set_ShowSpeed", 1) == 1;
                TouchControlsMode = ValidateIndex(PlayerPrefs.GetInt("CS2_Set_TouchMode", 0), TouchModeNames.Length);
                // A launcher preset applies to this process only; saved in-game preferences are not overwritten.
                var launchProfile=LauncherGraphicsProfiles.Read(Environment.GetCommandLineArgs(),Environment.GetEnvironmentVariable("MIRAGE_GRAPHICS_PROFILE"));
                if(launchProfile!=LauncherGraphicsProfile.Saved)
                {
                    QualityLevel=launchProfile==LauncherGraphicsProfile.LowSpec?0:launchProfile==LauncherGraphicsProfile.Competitive?1:2;
                    FpsCapIndex=launchProfile==LauncherGraphicsProfile.LowSpec?1:launchProfile==LauncherGraphicsProfile.Competitive?3:2;
                    ShadowsEnabled=launchProfile!=LauncherGraphicsProfile.LowSpec;
                    VSyncEnabled=false;
                }
            }

            ApplyGraphics();
            OnSettingsChanged?.Invoke();
        }

        public static void CycleQuality()
        {
            QualityLevel = (QualityLevel + 1) % QualityNames.Length;
            PlayerPrefs.SetInt("CS2_Set_Quality", QualityLevel);
            ApplyAndNotify();
        }

        public static void SetQualityProfile(int level)
        {
            QualityLevel = Mathf.Clamp(level, 0, QualityNames.Length - 1);
            PlayerPrefs.SetInt("CS2_Set_Quality", QualityLevel);
            ApplyAndNotify();
        }

        public static void ToggleShadows()
        {
            ShadowsEnabled = !ShadowsEnabled;
            PlayerPrefs.SetInt("CS2_Set_Shadows", ShadowsEnabled ? 1 : 0);
            ApplyAndNotify();
        }

        public static void ToggleVSync()
        {
            VSyncEnabled = !VSyncEnabled;
            PlayerPrefs.SetInt("CS2_Set_VSync", VSyncEnabled ? 1 : 0);
            ApplyAndNotify();
        }

        public static void CycleFpsCap()
        {
            FpsCapIndex = (FpsCapIndex + 1) % FpsCaps.Length;
            PlayerPrefs.SetInt("CS2_Set_FpsCap", FpsCapIndex);
            ApplyAndNotify();
        }

        public static void ToggleFullscreen()
        {
            IsFullscreen = !IsFullscreen;
            PlayerPrefs.SetInt("CS2_Set_Fullscreen", IsFullscreen ? 1 : 0);
            Screen.fullScreen = IsFullscreen;
            ApplyAndNotify();
        }

        public static void CycleCrosshairColor()
        {
            CrosshairColorIndex = (CrosshairColorIndex + 1) % Colors.Length;
            PlayerPrefs.SetInt("CS2_Set_CHColor", CrosshairColorIndex);
            SaveAndNotify();
        }

        public static void SetCrosshairSize(float size)
        {
            CrosshairSize = ValidateRange(size, 4f, 22f, 10f);
            PlayerPrefs.SetFloat("CS2_Set_CHSize", CrosshairSize);
            NotifyCrosshairChanged();
        }

        public static void SetCrosshairThickness(float thick)
        {
            CrosshairThickness = ValidateRange(thick, 1f, 6f, 2f);
            PlayerPrefs.SetFloat("CS2_Set_CHThick", CrosshairThickness);
            NotifyCrosshairChanged();
        }

        public static void SetCrosshairGap(float gap)
        {
            CrosshairGap = ValidateRange(gap, 0f, 18f, 6f);
            PlayerPrefs.SetFloat("CS2_Set_CHGap", CrosshairGap);
            NotifyCrosshairChanged();
        }

        public static void ToggleCrosshairDynamic()
        {
            CrosshairDynamic = !CrosshairDynamic;
            PlayerPrefs.SetInt("CS2_Set_CHDyn", CrosshairDynamic ? 1 : 0);
            SaveAndNotify();
        }

        public static void ToggleCrosshairDot()
        {
            CrosshairDot = !CrosshairDot;
            PlayerPrefs.SetInt("CS2_Set_CHDot", CrosshairDot ? 1 : 0);
            SaveAndNotify();
        }

        public static void ApplyCrosshairPreset(int preset)
        {
            TryApplyCrosshairProfile(CrosshairProfile.Preset(preset));
        }

        public static bool TryImportCrosshair(string code, out string error)
        {
            if (!CrosshairProfile.TryParse(code, out var profile, out error)) return false;
            return TryApplyCrosshairProfile(profile);
        }

        public static string ExportCrosshair() => CurrentCrosshairProfile.Export();

        // Validate before touching any preference or publishing a single change notification.
        public static bool TryApplyCrosshairProfile(CrosshairProfile profile)
        {
            if (!profile.IsValid) return false;
            CrosshairColorIndex = profile.Color;
            CrosshairSize = profile.Size;
            CrosshairThickness = profile.Thickness;
            CrosshairGap = profile.Gap;
            CrosshairDynamic = profile.Dynamic;
            CrosshairDot = profile.Dot;
            CrosshairOutline = profile.Outline;
            PlayerPrefs.SetInt("CS2_Set_CHColor", CrosshairColorIndex);
            PlayerPrefs.SetFloat("CS2_Set_CHSize", CrosshairSize);
            PlayerPrefs.SetFloat("CS2_Set_CHThick", CrosshairThickness);
            PlayerPrefs.SetFloat("CS2_Set_CHGap", CrosshairGap);
            PlayerPrefs.SetInt("CS2_Set_CHDyn", CrosshairDynamic ? 1 : 0);
            PlayerPrefs.SetInt("CS2_Set_CHDot", CrosshairDot ? 1 : 0);
            PlayerPrefs.SetInt("CS2_Set_CHOutline", CrosshairOutline ? 1 : 0);
            SaveAndNotify();
            return true;
        }

        public static void ToggleRadarCallouts()
        {
            RadarCalloutsEnabled = !RadarCalloutsEnabled;
            PlayerPrefs.SetInt("CS2_Set_RadarCallouts", RadarCalloutsEnabled ? 1 : 0);
            SaveAndNotify();
        }

        public static void CycleRadarZoom()
        {
            RadarZoom = RadarZoom < 1.25f ? 1.5f : RadarZoom < 1.75f ? 2f : 1f;
            PlayerPrefs.SetFloat("CS2_Set_RadarZoom", RadarZoom);
            SaveAndNotify();
        }

        public static void ToggleCrosshairOutline()
        {
            CrosshairOutline = !CrosshairOutline;
            PlayerPrefs.SetInt("CS2_Set_CHOutline", CrosshairOutline ? 1 : 0);
            SaveAndNotify();
        }

        public static void CycleTeamMarkerOpacity()
        {
            TeamMarkerOpacity = TeamMarkerOpacity < 0.01f ? 0.45f :
                TeamMarkerOpacity < 0.5f ? 0.75f : TeamMarkerOpacity < 0.9f ? 1f : 0f;
            PlayerPrefs.SetFloat("CS2_Set_TeamMarkerOpacity", TeamMarkerOpacity);
            SaveAndNotify();
        }

        public static void CycleTeamMarkerRange()
        {
            TeamMarkerRange = TeamMarkerRange < 25f ? 30f : TeamMarkerRange < 45f ? 60f : 15f;
            PlayerPrefs.SetFloat("CS2_Set_TeamMarkerRange", TeamMarkerRange);
            SaveAndNotify();
        }

        public static void ToggleShowFps()
        {
            ShowFps = !ShowFps;
            PlayerPrefs.SetInt("CS2_Set_ShowFps", ShowFps ? 1 : 0);
            SaveAndNotify();
        }

        public static Vector3 ModelOffset { get; private set; }
        public static float ModelScale { get; private set; } = 1;
        public static void SetModel(Vector3 offset, float scale, bool save = true)
        {
            ModelOffset = new Vector3(ValidateRange(offset.x,-.12f,.12f,0),
                ValidateRange(offset.y,-.1f,.1f,0), ValidateRange(offset.z,-.1f,.16f,0));
            ModelScale = ValidateRange(scale,.75f,1.25f,1);
            if (!save) return;
            PlayerPrefs.SetFloat("VM_X", ModelOffset.x);
            PlayerPrefs.SetFloat("VM_Y", ModelOffset.y);
            PlayerPrefs.SetFloat("VM_Z", ModelOffset.z);
            PlayerPrefs.SetFloat("VM_Size", ModelScale);
            SaveAndNotify();
        }

        public static void ToggleLeftHanded()
        {
            LeftHandedViewmodel = !LeftHandedViewmodel;
            PlayerPrefs.SetInt("CS2_Set_LeftHand", LeftHandedViewmodel ? 1 : 0);
            SaveAndNotify();
        }

        public static void ToggleShowSpeedometer()
        {
            ShowSpeedometer = !ShowSpeedometer;
            PlayerPrefs.SetInt("CS2_Set_ShowSpeed", ShowSpeedometer ? 1 : 0);
            SaveAndNotify();
        }

        public static void CycleTouchControlsMode()
        {
            TouchControlsMode = (TouchControlsMode + 1) % TouchModeNames.Length;
            PlayerPrefs.SetInt("CS2_Set_TouchMode", TouchControlsMode);
            SaveAndNotify();
        }

        private static int ValidateIndex(int index, int count, int fallback = 0)
            => index >= 0 && index < count ? index : fallback;

        private static float ValidateRange(float value, float min, float max, float fallback)
            => float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);

        private static void ApplyAndNotify()
        {
            ApplyGraphics();
            SaveAndNotify();
        }

        private static void SaveAndNotify()
        {
            PlayerPrefs.Save();
            OnSettingsChanged?.Invoke();
        }

        // Sliders disparam por tick no arraste: notifica sempre (preview), mas persiste
        // com throttle de ~250ms para o ajuste não se perder em crash/kill após o menu.
        private static void NotifyCrosshairChanged()
        {
            float now = Time.unscaledTime;
            if (now >= _nextCrosshairSaveAt)
            {
                PlayerPrefs.Save();
                _nextCrosshairSaveAt = now + .25f;
            }
            OnSettingsChanged?.Invoke();
        }

        private static void ApplyGraphics()
        {
            QualitySettings.vSyncCount = VSyncEnabled ? 1 : 0;
            Application.targetFrameRate = VSyncEnabled ? -1 : FpsCaps[Mathf.Clamp(FpsCapIndex, 0, FpsCaps.Length - 1)];

            // 5 Scalable Profiles: 0=POTATO, 1=BAIXO, 2=MÉDIO, 3=ALTO, 4=ULTRA
            int q = Mathf.Clamp(QualityLevel, 0, 4);
            bool isPotato = q == 0;

            RenderSettings.fog = q >= 1;
            QualitySettings.globalTextureMipmapLimit = isPotato ? 2 : (q == 1 ? 1 : 0);
            QualitySettings.antiAliasing = q <= 1 ? 0 : (q == 2 ? 2 : (q == 3 ? 4 : 8));
            QualitySettings.anisotropicFiltering = q >= 3 ? AnisotropicFiltering.ForceEnable : (q == 2 ? AnisotropicFiltering.Enable : AnisotropicFiltering.Disable);
            QualitySettings.lodBias = isPotato ? 0.45f : (q == 1 ? 0.7f : (q == 2 ? 1.0f : (q == 3 ? 1.5f : 2.0f)));
            QualitySettings.shadowDistance = isPotato ? 0f : (q == 1 ? 30f : (q == 2 ? 65f : (q == 3 ? 120f : 180f)));
            QualitySettings.shadowCascades = q <= 1 ? 0 : (q == 2 ? 2 : 4);
            QualitySettings.softParticles = q >= 2;
            QualitySettings.realtimeReflectionProbes = q >= 3;

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    if (isPotato || !ShadowsEnabled)
                        lights[i].shadows = LightShadows.None;
                    else
                        lights[i].shadows = q <= 1 ? LightShadows.Hard : LightShadows.Soft;
                }
            }

            // Toggle Reflection Probes only on Medium+ to save GPU cost on POTATO / Baixo
            ReflectionProbe[] probes = UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < probes.Length; i++)
            {
                probes[i].enabled = q >= 2;
            }

            // Graphics 1: runtime post-fx profile controller (bloom/color/vignette per quality).
            if (Application.isPlaying)
                GraphicsPostFxController.Instance?.Apply();
        }
    }
}
