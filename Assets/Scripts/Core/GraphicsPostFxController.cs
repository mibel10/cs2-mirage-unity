using UnityEngine;
using UnityEngine.Rendering;
using System;
using System.Reflection;

namespace CS2Prototype.Core
{
    /// <summary>
    /// Runtime graphics/post-fx profile applier.
    /// - Applies quality-tier defaults (AA, shadows, fog, frame pacing)
    /// - Applies per-map atmosphere/color accents
    /// - Optionally configures a URP Global Volume (Bloom/ColorAdjustments/Vignette) via reflection
    /// This keeps the project procedural and avoids hard compile dependencies.
    /// </summary>
    public class GraphicsPostFxController : MonoBehaviour
    {
        public static GraphicsPostFxController Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("GraphicsPostFxController");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GraphicsPostFxController>();
        }

        private Camera _camera;
        private Component _volume;
        private ScriptableObject _profile;
        private Component _bloom;
        private Component _color;
        private Component _vignette;
        private Component _tonemapping;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            GameSettingsManager.OnSettingsChanged += Apply;
            Apply();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                GameSettingsManager.OnSettingsChanged -= Apply;
            }
        }

        public static void ApplyForMap(MapDefinition map)
        {
            if (Instance == null) Bootstrap();
            Instance?._ApplyMap(map);
        }

        public void Apply() => _ApplyMap(FindFirstObjectByType<GameManager>()?.ActiveMap);

        private void _ApplyMap(MapDefinition map)
        {
            _camera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            ApplyTierBasics();
            ApplyMapAtmosphere(map);
            EnsureUrpVolume();
            ApplyUrpVolume(map);
        }

        private void ApplyTierBasics()
        {
            int q = Mathf.Clamp(GameSettingsManager.QualityLevel, 0, 4);
            QualitySettings.pixelLightCount = q <= 0 ? 1 : q == 1 ? 2 : q == 2 ? 4 : 6;
            QualitySettings.anisotropicFiltering = q >= 2 ? AnisotropicFiltering.Enable : AnisotropicFiltering.Disable;
            QualitySettings.lodBias = q <= 0 ? 0.6f : q == 1 ? 0.85f : q == 2 ? 1.1f : 1.6f;
            QualitySettings.globalTextureMipmapLimit = q <= 0 ? 2 : q == 1 ? 1 : 0;
            QualitySettings.softParticles = q >= 2;
            QualitySettings.realtimeReflectionProbes = q >= 3;
            if (_camera != null)
            {
                _camera.allowMSAA = q >= 2;
                _camera.allowHDR = q >= 2;
            }
        }

        private static void ApplyMapAtmosphere(MapDefinition map)
        {
            if (map == null) return;
            RenderSettings.fog = GameSettingsManager.QualityLevel > 0;
            RenderSettings.fogColor = map.fogColor;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            float density = map.fogDensity;
            if (GameSettingsManager.QualityLevel == 0) density *= 0.45f;
            else if (GameSettingsManager.QualityLevel >= 3) density *= 1.05f;
            RenderSettings.fogDensity = density;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = MapDefinition.AmbientReadability(map.ambientSky, .35f);
            RenderSettings.ambientEquatorColor = MapDefinition.AmbientReadability(map.ambientEquator, .34f);
            RenderSettings.ambientGroundColor = MapDefinition.AmbientReadability(map.ambientGround, .235f);
        }

        private void EnsureUrpVolume()
        {
            if (_volume != null && _profile != null) return;
            Type volumeType = Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
            Type profileType = Type.GetType("UnityEngine.Rendering.VolumeProfile, Unity.RenderPipelines.Core.Runtime");
            if (volumeType == null || profileType == null) return;

            _volume = gameObject.GetComponent(volumeType);
            if (_volume == null) _volume = gameObject.AddComponent(volumeType);
            if (_volume == null) return;

            SetMember(_volume, "isGlobal", true);
            SetMember(_volume, "priority", 10f);

            _profile = ScriptableObject.CreateInstance(profileType);
            _profile.name = "RuntimeGraphicsProfile";
            SetMember(_volume, "profile", _profile);
            SetMember(_volume, "sharedProfile", _profile);

            _bloom = AddVolumeComponent(_profile, "UnityEngine.Rendering.Universal.Bloom, Unity.RenderPipelines.Universal.Runtime");
            _color = AddVolumeComponent(_profile, "UnityEngine.Rendering.Universal.ColorAdjustments, Unity.RenderPipelines.Universal.Runtime");
            _vignette = AddVolumeComponent(_profile, "UnityEngine.Rendering.Universal.Vignette, Unity.RenderPipelines.Universal.Runtime");
            _tonemapping = AddVolumeComponent(_profile, "UnityEngine.Rendering.Universal.Tonemapping, Unity.RenderPipelines.Universal.Runtime");
        }

        private static Component AddVolumeComponent(ScriptableObject profile, string typeName)
        {
            if (profile == null) return null;
            var type = Type.GetType(typeName);
            if (type == null) return null;
            var method = profile.GetType().GetMethod("Add", Type.EmptyTypes);
            if (method == null) return null;
            var generic = method.MakeGenericMethod(type);
            return generic.Invoke(profile, null) as Component;
        }

        private void ApplyUrpVolume(MapDefinition map)
        {
            if (_profile == null) return;
            int q = Mathf.Clamp(GameSettingsManager.QualityLevel, 0, 4);
            bool enabled = q >= 2;
            float bloomIntensity = q <= 1 ? 0f : q == 2 ? 0.35f : q == 3 ? 0.7f : 1.0f;
            float saturation = q <= 0 ? -8f : q == 1 ? -2f : q == 2 ? 6f : 10f;
            float contrast = q <= 0 ? 2f : q == 1 ? 4f : q == 2 ? 8f : 12f;
            float postExposure = q <= 0 ? 0.05f : 0.1f;
            Color filter = Color.white;

            if (map != null)
            {
                switch (map.mapId)
                {
                    case "mirage": filter = new Color(1.02f, 0.99f, 0.93f); saturation += 4f; break;
                    case "vertigo": filter = new Color(0.94f, 0.98f, 1.04f); contrast += 2f; break;
                    case "cache": filter = new Color(0.96f, 1.0f, 0.95f); saturation -= 2f; break;
                    case "reactor": filter = new Color(0.95f, 0.99f, 1.05f); contrast += 3f; break;
                    case "training": filter = new Color(0.98f, 1.0f, 1.02f); bloomIntensity *= 0.6f; break;
                    default: filter = new Color(0.99f, 0.99f, 1.0f); break;
                }
            }

            SetOverride(_bloom, "active", enabled && bloomIntensity > 0.01f);
            SetOverride(_bloom, "intensity", bloomIntensity);
            SetOverride(_bloom, "threshold", 0.95f);
            SetOverride(_bloom, "scatter", 0.7f);

            SetOverride(_color, "active", true);
            SetOverride(_color, "postExposure", postExposure);
            SetOverride(_color, "contrast", contrast);
            SetOverride(_color, "saturation", saturation);
            SetOverride(_color, "colorFilter", filter);

            SetOverride(_vignette, "active", q >= 1);
            SetOverride(_vignette, "intensity", q <= 1 ? 0.12f : q == 2 ? 0.2f : 0.28f);
            SetOverride(_vignette, "smoothness", 0.35f);

            SetOverride(_tonemapping, "active", q >= 2);
            TrySetTonemappingMode(_tonemapping, q >= 2 ? 1 : 0);
        }

        private static void SetMember(object obj, string name, object value)
        {
            if (obj == null) return;
            Type t = obj.GetType();
            var prop = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (prop != null && prop.CanWrite) { prop.SetValue(obj, value); return; }
            var field = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null) field.SetValue(obj, value);
        }

        private static void SetOverride(Component comp, string fieldName, object value)
        {
            if (comp == null) return;
            var field = comp.GetType().GetField(fieldName);
            if (field == null) return;
            var param = field.GetValue(comp);
            if (param == null) return;
            var overrideField = param.GetType().GetField("m_OverrideState", BindingFlags.Instance | BindingFlags.NonPublic);
            overrideField?.SetValue(param, true);
            var valueField = param.GetType().GetField("m_Value", BindingFlags.Instance | BindingFlags.NonPublic);
            if (valueField == null)
            {
                var prop = param.GetType().GetProperty("value");
                if (prop != null && prop.CanWrite) prop.SetValue(param, value);
                return;
            }
            valueField.SetValue(param, value);
        }

        private static void TrySetTonemappingMode(Component comp, int mode)
        {
            if (comp == null) return;
            var field = comp.GetType().GetField("mode");
            if (field == null) return;
            var param = field.GetValue(comp);
            if (param == null) return;
            var overrideField = param.GetType().GetField("m_OverrideState", BindingFlags.Instance | BindingFlags.NonPublic);
            overrideField?.SetValue(param, true);
            var valueField = param.GetType().GetField("m_Value", BindingFlags.Instance | BindingFlags.NonPublic);
            if (valueField == null) return;
            var enumType = valueField.FieldType;
            if (!enumType.IsEnum) return;
            var values = Enum.GetValues(enumType);
            if (mode >= 0 && mode < values.Length) valueField.SetValue(param, values.GetValue(mode));
        }
    }
}
