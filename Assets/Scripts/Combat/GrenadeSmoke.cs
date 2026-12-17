using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using CS2Prototype.Core;

namespace CS2Prototype.Combat
{
    // Game-world sight and the raymarched surface use the same center, radius
    // and transient opening; no collider blocks players or utility movement.
    internal sealed class GrenadeSmoke : MonoBehaviour
    {
        private static readonly HashSet<GrenadeSmoke> active = new HashSet<GrenadeSmoke>();
        private const int SectorCount = 16; // also _SmokeLimits in MirageSmokeVolume.shader
        private const float Tau = Mathf.PI * 2f;
        private static readonly RaycastHit[] worldHits = new RaycastHit[24];
        private static readonly RaycastHit[] shotHits = new RaycastHit[24];
        private static readonly HashSet<Camera> ownedDepthBits = new HashSet<Camera>();
        private static int volumeRenderers;
        private static Shader volumeShader, fallbackShader;
        private static bool presentationLoaded;
        private static GrenadeSmoke prepared;
        private readonly float[] radialLimits = new float[SectorCount];
        private Vector2 verticalLimits;
        private static readonly int DetailId = Shader.PropertyToID("_SmokeDetail");
        private static readonly int InnerRadiusSqId = Shader.PropertyToID("_RadialInnerSq");
        private static readonly int CenterRadiusId = Shader.PropertyToID("_CenterRadius");
        private static readonly int HoleId = Shader.PropertyToID("_Hole");
        private static readonly int HoleDirId = Shader.PropertyToID("_HoleDir");
        private static readonly int LimitsId = Shader.PropertyToID("_SmokeLimits");
        private static readonly int VerticalId = Shader.PropertyToID("_SmokeVertical");
        private static readonly int LifetimeId = Shader.PropertyToID("_SmokeOpacity");
        private bool usesVolume, registeredDepth;
        private static bool HasGraphics => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        private const float Radius = 3.1f;
        private const float Duration = 18f;
        private float start, holeStarted, holeUntil, holeExtent;
        private Vector3 holeOrigin, holeDirection;
        private int holeMode;
        private Renderer visual;
        private Material material;
        private MaterialPropertyBlock props;
        private Mesh fallbackMesh;
        private Vector3[] fallbackVertices;
        private bool[] fallbackCut;
        private List<int> fallbackTriangles;
        private float[] fallbackRingLimits;
        private float fallbackLastRadius = -1f, fallbackNextShape;
        private int fallbackHoleMode = -1;
        private float fallbackLastHoleStarted = -1f, fallbackLastHoleScale = -1f;
        private const int FallbackRings = 32;
        private const int FallbackColumns = 64;
        private static Vector3[] fallbackDirections;
        private static Color32[] fallbackColors;

        private static void LoadPresentation()
        {
            if (presentationLoaded) return;
            presentationLoaded = true;
            volumeShader = Resources.Load<Shader>("MirageSmokeVolume");
            fallbackShader = Shader.Find("Sprites/Default");
        }

        internal static void PrewarmPresentation()
        {
            LoadPresentation();
            if (prepared == null)
                prepared = CreateNode();
        }

        internal static void Spawn(Vector3 position)
        {
            LoadPresentation();
            if (active.Count >= 8)
            {
                GrenadeSmoke oldest = null;
                foreach (var cloud in active)
                    if (cloud != null && cloud.enabled && (oldest == null || cloud.start < oldest.start)) oldest = cloud;
                if (oldest != null) { oldest.enabled = false; Destroy(oldest.gameObject); }
            }
            var volume = prepared != null ? prepared : CreateNode();
            prepared = null;
            var node = volume.gameObject;
            // Graphical players must never play against invisible smoke.
            // A headless host has no renderer but still owns world simulation.
            if (volume.material == null && HasGraphics)
            {
                Destroy(node);
                return;
            }
            node.transform.SetPositionAndRotation(position + Vector3.up * .65f, Quaternion.identity);
            volume.start = Time.time;
            volume.SampleBoundaries(node.transform.position);
            if (volume.usesVolume)
            {
                volume.registeredDepth = true;
                volumeRenderers++;
                RequestDepth(Camera.main);
                volume.props.SetFloatArray(LimitsId, volume.radialLimits);
                float inner = volume.radialLimits[0];
                for (int i = 1; i < SectorCount; i++) inner = Mathf.Min(inner, volume.radialLimits[i]);
                volume.props.SetFloat(InnerRadiusSqId, inner * inner);
                volume.props.SetVector(VerticalId, new Vector4(volume.verticalLimits.x, volume.verticalLimits.y, 0f, 0f));
            }
            volume.ApplyProperties(Time.time);
            volume.enabled = true;
            if (volume.visual != null) volume.visual.enabled = true;
            // Graphics 8: subtle light bloom cue (quality-gated) for smoke presence.
            if (QualitySettings.GetQualityLevel() >= 2)
            {
                var light = node.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = Radius * 1.2f;
                light.intensity = 0.35f;
                light.color = new Color(0.72f, 0.78f, 0.82f);
                light.shadows = LightShadows.None;
            }
            active.Add(volume);
        }

