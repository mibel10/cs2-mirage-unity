using System;
using System.Collections;
using System.Collections.Generic;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Weapons;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS2Prototype.UI
{
    internal static class MirageMatchPrewarm
    {
        private const int VariantLimit = 20;
        private const int Batch = 2;
        private static readonly HashSet<(string map, int quality)> completed = new();
        private static readonly ProfilerMarker collectMarker = new("Mirage.Loading.CollectShaders");
        private static readonly ProfilerMarker warmMarker = new("Mirage.Loading.ShaderBatch");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCompleted() => completed.Clear();

        internal static IEnumerator Run(MapDefinition map, string mapId, Func<bool> keepGoing, Action<string> phase)
        {
            if (!keepGoing()) yield break;
            phase("PREPARANDO EFEITOS");
            GrenadeSmoke.PrewarmPresentation();
            var weapon = UnityEngine.Object.FindFirstObjectByType<WeaponController>(FindObjectsInactive.Include);
            weapon?.PrewarmShotPresentation();
            yield return null;
            if (!keepGoing() || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;

            var key = (mapId, GameSettingsManager.QualityLevel);
            if (completed.Contains(key)) yield break;
            ShaderVariantCollection collection = null;
            try
            {
                using (collectMarker.Auto())
                {
                    collection = new ShaderVariantCollection();
                    AddShader(collection, Resources.Load<Shader>("MirageSmokeVolume"), PassType.Normal, Array.Empty<string>());
                    AddShader(collection, Shader.Find("Sprites/Default"), PassType.Normal, Array.Empty<string>());
                    if (map != null)
                    {
                        var checkedMaterials = new HashSet<Material>();
                        foreach (var renderer in map.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            if (collection.variantCount >= VariantLimit) break;
                            foreach (var material in renderer.sharedMaterials)
                            {
                                if (material == null || !checkedMaterials.Add(material)) continue;
                                var shader = material.shader;
                                string[] keys = material.shaderKeywords;
                                AddShader(collection, shader, PassType.ForwardBase, keys);
                                if (renderer.shadowCastingMode != ShadowCastingMode.Off)
                                    AddShader(collection, shader, PassType.ShadowCaster, keys);
                            }
                        }
                    }
                }
                if (collection.variantCount == 0) yield break;
                phase("PREPARANDO MATERIAIS");
                bool ready = false;
                // Bound work even if a stripped variant or an unsupported driver fails to make progress.
                for (int i = 0; !ready && i < (VariantLimit + Batch - 1) / Batch; ++i)
                {
                    yield return null;
                    if (!keepGoing()) yield break;
                    using (warmMarker.Auto()) ready = WarmBatch(collection);
                }
                if (ready && keepGoing())
                {
                    if (completed.Count >= 16) completed.Clear();
                    completed.Add(key);
                }
            }
            finally
            {
                if (collection != null) UnityEngine.Object.Destroy(collection);
            }
        }

        private static bool WarmBatch(ShaderVariantCollection collection)
        {
            try { return collection.WarmUpProgressively(Batch); }
            catch (InvalidOperationException) { return false; }
        }

        private static void AddShader(ShaderVariantCollection collection, Shader shader, PassType pass, string[] keywords)
        {
            if (shader == null || !shader.isSupported || collection.variantCount >= VariantLimit) return;
            try { collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, keywords)); }
            catch (ArgumentException)
            {
                // A stripped/pass-specific keyword set is not used as evidence that a variant was warmed up.
                if (keywords.Length == 0) return;
                try { collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass)); }
                catch (ArgumentException) { }
            }
        }
    }
}
