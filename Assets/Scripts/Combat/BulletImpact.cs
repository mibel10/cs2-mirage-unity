using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Combat
{
    /// <summary>
    /// Zero-allocation pooled bullet impact decals with shared static materials (no material leaks).
    /// </summary>
    public class BulletImpact : MonoBehaviour
    {
        private const int MaxPoolSize = 64;

        private static readonly List<BulletImpact> Pool = new List<BulletImpact>(MaxPoolSize);
        private static int _poolCursor;
        private static Material _fleshMat;
        private static Material _wallMat;

        private Renderer _rend;
        private float _hideAtTime;

        private static void EnsureMaterials()
        {
            if (_fleshMat != null && _wallMat != null) return;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");

            _fleshMat = new Material(shader) { color = new Color(0.80f, 0.12f, 0.10f) };
            _wallMat = new Material(shader) { color = new Color(0.08f, 0.08f, 0.09f) };
        }

        public static void Spawn(Vector3 position, Vector3 normal, bool isFleshHit)
        {
            EnsureMaterials();

            // Clean null entries if scene reloaded
            if (Pool.Count > 0 && Pool[0] == null)
            {
                Pool.Clear();
                _poolCursor = 0;
            }

            BulletImpact impact = null;
            for (int i = 0; i < Pool.Count; i++)
            {
                if (Pool[i] != null && !Pool[i].gameObject.activeSelf)
                {
                    impact = Pool[i];
                    break;
                }
            }

            if (impact == null)
            {
                if (Pool.Count < MaxPoolSize)
                {
                    GameObject decal = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    decal.name = "PooledBulletImpact";
                    Collider col = decal.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    impact = decal.AddComponent<BulletImpact>();
                    impact._rend = decal.GetComponent<Renderer>();
                    if (impact._rend != null)
                        impact._rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    Pool.Add(impact);
                }
                else
                {
                    impact = Pool[_poolCursor % Pool.Count];
                    _poolCursor = (_poolCursor + 1) % Pool.Count;
                }
            }

            if (impact == null) return;

            Transform t = impact.transform;
            t.position = position + normal * 0.015f;
            t.rotation = Quaternion.LookRotation(-normal);
            t.localScale = isFleshHit ? Vector3.one * 0.14f : Vector3.one * 0.09f;

            if (impact._rend != null)
            {
                impact._rend.sharedMaterial = isFleshHit ? _fleshMat : _wallMat;
            }

            impact._hideAtTime = Time.time + (isFleshHit ? 0.35f : 8.0f);
            impact.gameObject.SetActive(true);
        }

        private void Update()
        {
            if (Time.time >= _hideAtTime)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