        private static GrenadeSmoke CreateNode()
        {
            if (!HasGraphics)
            {
                var headless = new GameObject("Utility / Smoke simulation").AddComponent<GrenadeSmoke>();
                headless.enabled = false;
                return headless;
            }
            // Detail differs by quality; silhouette and ray density do not.
            bool useVolume = volumeShader != null && volumeShader.isSupported;
            Shader shader = useVolume ? volumeShader : fallbackShader;
            var node = GameObject.CreatePrimitive(useVolume ? PrimitiveType.Cube : PrimitiveType.Sphere);
            node.name = useVolume ? "Utility / Volumetric smoke" : "Utility / Lightweight smoke";
            node.GetComponent<Collider>().enabled = false;
            node.transform.localScale = Vector3.one * (Radius * 2f + .06f);
            var volume = node.AddComponent<GrenadeSmoke>();
            volume.enabled = false;
            volume.visual = node.GetComponent<Renderer>();
            volume.visual.enabled = false;
            if (shader != null && shader.isSupported)
            {
                volume.material = new Material(shader);
                volume.visual.sharedMaterial = volume.material;
                volume.usesVolume = useVolume;
            }
            volume.visual.shadowCastingMode = ShadowCastingMode.Off;
            volume.visual.receiveShadows = false;
            volume.props = new MaterialPropertyBlock();
            return volume;
        }

        internal static void ClearRound()
        {
            foreach (var volume in active)
                if (volume != null) { volume.enabled = false; Destroy(volume.gameObject); }
        }

        private float EffectiveRadius(float now) => RadiusAt(now - start);
        internal static float RadiusAt(float age) => Radius * Mathf.Min(
            Mathf.SmoothStep(.12f, 1f, age / .72f),
            Mathf.SmoothStep(.24f, 1f, (Duration - age) / 1.45f));
        internal static float OpacityAt(float age) =>
            Mathf.SmoothStep(.08f, 1f, age / .7f) * Mathf.SmoothStep(0f, 1f, (Duration - age) / 1.15f);

