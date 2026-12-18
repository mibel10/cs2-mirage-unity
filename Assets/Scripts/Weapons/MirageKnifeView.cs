using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    /// <summary>Procedural knife geometry with articulated folding parts and CS2-inspired posing.</summary>
    public sealed class MirageKnifeView : MonoBehaviour
    {
        private KnifeModelId model;
        private Transform mechanism;
        private Transform bladePivot;
        private Transform safeHandle;
        private Transform biteHandle;
        private Vector3 basePos;
        private Quaternion baseRot;
        private readonly List<Mesh> meshes = new List<Mesh>(4);

        public void Build(KnifeModelId kind, Material blade, Material steel, Material grip)
        {
            model = kind;
            mechanism = Node("Knife mechanism", transform, new Vector3(-.018f, -.012f, .082f));
            basePos = mechanism.localPosition;
            baseRot = Quaternion.Euler(8f, -18f, 10f);
            mechanism.localRotation = baseRot;
            bladePivot = Node("Blade hinge", mechanism, Vector3.zero);

            BuildBladeMesh(kind, blade);

            if (kind == KnifeModelId.Butterfly)
                BuildButterfly(steel, grip);
            else if (kind == KnifeModelId.Karambit)
                BuildKarambit(steel, grip);
            else if (kind == KnifeModelId.Stiletto)
                BuildStiletto(steel, grip);
            else
                BuildClassic(steel, grip);

            ApplyPose(1f, -1f);
        }

        public void ApplyPose(float draw, float inspect)
        {
            if (mechanism == null) return;
            draw = Mathf.Clamp01(draw);
            bool inspecting = inspect >= 0f && inspect < 1f;
            float show = inspecting ? Mathf.SmoothStep(0f, 1f, Mathf.Sin(inspect * Mathf.PI)) : 0f;
            float idle = (!inspecting && draw >= .999f) ? 1f : 0f;
            float t = Time.time;

            float idleBob = idle * Mathf.Sin(t * 1.7f) * .0022f;
            float idleRoll = idle * Mathf.Sin(t * 1.2f) * .55f;
            float idleYaw = idle * Mathf.Sin(t * .9f + .35f) * .35f;
            float inspectS = inspecting ? inspect : 0f;

            mechanism.localPosition = basePos + new Vector3(0f, idleBob, 0f);
            mechanism.localRotation = baseRot * Quaternion.Euler(
                -show * 10f + idleBob * 18f,
                -show * 28f + idleYaw,
                show * 42f + idleRoll);

            if (model == KnifeModelId.Butterfly)
            {
                // Draw: closed -> quick fan open -> settle. Inspect: repeated balisong rollovers.
                float closed = 1f - Smooth01(draw, .02f, .92f);
                float drawFan = (1f - closed) * Mathf.Sin(Mathf.Clamp01(draw / .92f) * Mathf.PI);
                float fan = inspecting ? Mathf.Sin(inspectS * Mathf.PI * 4f) : drawFan;
                float fan2 = inspecting ? Mathf.Sin(inspectS * Mathf.PI * 8f) : drawFan * .35f;
                float safe = closed * 178f + fan * (inspecting ? show * 105f : 52f) + fan2 * (inspecting ? show * 18f : 10f);
                float bite = -closed * 178f - fan * (inspecting ? show * 84f : 40f) + fan2 * (inspecting ? show * 12f : 6f);
                safeHandle.localRotation = Quaternion.Euler(safe, 0f, 0f);
                biteHandle.localRotation = Quaternion.Euler(bite, 0f, 0f);
                bladePivot.localRotation = Quaternion.Euler(fan * (inspecting ? show * -18f : -8f), 0f, 0f);
                mechanism.localPosition = basePos + new Vector3(show * -.012f, idleBob + show * .016f + drawFan * .008f, show * -.035f - drawFan * .01f);
                mechanism.localRotation = baseRot * Quaternion.Euler(-show * 8f + drawFan * -6f, -show * 24f + drawFan * 10f, show * 48f + drawFan * 22f + idleRoll);
            }
            else if (model == KnifeModelId.Stiletto)
            {
                // Draw: blade snaps out with a small overshoot. Inspect: side roll and tip presentation.
                float snap = Smooth01(draw, .10f, .42f);
                float overshoot = Mathf.Sin(Mathf.Clamp01((draw - .28f) / .24f) * Mathf.PI);
                float settle = Mathf.Max(0f, overshoot) * (1f - show) * 10f;
                float openAngle = 178f * (1f - snap) - settle;
                bladePivot.localRotation = Quaternion.Euler(openAngle, 0f, 0f);
                mechanism.localRotation = baseRot * Quaternion.Euler(
                    -show * 18f - snap * 2f + show * Mathf.Sin(inspectS * Mathf.PI) * -6f,
                    -show * 36f + show * Mathf.Sin(inspectS * Mathf.PI * 2f) * 10f,
                    show * 58f + idleRoll);
                mechanism.localPosition = basePos + new Vector3(show * -.010f, idleBob + show * .014f, show * -.030f + (1f - snap) * -.014f);
            }
            else if (model == KnifeModelId.Karambit)
            {
                // Draw: quick pull/flip into reverse grip. Inspect: CS-like finger roll/spin around the ring.
                float ready = Smooth01(draw, .0f, .55f);
                float drawFlip = (1f - ready) * 1f;
                float spin = inspecting ? Mathf.Sin(inspectS * Mathf.PI * 2f) * 165f : 0f;
                float roll = inspecting ? Mathf.Sin(inspectS * Mathf.PI * 2f) * 18f : 0f;
                float present = show * Mathf.Sin(inspectS * Mathf.PI);
                bladePivot.localRotation = Quaternion.Euler(0f, 0f, 0f);
                mechanism.localRotation = baseRot * Quaternion.Euler(
                    Mathf.Lerp(34f, 0f, ready) - present * 28f + roll,
                    Mathf.Lerp(28f, -8f, ready) - present * 35f,
                    Mathf.Lerp(-48f, 8f, ready) + spin + present * 40f);
                mechanism.localPosition = basePos + new Vector3(
                    present * -.018f + Mathf.Sin(inspectS * Mathf.PI * 2f) * show * .010f,
                    idleBob + present * .024f + drawFlip * -.010f,
                    Mathf.Lerp(-.062f, 0f, ready) + present * -.024f);
            }
            else
            {
                // Classic/Huntsman: draw slice-in, inspect flips blade to show both sides.
                float ready = Smooth01(draw, .0f, .45f);
                float flip = inspecting ? Mathf.Sin(inspectS * Mathf.PI * 2f) * 85f : 0f;
                float tilt = show * Mathf.Sin(inspectS * Mathf.PI);
                bladePivot.localRotation = Quaternion.identity;
                mechanism.localRotation = baseRot * Quaternion.Euler(
                    Mathf.Lerp(18f, 0f, ready) - tilt * 24f,
                    Mathf.Lerp(10f, 0f, ready) - tilt * 46f + Mathf.Sin(inspectS * Mathf.PI * 2f) * show * 12f,
                    Mathf.Lerp(-18f, 0f, ready) + flip + tilt * 24f + idleRoll);
                mechanism.localPosition = basePos + new Vector3(tilt * -.014f, idleBob + tilt * .018f, Mathf.Lerp(-.035f, 0f, ready) + tilt * -.022f);
            }
        }

        private void BuildBladeMesh(KnifeModelId kind, Material bladeMat)
        {
            float length = kind == KnifeModelId.Stiletto ? .245f : kind == KnifeModelId.Classic ? .235f : kind == KnifeModelId.Karambit ? .175f : .205f;
            float width = kind == KnifeModelId.Stiletto ? .020f : kind == KnifeModelId.Classic ? .052f : kind == KnifeModelId.Karambit ? .046f : .038f;
            var bladeObject = new GameObject(kind + " blade", typeof(MeshFilter), typeof(MeshRenderer));
            bladeObject.transform.SetParent(bladePivot, false);
            Mesh mesh = BuildBlade(kind, length, width);
            meshes.Add(mesh);
            bladeObject.GetComponent<MeshFilter>().sharedMesh = mesh;
            bladeObject.GetComponent<MeshRenderer>().sharedMaterial = bladeMat;

            // Ricasso / blade root collar for a more finished look.
            float collarW = kind == KnifeModelId.Stiletto ? .028f : kind == KnifeModelId.Butterfly ? .030f : .036f;
            float collarH = kind == KnifeModelId.Stiletto ? .014f : .018f;
            Part("Blade collar", bladePivot, new Vector3(0f, kind == KnifeModelId.Karambit ? -.006f : 0f, .010f),
                new Vector3(collarW, collarH, .028f), bladeMat);
        }

        public static Mesh BuildBlade(KnifeModelId kind, float length, float width)
        {
            const int sections = 14;
            // 6-point wedge cross section: spine, upperR, edgeR, edge, edgeL, upperL
            var vertices = new List<Vector3>((sections + 1) * 6 + 2);
            var uv = new List<Vector2>((sections + 1) * 6 + 2);
            var indices = new List<int>(sections * 6 * 6 + 48);

            for (int i = 0; i <= sections; i++)
            {
                float t = i / (float)sections;
                Profile(kind, t, width, length, out float halfW, out float yCenter, out float thick);

                // Cross section in local XY, blade runs along +Z.
                Vector3[] ring = new Vector3[6];
                ring[0] = new Vector3(0f, yCenter + halfW, t * length);                    // spine
                ring[1] = new Vector3(thick, yCenter + halfW * .45f, t * length);           // upper right
                ring[2] = new Vector3(thick * .35f, yCenter - halfW * .10f, t * length);    // lower right
                ring[3] = new Vector3(0f, yCenter - halfW, t * length);                     // edge
                ring[4] = new Vector3(-thick * .35f, yCenter - halfW * .10f, t * length);   // lower left
                ring[5] = new Vector3(-thick, yCenter + halfW * .45f, t * length);          // upper left

                for (int p = 0; p < 6; p++)
                {
                    vertices.Add(ring[p]);
                    uv.Add(new Vector2(t, p / 5f));
                }

                if (i == 0) continue;
                int prev = (i - 1) * 6;
                int curr = i * 6;
                for (int p = 0; p < 6; p++)
                {
                    int n = (p + 1) % 6;
                    indices.Add(prev + p); indices.Add(curr + p); indices.Add(curr + n);
                    indices.Add(prev + p); indices.Add(curr + n); indices.Add(prev + n);
                }
            }

            // Cap start and tip
            AddCap(vertices, uv, indices, 0, 6, false);
            AddCap(vertices, uv, indices, sections * 6, 6, true);

            var mesh = new Mesh { name = "Mirage " + kind + " blade" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        private static void Profile(KnifeModelId kind, float t, float width, float length, out float halfW, out float yCenter, out float thick)
        {
            float tipTaper;
            switch (kind)
            {
                case KnifeModelId.Karambit:
                    tipTaper = 1f - Mathf.Pow(t, 2.2f);
                    halfW = width * .5f * Mathf.Lerp(.55f, 1.05f, Smooth01(t, 0f, .35f)) * Mathf.Max(.06f, tipTaper);
                    yCenter = -Mathf.Sin(t * Mathf.PI) * width * .75f - t * width * .15f;
                    thick = .0048f * Mathf.Lerp(1.1f, .10f, Mathf.Pow(t, 1.4f));
                    break;
                case KnifeModelId.Stiletto:
                    tipTaper = 1f - Mathf.Pow(t, 4.5f);
                    halfW = width * .5f * Mathf.Max(.04f, tipTaper);
                    yCenter = 0f;
                    thick = .0034f * Mathf.Lerp(1f, .08f, t);
                    break;
                case KnifeModelId.Butterfly:
                    tipTaper = 1f - Mathf.Pow(t, 2.8f);
                    halfW = width * .5f * Mathf.Lerp(.72f, 1f, Smooth01(t, 0f, .25f)) * Mathf.Max(.05f, tipTaper);
                    yCenter = Mathf.Sin(t * Mathf.PI) * width * .10f;
                    thick = .0042f * Mathf.Lerp(1f, .10f, Mathf.Pow(t, 1.3f));
                    break;
                default: // Classic / Huntsman-like
                    tipTaper = 1f - Mathf.Pow(t, 2.4f);
                    halfW = width * .5f * Mathf.Lerp(.65f, 1.05f, Smooth01(t, 0f, .28f)) * Mathf.Max(.05f, tipTaper);
                    yCenter = -t * width * .18f + Mathf.Sin(t * Mathf.PI) * width * .05f;
                    thick = .0048f * Mathf.Lerp(1.05f, .10f, Mathf.Pow(t, 1.25f));
                    break;
            }
        }

        private static void AddCap(List<Vector3> vertices, List<Vector2> uv, List<int> indices, int ringStart, int ringCount, bool tip)
        {
            int centerIndex = vertices.Count;
            Vector3 center = Vector3.zero;
            for (int i = 0; i < ringCount; i++) center += vertices[ringStart + i];
            center /= ringCount;
            // Pull tip cap slightly forward for a pointier look.
            if (tip) center.z += .003f;
            vertices.Add(center);
            uv.Add(new Vector2(tip ? 1f : 0f, .5f));
            for (int i = 0; i < ringCount; i++)
            {
                int a = ringStart + i;
                int b = ringStart + (i + 1) % ringCount;
                if (tip) { indices.Add(centerIndex); indices.Add(a); indices.Add(b); }
                else { indices.Add(centerIndex); indices.Add(b); indices.Add(a); }
            }
        }

        private void BuildKarambit(Material steel, Material grip)
        {
            // Curved tactical handle (approximated with segments).
            Part("Handle spine", mechanism, new Vector3(0f, -.004f, -.055f), new Vector3(.028f, .034f, .118f), grip);
            Part("Handle belly", mechanism, new Vector3(0f, -.018f, -.062f), new Vector3(.024f, .018f, .092f), grip);
            Part("Pommel cap", mechanism, new Vector3(0f, -.010f, -.120f), new Vector3(.030f, .038f, .014f), steel);
            Part("Finger guard", mechanism, new Vector3(0f, -.038f, -.012f), new Vector3(.034f, .016f, .034f), steel);
            Part("Guard lip", mechanism, new Vector3(0f, -.046f, -.020f), new Vector3(.028f, .008f, .020f), steel);

            // Finger grooves
            for (int i = 0; i < 4; i++)
            {
                float z = -.034f - i * .020f;
                Part("Finger groove", mechanism, new Vector3(.015f, -.010f, z), new Vector3(.004f, .018f, .010f), steel);
                Part("Finger groove", mechanism, new Vector3(-.015f, -.010f, z), new Vector3(.004f, .018f, .010f), steel);
            }

            // Karambit finger ring (signature).
            Transform ring = Node("Finger ring", mechanism, new Vector3(0f, .006f, -.136f));
            BuildRing(ring, steel, .020f, .0085f, .012f);

            // Pivot hardware
            Pin(mechanism, steel);
            Part("Pivot screw", mechanism, new Vector3(.018f, 0f, 0f), new Vector3(.004f, .014f, .014f), steel);
            Part("Pivot screw", mechanism, new Vector3(-.018f, 0f, 0f), new Vector3(.004f, .014f, .014f), steel);
        }

        private void BuildButterfly(Material steel, Material grip)
        {
            safeHandle = Node("Safe handle hinge", mechanism, new Vector3(0f, -.017f, 0f));
            biteHandle = Node("Bite handle hinge", mechanism, new Vector3(0f, .017f, 0f));

            BuildBalisongHandle(safeHandle, steel, grip, false);
            BuildBalisongHandle(biteHandle, steel, grip, true);

            // Bite-side latch
            Part("Latch base", biteHandle, new Vector3(0f, -.010f, -.132f), new Vector3(.016f, .010f, .018f), steel);
            Part("Latch hook", biteHandle, new Vector3(0f, -.020f, -.140f), new Vector3(.012f, .018f, .008f), steel);

            // Central pivot/spacers
            Pin(mechanism, steel);
            Part("Pivot spacer", mechanism, new Vector3(0f, 0f, .006f), new Vector3(.020f, .040f, .006f), steel);
        }

        private void BuildBalisongHandle(Transform handle, Material steel, Material grip, bool bite)
        {
            // Sandwich construction: two steel sides + grip insets.
            Part("Handle spine", handle, new Vector3(0f, 0f, -.072f), new Vector3(.022f, .014f, .148f), steel);
            Part("Handle outer plate", handle, new Vector3(0f, bite ? .010f : -.010f, -.072f), new Vector3(.024f, .004f, .146f), steel);
            Part("Handle inner plate", handle, new Vector3(0f, bite ? -.006f : .006f, -.072f), new Vector3(.024f, .003f, .146f), steel);
            Part("Grip inset", handle, new Vector3(-.012f, 0f, -.078f), new Vector3(.003f, .010f, .112f), grip);

            // Skeletonized holes (dark insets)
            for (int i = 0; i < 4; i++)
            {
                float z = -.038f - i * .026f;
                Part("Handle cutout", handle, new Vector3(0f, 0f, z), new Vector3(.012f, .016f, .014f), grip);
            }

            // Channel/jimping lines
            for (int i = 0; i < 5; i++)
            {
                float z = -.030f - i * .022f;
                Part("Handle channel", handle, new Vector3(.013f, 0f, z), new Vector3(.003f, .009f, .010f), grip);
            }

            Part("Handle end", handle, new Vector3(0f, 0f, -.148f), new Vector3(.026f, .016f, .010f), steel);
            Pin(handle, steel);
        }

        private void BuildStiletto(Material steel, Material grip)
        {
            Part("Slim grip", mechanism, new Vector3(0f, 0f, -.072f), new Vector3(.024f, .026f, .138f), grip);
            Part("Grip scale left", mechanism, new Vector3(-.013f, 0f, -.072f), new Vector3(.003f, .022f, .128f), steel);
            Part("Grip scale right", mechanism, new Vector3(.013f, 0f, -.072f), new Vector3(.003f, .022f, .128f), steel);
            Part("Pommel", mechanism, new Vector3(0f, 0f, -.144f), new Vector3(.028f, .030f, .012f), steel);
            Part("Crossguard", mechanism, new Vector3(0f, 0f, -.004f), new Vector3(.030f, .072f, .010f), steel);
            Part("Guard accent", mechanism, new Vector3(0f, 0f, -.010f), new Vector3(.026f, .058f, .005f), grip);

            for (int i = 0; i < 6; i++)
            {
                float z = -.030f - i * .018f;
                Part("Grip groove", mechanism, new Vector3(-.014f, 0f, z), new Vector3(.003f, .016f, .004f), steel);
                Part("Grip groove", mechanism, new Vector3(.014f, 0f, z), new Vector3(.003f, .016f, .004f), steel);
            }

            // Slide release / firing button
            Part("Release button", mechanism, new Vector3(-.016f, .004f, -.042f), new Vector3(.006f, .010f, .014f), steel);
            Part("Release recess", mechanism, new Vector3(-.014f, .004f, -.042f), new Vector3(.004f, .014f, .022f), grip);
            Pin(mechanism, steel);
        }

        private void BuildClassic(Material steel, Material grip)
        {
            Part("Contoured grip", mechanism, new Vector3(0f, 0f, -.070f), new Vector3(.028f, .038f, .132f), grip);
            Part("Grip scale left", mechanism, new Vector3(-.015f, 0f, -.070f), new Vector3(.003f, .032f, .118f), steel);
            Part("Grip scale right", mechanism, new Vector3(.015f, 0f, -.070f), new Vector3(.003f, .032f, .118f), steel);
            Part("Pommel", mechanism, new Vector3(0f, 0f, -.140f), new Vector3(.032f, .040f, .014f), steel);
            Part("Finger guard", mechanism, new Vector3(0f, -.006f, -.006f), new Vector3(.036f, .062f, .014f), steel);
            Part("Guard notch", mechanism, new Vector3(0f, -.028f, -.010f), new Vector3(.026f, .014f, .010f), grip);

            // Grip screws / pins
            for (int i = 0; i < 3; i++)
            {
                float z = -.040f - i * .034f;
                Part("Grip screw", mechanism, new Vector3(.016f, 0f, z), new Vector3(.004f, .010f, .010f), steel);
                Part("Grip screw", mechanism, new Vector3(-.016f, 0f, z), new Vector3(.004f, .010f, .010f), steel);
            }

            // Spine jimping near guard
            for (int i = 0; i < 5; i++)
            {
                float z = .018f + i * .008f;
                Part("Spine jimping", mechanism, new Vector3(0f, .022f, z), new Vector3(.018f, .003f, .004f), steel);
            }

            Pin(mechanism, steel);
        }

        private static void BuildRing(Transform parent, Material material, float radius, float thickness, float depth)
        {
            const int segments = 8;
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                float mid = (a0 + a1) * .5f;
                Vector3 pos = new Vector3(0f, Mathf.Sin(mid) * radius, Mathf.Cos(mid) * radius - radius);
                Vector3 scale = new Vector3(depth, thickness, Mathf.Max(thickness, 2f * radius * Mathf.Tan(Mathf.PI / segments) * .75f));
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = "Ring segment";
                seg.transform.SetParent(parent, false);
                seg.transform.localPosition = pos;
                seg.transform.localRotation = Quaternion.Euler(-mid * Mathf.Rad2Deg, 0f, 0f);
                seg.transform.localScale = scale;
                var col = seg.GetComponent<Collider>();
                if (col != null) { col.enabled = false; Release(col); }
                seg.GetComponent<Renderer>().sharedMaterial = material;
            }

            // Inner ring opening reinforcement (small block)
            Part("Ring root", parent, new Vector3(0f, -radius * .2f, -radius * .1f), new Vector3(depth + .002f, thickness * 1.4f, thickness * 1.6f), material);
        }

        private static float Smooth01(float value, float min, float max)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(min, max, value));
        }

        private static Transform Node(string label, Transform parent, Vector3 position)
        {
            var t = new GameObject(label).transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            return t;
        }

        private static void Part(string label, Transform parent, Vector3 localPos, Vector3 localScale, Material material)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = label;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localRotation = Quaternion.identity;
            g.transform.localScale = localScale;
            var collider = g.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Release(collider);
            }
            var renderer = g.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
        }

        private static void Pin(Transform parent, Material material)
        {
            Part("Pivot pin", parent, Vector3.zero, new Vector3(.034f, .010f, .010f), material);
        }

        internal void DetachOwnedMeshes()
        {
            meshes.Clear();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < meshes.Count; i++)
                Release(meshes[i]);
            meshes.Clear();
        }

        private static void Release(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
    }
}
