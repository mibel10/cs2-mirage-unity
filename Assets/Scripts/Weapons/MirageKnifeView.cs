using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    /// <summary>Original, UV-mapped knife geometry with actual articulated folding parts.</summary>
    public sealed class MirageKnifeView : MonoBehaviour
    {
        private KnifeModelId model;
        private Transform mechanism, bladePivot, safeHandle, biteHandle;
        private readonly List<Mesh> meshes = new List<Mesh>(2);

        public void Build(KnifeModelId kind, Material blade, Material steel, Material grip)
        {
            model = kind;
            mechanism = Node("Knife mechanism", transform, new Vector3(-.02f, -.01f, .09f));
            mechanism.localRotation = Quaternion.Euler(8, -18, 12);
            bladePivot = Node("Blade hinge", mechanism, Vector3.zero);
            float length = kind == KnifeModelId.Stiletto ? .235f : kind == KnifeModelId.Classic ? .225f : .205f;
            float width = kind == KnifeModelId.Stiletto ? .023f : kind == KnifeModelId.Classic ? .058f : .041f;
            var bladeObject = new GameObject(kind + " original blade", typeof(MeshFilter), typeof(MeshRenderer));
            bladeObject.transform.SetParent(bladePivot, false);
            Mesh mesh = BuildBlade(kind, length, width);
            meshes.Add(mesh);
            bladeObject.GetComponent<MeshFilter>().sharedMesh = mesh;
            bladeObject.GetComponent<MeshRenderer>().sharedMaterial = blade;

            if (kind == KnifeModelId.Butterfly)
            {
                safeHandle = Node("Safe handle hinge", mechanism, new Vector3(0, -.016f, 0));
                biteHandle = Node("Bite handle hinge", mechanism, new Vector3(0, .016f, 0));
                foreach (Transform handle in new[] { safeHandle, biteHandle })
                {
                    Part("Skeleton handle", handle, new Vector3(0, 0, -.068f), new Vector3(.025f, .019f, .142f), steel);
                    Part("Grip inset", handle, new Vector3(-.013f, 0, -.073f), new Vector3(.003f, .012f, .106f), grip);
                    for (int i = 0; i < 5; i++)
                        Part("Machined handle channel", handle, new Vector3(.013f, 0, -.025f - i * .021f),
                            new Vector3(.003f, .011f, .012f), grip);
                    Pin(handle, steel);
                }
                Part("Latch", biteHandle, new Vector3(0, -.014f, -.136f), new Vector3(.014f, .035f, .008f), steel);
            }
            else
            {
                bool slim = kind == KnifeModelId.Stiletto;
                Part("Contoured grip", mechanism, new Vector3(0, 0, -.067f),
                    new Vector3(.026f, slim ? .029f : .037f, .129f), grip);
                Part("Pommel", mechanism, new Vector3(0, 0, -.135f), new Vector3(.030f, .037f, .013f), steel);
                Part(slim ? "Stiletto crossguard" : "Classic finger guard", mechanism,
                    new Vector3(0, 0, -.004f), new Vector3(.033f, slim ? .075f : .065f, .012f), steel);
                for (int i = 0; i < 6; i++)
                    Part("Grip machining", mechanism, new Vector3(-.014f, 0, -.025f - i * .018f),
                        new Vector3(.003f, slim ? .020f : .029f, .004f), steel);
                Pin(mechanism, steel);
                if (slim)
                    Part("Release button", mechanism, new Vector3(-.017f, 0, -.037f), new Vector3(.008f, .011f, .011f), steel);
            }
            ApplyPose(1f, -1f);
        }

        public void ApplyPose(float draw, float inspect)
        {
            if (mechanism == null) return;
            draw = Mathf.Clamp01(draw);
            bool inspecting = inspect >= 0f && inspect < 1f;
            float show = inspecting ? Mathf.Sin(inspect * Mathf.PI) : 0f;
            mechanism.localRotation = Quaternion.Euler(8 - show * 9, -18 - show * 22, 12 + show * 35);
            if (model == KnifeModelId.Butterfly)
            {
                float opening = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(draw * 1.5f));
                float flourish = inspecting ? Mathf.Sin(inspect * Mathf.PI * 4f) * show : 0;
                safeHandle.localRotation = Quaternion.Euler(opening * 180 + flourish * 125, 0, 0);
                biteHandle.localRotation = Quaternion.Euler(-opening * 180 - flourish * 85, 0, 0);
                bladePivot.localRotation = Quaternion.Euler(flourish * 25, 0, 0);
            }
            else if (model == KnifeModelId.Stiletto)
            {
                float snap = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, .42f, draw));
                bladePivot.localRotation = Quaternion.Euler(180 * (1 - snap), 0, 0);
            }
        }

        public static Mesh BuildBlade(KnifeModelId kind, float length, float width)
        {
            const int sections = 12, sides = 8;
            var vertices = new List<Vector3>((sections + 1) * sides + 2);
            var uv = new List<Vector2>((sections + 1) * sides + 2);
            var indices = new List<int>(sections * sides * 6 + 48);
            for (int i = 0; i <= sections; i++)
            {
                float t = i / (float)sections;
                float tip = Mathf.Max(.012f, 1f - Mathf.Pow(t, kind == KnifeModelId.Stiletto ? 3f : 5f));
                float w = width * tip * .5f;
                float center = kind == KnifeModelId.Classic ? -width * .20f * Mathf.Pow(t, 3f) :
                    kind == KnifeModelId.Butterfly ? Mathf.Sin(t * Mathf.PI) * width * .12f : 0;
                float thick = .004f * Mathf.Lerp(1, .12f, t);
                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2 / sides;
                    vertices.Add(new Vector3(Mathf.Cos(a) * thick, center + Mathf.Sin(a) * w, t * length));
                    uv.Add(new Vector2(t, .5f + Mathf.Sin(a) * .5f));
                    if (i == 0) continue;
                    int a0 = (i - 1) * sides + s, a1 = (i - 1) * sides + (s + 1) % sides;
                    int b0 = i * sides + s, b1 = i * sides + (s + 1) % sides;
                    indices.Add(a0); indices.Add(a1); indices.Add(b1);
                    indices.Add(a0); indices.Add(b1); indices.Add(b0);
                }
            }
            for (int end = 0; end < 2; end++)
            {
                int center = vertices.Count;
                int ring = end * sections * sides;
                vertices.Add(new Vector3(0, end == 0 ? 0 : vertices[ring].y, end * length));
                uv.Add(new Vector2(end, .5f));
                for (int s = 0; s < sides; s++)
                {
                    indices.Add(center);
                    indices.Add(ring + (end == 0 ? (s + 1) % sides : s));
                    indices.Add(ring + (end == 0 ? s : (s + 1) % sides));
                }
            }
            var mesh = new Mesh { name = "Mirage original " + kind + " beveled blade" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Transform Node(string label, Transform parent, Vector3 position)
        {
            var t = new GameObject(label).transform;
            t.SetParent(parent, false); t.localPosition = position;
            return t;
        }
        private static void Part(string label, Transform parent, Vector3 p, Vector3 size, Material material)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = label; g.transform.SetParent(parent, false);
            g.transform.localPosition = p; g.transform.localScale = size;
            var collider = g.GetComponent<Collider>(); collider.enabled = false; Release(collider);
            g.GetComponent<Renderer>().sharedMaterial = material;
        }
        private static void Pin(Transform parent, Material material) =>
            Part("Pivot pin", parent, Vector3.zero, new Vector3(.034f, .012f, .012f), material);

        private void OnDestroy()
        {
            foreach (Mesh mesh in meshes) Release(mesh);
        }
        private static void Release(UnityEngine.Object value)
        {
            if(value==null)return;
            if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);
        }
    }
}