        private void SampleBoundaries(Vector3 center)
        {
            for (int i = 0; i < SectorCount; i++)
            {
                float theta = Tau * i / SectorCount;
                Vector3 dir = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));
                radialLimits[i] = LimitAtWall(center, dir);
            }
            verticalLimits = new Vector2(LimitAtWall(center, Vector3.down), LimitAtWall(center, Vector3.up));
        }

        private static float LimitAtWall(Vector3 center, Vector3 dir)
        {
            int n = Physics.RaycastNonAlloc(center, dir, worldHits, Radius + .1f, ~0, QueryTriggerInteraction.Ignore);
            var hits = worldHits;
            if (n == worldHits.Length)
            {
                hits = Physics.RaycastAll(center, dir, Radius + .1f, ~0, QueryTriggerInteraction.Ignore);
                n = hits.Length;
            }
            float limit = Radius + .1f;
            for (int i = 0; i < n; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null || collider.GetComponentInParent<HealthSystem>() != null ||
                    collider.GetComponentInParent<CS2Prototype.Multiplayer.RemotePlayerAvatar>() != null ||
                    collider.GetComponentInParent<PlantedBomb>() != null)
                    continue;
                limit = Mathf.Min(limit, hits[i].distance);
            }
            return limit;
        }

        // Sampled walls constrain the same local cloud for sight and rendering.
        internal static float AngularLimit(Vector3 delta, float[] limits)
        {
            float f = Mathf.Repeat(Mathf.Atan2(delta.z, delta.x) + Tau, Tau) * (SectorCount / Tau);
            int sector = Mathf.FloorToInt(f);
            // If one neighboring ray is blocked, bend the transition toward
            // the shorter sector rather than spraying fog through a wall.
            float mix = Mathf.Lerp(limits[sector % SectorCount], limits[(sector + 1) % SectorCount], f - sector);
            return Mathf.Lerp(Mathf.Min(limits[sector % SectorCount], limits[(sector + 1) % SectorCount]), mix, .60f);
        }

        private bool Occupies(Vector3 point, float radius, float hole)
        {
            Vector3 local = point - transform.position;
            if (local.sqrMagnitude >= radius * radius || local.y <= -verticalLimits.x || local.y >= verticalLimits.y)
                return false;
            float radial = AngularLimit(local, radialLimits);
            return local.x * local.x + local.z * local.z < radial * radial && !InHole(point, hole);
        }

        internal static bool Extinguishes(FireArea fire, float now)
        {
            Vector3 origin = fire.transform.position;
            foreach (var smoke in active)
            {
                if (smoke == null || !smoke.enabled || OpacityAt(now - smoke.start) < .27f) continue;
                Vector3 center = smoke.transform.position;
                Vector3 delta = center - origin;
                if (Mathf.Abs(delta.y) > 2.6f || delta.sqrMagnitude > 64f) continue;
                float radius = smoke.EffectiveRadius(now);
                float hole = smoke.HoleScale(now);
                // Sample the actual fire footprint toward the overlapping cloud,
                // so a wall that cuts off either area also cuts off extinguishing.
                for (int i = 0; i <= 6; ++i)
                {
                    float fraction = i / 6f;
                    Vector3 floor = origin + new Vector3(delta.x, 0f, delta.z) * fraction;
                    Vector3 sample = floor + Vector3.up * .3f;
                    if (fire.Contains(floor) && smoke.Occupies(sample, radius, hole)) return true;
                }
            }
            return false;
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

        private float SightHoleTransmission(Vector3 point, float scale)
        {
            if (scale <= 0f) return 1f;
            Vector3 delta = point - holeOrigin;
            float size = holeExtent * scale;
            if (holeMode != 1)
            {
                float along = Vector3.Dot(delta, holeDirection);
                if (along < 0f || along > holeExtent) return 1f;
                delta -= holeDirection * along;
                size = .34f * scale;
            }
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(size, size * 1.18f, delta.magnitude));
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
            float thickness = 0f;
            foreach (var smoke in active)
            {
                if (smoke == null || !smoke.enabled || !ClipSphere(from, dir, limit,
                    smoke.transform.position, smoke.EffectiveRadius(now), out float near, out float far)) continue;
                float radius = smoke.EffectiveRadius(now);
                float opacity = OpacityAt(now - smoke.start);
                if (opacity <= .04f) continue;
                const int samples = 18;
                float step = (far - near) / samples;
                float layer = 0f;
                float hole = smoke.HoleScale(now);
                Vector3 center = smoke.transform.position;
                for (int i = 0; i < samples; i++)
                {
                    Vector3 p = from + dir * (near + (i + .5f) * step);
                    if (smoke.Occupies(p, radius, 0f))
                        layer += step * Mathf.Clamp01((1f - (p - center).magnitude / radius) * 5f) *
                            smoke.SightHoleTransmission(p, hole);
                }
                thickness += layer * opacity;
                if (thickness >= .48f) return true;
            }
            return false;
        }

        internal static bool HasActive => active.Count != 0;

        // Host and offline simulation resolve world obstruction; a receiver
        // never trusts an arbitrary claimed contact position from a client.
        internal static bool TryClipSmokeShot(Vector3 from, Vector3 direction, float range,
            Transform shooter, out Vector3 end)
        {
            end = default;
            if (!HasActive || !float.IsFinite(from.sqrMagnitude) || !float.IsFinite(direction.sqrMagnitude) ||
                direction.sqrMagnitude < .001f || !float.IsFinite(range) || range <= 0f) return false;
            direction.Normalize();
            // A normal shot can originate at the camera near walls, but a
            // reconstructed network pose inside level geometry may not open a
            // tunnel through that solid; reject that start conservatively.
            if (shooter != null && OriginInSolid(from, shooter)) return false;
            int count = Physics.RaycastNonAlloc(from, direction, shotHits, range, ~0, QueryTriggerInteraction.Ignore);
            if (count == shotHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = shotHits[i];
                Collider shape = hit.collider;
                if (shape == null || (shooter != null && shape.transform.IsChildOf(shooter)) ||
                    (shooter == null && shape.GetComponentInParent<HealthSystem>() != null)) continue;
                range = Mathf.Min(range, hit.distance);
            }
            end = from + direction * range;
            return range > .001f;
        }

        private static readonly Collider[] shotOriginOverlaps = new Collider[16];
        private static bool OriginInSolid(Vector3 origin, Transform shooter)
        {
            int count = Physics.OverlapSphereNonAlloc(origin, .025f, shotOriginOverlaps, ~0, QueryTriggerInteraction.Ignore);
            if (count == shotOriginOverlaps.Length) return true;
            for (int i = 0; i < count; i++)
                if (shotOriginOverlaps[i] != null && !shotOriginOverlaps[i].transform.IsChildOf(shooter)) return true;
            return false;
        }

        internal static void DisplaceShot(Vector3 from, Vector3 direction, float range)
        {
            if (TryClipSmokeShot(from, direction, range, null, out var end))
                ApplySmokeShotPath(from, end);
        }

        internal static bool ApplySmokeShotPath(Vector3 from, Vector3 end)
        {
            Vector3 travel = end - from;
            float range = travel.magnitude;
            if (!HasActive || !float.IsFinite(range) || range <= .001f) return false;
            Vector3 direction = travel / range;
            float now = Time.time;
            bool applied = false;
            foreach (var smoke in active)
            {
                if (smoke == null || !smoke.enabled || (smoke.holeMode == 1 && smoke.HoleScale(now) > 0f)) continue;
                float radius = smoke.EffectiveRadius(now);
                if (!ClipSphere(from, direction, range, smoke.transform.position, radius, out float near, out float far)) continue;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 point = from + direction * Mathf.Lerp(near, far, (i + .5f) / 8f);
                    if (!smoke.Occupies(point, radius, 0f)) continue;
                    smoke.SetHole(2, from, direction, range, .27f);
                    applied = true;
                    break;
                }
            }
            return applied;
        }

        internal static void DisplaceBlast(Vector3 position)
        {
            foreach (var smoke in active)
            {
                if (smoke == null || !smoke.enabled) continue;
                float sqr = (smoke.transform.position - position).sqrMagnitude;
                if (sqr > 36f) continue;
                // HE clears smoke tactically: close blasts punch a big hole and shorten
                // remaining smoke life; very close blasts dissipate the cloud.
                smoke.SetHole(1, position, Vector3.zero, 3.8f, 1.8f);
                if (sqr < 10f)
                {
                    float remaining = (smoke.start + SmokeSeconds) - Time.time;
                    if (remaining > 2.5f) smoke.start = Time.time - (SmokeSeconds - 2.5f);
                }
                if (sqr < 4f)
                {
                    smoke.start = Time.time - SmokeSeconds + 0.2f;
                }
            }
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

        private void BuildFallbackShell()
        {
            if (fallbackDirections == null)
            {
                fallbackDirections = new Vector3[(FallbackRings + 1) * FallbackColumns];
                fallbackColors = new Color32[fallbackDirections.Length];
                for (int ring = 0; ring <= FallbackRings; ++ring)
                {
                    float phi = Mathf.PI * ring / FallbackRings;
                    float height = Mathf.Cos(phi), width = Mathf.Sin(phi);
                    for (int col = 0; col < FallbackColumns; ++col)
                    {
                        float theta = Tau * col / FallbackColumns;
                        int i = ring * FallbackColumns + col;
                        fallbackDirections[i] = new Vector3(width * Mathf.Cos(theta), height, width * Mathf.Sin(theta));
                        fallbackColors[i] = new Color32(255, 255, 255, 255);
                    }
                }
            }
            fallbackVertices = new Vector3[fallbackDirections.Length];
            fallbackCut = new bool[fallbackDirections.Length];
            fallbackTriangles = new List<int>(FallbackRings * FallbackColumns * 6);
            fallbackRingLimits = new float[FallbackColumns];
            for (int col = 0; col < FallbackColumns; ++col)
                fallbackRingLimits[col] = AngularLimit(fallbackDirections[(FallbackRings / 2) * FallbackColumns + col], radialLimits);
            fallbackMesh = new Mesh { name = "Mirage lightweight smoke shell" };
            fallbackMesh.MarkDynamic();
            fallbackMesh.vertices = fallbackVertices;
            fallbackMesh.colors32 = fallbackColors;
            fallbackMesh.bounds = new Bounds(Vector3.zero, Vector3.one * (Radius * 2f + .06f));
            transform.localScale = Vector3.one;
            GetComponent<MeshFilter>().sharedMesh = fallbackMesh;
        }

        private void UpdateFallbackShell(float now, float radius, float holeScale)
        {
            if (fallbackMesh == null) BuildFallbackShell();
            int activeMode = holeScale > 0f ? holeMode : 0;
            bool newHole = fallbackHoleMode != activeMode || (activeMode != 0 && fallbackLastHoleStarted != holeStarted);
            if (!newHole && (now < fallbackNextShape ||
                (Mathf.Abs(fallbackLastRadius - radius) < .03f && Mathf.Abs(fallbackLastHoleScale - holeScale) < .05f))) return;
            fallbackNextShape = now + .035f;
            fallbackHoleMode = activeMode;
            fallbackLastRadius = radius;
            fallbackLastHoleScale = holeScale;
            fallbackLastHoleStarted = holeStarted;

            Vector3 center = transform.position;
            for (int i = 0; i < fallbackDirections.Length; ++i)
            {
                Vector3 dir = fallbackDirections[i];
                float len = radius;
                float planar = Mathf.Sqrt(dir.x * dir.x + dir.z * dir.z);
                if (planar > .001f) len = Mathf.Min(len, fallbackRingLimits[i % FallbackColumns] / planar);
                if (dir.y > .001f) len = Mathf.Min(len, verticalLimits.y / dir.y);
                else if (dir.y < -.001f) len = Mathf.Min(len, verticalLimits.x / -dir.y);
                Vector3 local = dir * len;
                fallbackVertices[i] = local;
                fallbackCut[i] = activeMode != 0 && InHole(center + local, holeScale);
            }
            fallbackTriangles.Clear();
            for (int ring = 0; ring < FallbackRings; ++ring)
                for (int col = 0; col < FallbackColumns; ++col)
                {
                    int left = ring * FallbackColumns + col;
                    int right = ring * FallbackColumns + (col + 1) % FallbackColumns;
                    AddFallbackTriangle(left, right, left + FallbackColumns);
                    AddFallbackTriangle(right, right + FallbackColumns, left + FallbackColumns);
                }
            fallbackMesh.vertices = fallbackVertices;
            fallbackMesh.SetTriangles(fallbackTriangles, 0, false);
        }

        private void AddFallbackTriangle(int a, int b, int c)
        {
            // Conservative clipping: retain partial edge triangles so the
            // fallback never opens a wider tunnel than the sight geometry.
            if (fallbackCut[a] && fallbackCut[b] && fallbackCut[c]) return;
            fallbackTriangles.Add(a);
            fallbackTriangles.Add(b);
            fallbackTriangles.Add(c);
        }

        private void ApplyProperties(float now)
        {
            if (visual == null) return;
            float radius = EffectiveRadius(now);
            if (!usesVolume)
            {
                if (material != null) UpdateFallbackShell(now, radius, HoleScale(now));
                props.SetColor("_Color", new Color(.44f, .48f, .53f, OpacityAt(now - start) * .94f));
                visual.SetPropertyBlock(props);
                return;
            }
            Vector3 center = transform.position;
            float holeScale = HoleScale(now);
            int quality = CS2Prototype.Core.GameSettingsManager.QualityLevel;
            props.SetFloat(DetailId, quality <= 1 ? 0f : quality == 2 ? 1f : 2f);
            props.SetVector(CenterRadiusId, new Vector4(center.x, center.y, center.z, EffectiveRadius(now)));
            props.SetVector(HoleId, new Vector4(holeOrigin.x, holeOrigin.y, holeOrigin.z,
                holeMode == 1 ? holeExtent * holeScale : holeScale * .34f));
            props.SetVector(HoleDirId, new Vector4(holeDirection.x, holeDirection.y, holeDirection.z,
                holeMode == 2 && holeScale > 0f ? holeExtent : 0f));
            props.SetFloat(LifetimeId, OpacityAt(now - start));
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
            if (prepared == this) prepared = null;
            if (registeredDepth && --volumeRenderers == 0) ReleaseDepth();
            if (material != null) Destroy(material);
            if (fallbackMesh != null) Destroy(fallbackMesh);
        }
    }
}
