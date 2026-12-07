using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS2Prototype.Combat
{
    // Game-world sight and the raymarched surface use the same center, radius
    // and transient opening; no collider blocks players or utility movement.
    internal sealed class GrenadeSmoke : MonoBehaviour
    {
        private static readonly HashSet<GrenadeSmoke> active = new HashSet<GrenadeSmoke>();
        private static readonly RaycastHit[] shotHits = new RaycastHit[24];
        private static readonly HashSet<Camera> ownedDepthBits = new HashSet<Camera>();
        private static int volumeRenderers;
        private static Shader volumeShader, fallbackShader;
        private bool usesVolume;
        private const float Radius = 3.1f;
        private const float Duration = 18f;
        private float start, holeStarted, holeUntil, holeExtent;
        private Vector3 holeOrigin, holeDirection;
        private int holeMode;
        private Renderer visual;
        private Material material;
        private MaterialPropertyBlock props;

        internal static void Spawn(Vector3 position)
        {
            if (volumeShader == null) volumeShader = Resources.Load<Shader>("MirageSmokeVolume");
            int quality = CS2Prototype.Core.GameSettingsManager.QualityLevel;
            bool useVolume = quality > 0 && volumeShader != null && volumeShader.isSupported;
            if (!useVolume && fallbackShader == null)
                fallbackShader = Shader.Find("Sprites/Default");
            Shader shader = useVolume ? volumeShader : fallbackShader;
            if (active.Count >= 8)
            {
                GrenadeSmoke oldest = null;
                foreach (var cloud in active)
                    if (cloud != null && cloud.enabled && (oldest == null || cloud.start < oldest.start)) oldest = cloud;
                if (oldest != null) { oldest.enabled = false; Destroy(oldest.gameObject); }
            }
            // Render only the six faces of a volume; the shader intersects a
            // sphere and stops sampling at scene depth.
            var node = GameObject.CreatePrimitive(useVolume ? PrimitiveType.Cube : PrimitiveType.Sphere);
            node.name = useVolume ? "Utility / Volumetric smoke" : "Utility / Lightweight smoke";
            node.GetComponent<Collider>().enabled = false;
            node.transform.SetPositionAndRotation(position + Vector3.up * .65f, Quaternion.identity);
            node.transform.localScale = Vector3.one * (Radius * 2f + .06f);
            var volume = node.AddComponent<GrenadeSmoke>();
            volume.start = Time.time;
            volume.visual = node.GetComponent<Renderer>();
            if (shader != null && shader.isSupported)
            {
                volume.material = new Material(shader);
                volume.visual.sharedMaterial = volume.material;
                volume.usesVolume = useVolume;
                if (useVolume)
                {
                    volumeRenderers++;
                    RequestDepth(Camera.main);
                }
            }
            else volume.visual.enabled = false;
            volume.visual.shadowCastingMode = ShadowCastingMode.Off;
            volume.visual.receiveShadows = false;
            volume.props = new MaterialPropertyBlock();
            volume.ApplyProperties(Time.time);
            active.Add(volume);
        }

        internal static void ClearRound()
        {
            foreach (var volume in active)
                if (volume != null) { volume.enabled = false; Destroy(volume.gameObject); }
        }

        private float EffectiveRadius(float now)
        {
            float age = now - start;
            return Radius * Mathf.Min(Mathf.SmoothStep(.20f, 1f, age / .65f),
                Mathf.SmoothStep(.18f, 1f, (Duration - age) / .55f));
        }

        private float HoleScale(float now) => holeMode != 0 && now < holeUntil
            ? Mathf.SmoothStep(0f, 1f, (holeUntil - now) / (holeUntil - holeStarted)) : 0f;

        private bool InHole(Vector3 point, float scale)
        {
            if (scale <= 0f) return false;
            Vector3 delta = point - holeOrigin;
            if (holeMode == 1)
                return delta.sqrMagnitude < holeExtent * holeExtent * scale * scale;
            float along = Vector3.Dot(delta, holeDirection);
            return along >= 0f && along <= holeExtent &&
                (delta - holeDirection * along).sqrMagnitude < .1156f * scale * scale;
        }

        // Returns the finite part of a ray inside a sphere; works when the
        // start is already inside and excludes tangent rays.
        internal static bool ClipSphere(Vector3 start, Vector3 dir, float limit, Vector3 center,
            float radius, out float near, out float far)
        {
            Vector3 delta = start - center;
            float b = Vector3.Dot(delta, dir);
            float d = b * b - delta.sqrMagnitude + radius * radius;
            if (d <= 0f) { near = far = 0f; return false; }
            float root = Mathf.Sqrt(d);
            near = Mathf.Max(0f, -b - root);
            far = Mathf.Min(limit, -b + root);
            return far > near;
        }

        internal static bool BlocksSight(Vector3 from, Vector3 to)
        {
            Vector3 travel = to - from;
            float limit = travel.magnitude;
            if (active.Count == 0 || limit < .001f) return false;
            Vector3 dir = travel / limit;
            float now = Time.time;
            foreach (var smoke in active)
            {
                if (smoke == null || !smoke.enabled || !ClipSphere(from, dir, limit,
                    smoke.transform.position, smoke.EffectiveRadius(now), out float near, out float far)) continue;
                const int samples = 12;
                float step = (far - near) / samples;
                float thickness = 0f;
                float hole = smoke.HoleScale(now);
                for (int i = 0; i < samples; i++)
                    if (!smoke.InHole(from + dir * (near + (i + .5f) * step), hole)) thickness += step;
                if (thickness >= .48f) return true;
            }
            return false;
        }

        internal static void DisplaceShot(Vector3 from, Vector3 direction, float range)
        {
            var net = CS2Prototype.Multiplayer.OnlineMultiplayerManager.Instance;
            // Shot voids lack an authoritative direction packet online; HE voids
            // are already driven by the host's detonation event.
            if ((net != null && net.IsOnlineActive) || active.Count == 0 ||
                direction.sqrMagnitude < .001f || range <= 0f) return;
            direction.Normalize();
            int count = Physics.RaycastNonAlloc(from, direction, shotHits, range, ~0, QueryTriggerInteraction.Ignore);
            // On an unusually crowded shot, keep the old cloud closed rather than
            // relying on a truncated, unspecified hit order.
            if (count == shotHits.Length) return;
            for (int i = 0; i < count; i++)
            {
                var hit = shotHits[i];
                if (hit.collider != null && hit.collider.GetComponentInParent<HealthSystem>() == null)
                    range = Mathf.Min(range, hit.distance);
            }
            float now = Time.time;
            foreach (var smoke in active)
            {
                if (smoke == null || !smoke.enabled || (smoke.holeMode == 1 && smoke.HoleScale(now) > 0f)) continue;
                if (ClipSphere(from, direction, range, smoke.transform.position, smoke.EffectiveRadius(now), out _, out _))
                    smoke.SetHole(2, from, direction, range, .27f);
            }
        }

        internal static void DisplaceBlast(Vector3 position)
        {
            foreach (var smoke in active)
                if (smoke != null && smoke.enabled && (smoke.transform.position - position).sqrMagnitude < 14f)
                    smoke.SetHole(1, position, Vector3.zero, 3.45f, 1.15f);
        }

        private void SetHole(int mode, Vector3 position, Vector3 direction, float extent, float duration)
        {
            holeStarted = Time.time;
            holeUntil = holeStarted + duration;
            holeMode = mode;
            holeOrigin = position;
            holeDirection = direction;
            holeExtent = extent;
        }

        private void ApplyProperties(float now)
        {
            float radius = EffectiveRadius(now);
            if (!usesVolume)
            {
                transform.localScale = Vector3.one * (radius * 2f);
                props.SetColor("_Color", new Color(.44f, .48f, .53f, Mathf.Clamp01(radius / Radius) * .94f));
                visual.SetPropertyBlock(props);
                return;
            }
            Vector3 center = transform.position;
            float holeScale = HoleScale(now);
            int quality = CS2Prototype.Core.GameSettingsManager.QualityLevel;
            props.SetFloat("_Samples", quality <= 1 ? 7f : quality == 2 ? 11f : 18f);
            props.SetVector("_CenterRadius", new Vector4(center.x, center.y, center.z, EffectiveRadius(now)));
            props.SetVector("_Hole", new Vector4(holeOrigin.x, holeOrigin.y, holeOrigin.z,
                holeMode == 1 ? holeExtent * holeScale : holeScale * .34f));
            props.SetVector("_HoleDir", new Vector4(holeDirection.x, holeDirection.y, holeDirection.z,
                holeMode == 2 && holeScale > 0f ? holeExtent : 0f));
            visual.SetPropertyBlock(props);
        }

        private void OnWillRenderObject()
        {
            if (usesVolume) RequestDepth(Camera.current);
        }

        private static void RequestDepth(Camera camera)
        {
            if (camera == null || (camera.depthTextureMode & DepthTextureMode.Depth) != 0) return;
            camera.depthTextureMode |= DepthTextureMode.Depth;
            ownedDepthBits.Add(camera);
        }

        private static void ReleaseDepth()
        {
            foreach (Camera camera in ownedDepthBits)
                if (camera != null) camera.depthTextureMode &= ~DepthTextureMode.Depth;
            ownedDepthBits.Clear();
        }

        private void LateUpdate()
        {
            if (Time.time - start >= Duration) { enabled = false; Destroy(gameObject); return; }
            ApplyProperties(Time.time);
        }

        private void OnDestroy()
        {
            active.Remove(this);
            if (usesVolume && --volumeRenderers == 0) ReleaseDepth();
            if (material != null) Destroy(material);
        }
    }
}
