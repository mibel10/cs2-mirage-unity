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
        private static readonly HashSet<(string map, int quality)> Completed = new HashSet<(string map, int quality)>();
        private static readonly ProfilerMarker CollectMarker = new ProfilerMarker("Mirage.Loading.CollectShaders");
        private static readonly ProfilerMarker WarmMarker = new ProfilerMarker("Mirage.Loading.ShaderBatch");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCompleted()
        {
            Completed.Clear();
        }

        internal static IEnumerator Run(MapDefinition map, string mapId, Func<bool> keepGoing, Action<string> phase)
        {
            if (keepGoing == null || phase == null) yield break;
            if (!keepGoing()) yield break;

            phase("PREPARANDO EFEITOS");
            GrenadeSmoke.PrewarmPresentation();

            WeaponController weapon = UnityEngine.Object.FindFirstObjectByType<WeaponController>(FindObjectsInactive.Include);
            if (weapon != null)
                weapon.PrewarmShotPresentation();

            yield return null;

            if (!keepGoing()) yield break;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;

            var key = (mapId ?? string.Empty, GameSettingsManager.QualityLevel);
            if (Completed.Contains(key)) yield break;

            ShaderVariantCollection collection = null;
            try
            {
                using (CollectMarker.Auto())
                {
                    collection = new ShaderVariantCollection();
                    AddShader(collection, Resources.Load<Shader>("MirageSmokeVolume"), PassType.Normal, Array.Empty<string>());
                    AddShader(collection, Shader.Find("Sprites/Default"), PassType.Normal, Array.Empty<string>());

                    if (map != null)
                    {
                        HashSet<Material> checkedMaterials = new HashSet<Material>();
                        MeshRenderer[] renderers = map.GetComponentsInChildren<MeshRenderer>(true);
                        for (int r = 0; r < renderers.Length; r++)
                        {
                            if (collection.variantCount >= VariantLimit) break;
                            MeshRenderer renderer = renderers[r];
                            if (renderer == null) continue;

                            Material[] materials = renderer.sharedMaterials;
                            for (int m = 0; m < materials.Length; m++)
                            {
                                if (collection.variantCount >= VariantLimit) break;
                                Material material = materials[m];
                                if (material == null || !checkedMaterials.Add(material)) continue;

                                Shader shader = material.shader;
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
                int maxBatches = (VariantLimit + Batch - 1) / Batch;
                for (int i = 0; !ready && i < maxBatches; i++)
                {
                    yield return null;
                    if (!keepGoing()) yield break;
                    using (WarmMarker.Auto())
                        ready = WarmBatch(collection);
                }

                if (ready && keepGoing())
                {
                    if (Completed.Count >= 16) Completed.Clear();
                    Completed.Add(key);
                }
            }
            finally
            {
                if (collection != null)
                    UnityEngine.Object.Destroy(collection);
            }
        }

        private static bool WarmBatch(ShaderVariantCollection collection)
        {
            try
            {
                return collection.WarmUpProgressively(Batch);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static void AddShader(ShaderVariantCollection collection, Shader shader, PassType pass, string[] keywords)
        {
            if (collection == null || shader == null || !shader.isSupported || collection.variantCount >= VariantLimit) return;

            try
            {
                collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, keywords));
            }
            catch (ArgumentException)
            {
                if (keywords == null || keywords.Length == 0) return;
                try
                {
                    collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass));
                }
                catch (ArgumentException)
                {
                }
            }
        }
    }
}
