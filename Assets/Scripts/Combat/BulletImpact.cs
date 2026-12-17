using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS2Prototype.Combat
{
    /// <summary>Surface-specific impressions and short-lived fragments with a bounded scene pool.</summary>
    public sealed class BulletImpact : MonoBehaviour
    {
        private enum Surface { Concrete, Metal, Wood, Flesh, Glass, Sand }
        private const int Capacity = 56;
        private const int Pieces = 3;
        private static readonly List<BulletImpact> Pool = new List<BulletImpact>(Capacity);
        private static readonly RaycastHit[] Query = new RaycastHit[8];
        private static int cursor;
        private static Mesh scarMesh, splinterMesh, chipMesh;
        private static Material[] scars, flakes;

        private MeshRenderer scar;
        private readonly Transform[] fragment = new Transform[Pieces];
        private Transform attachedSurface;
        private Collider surfaceCollider;
        private bool hasSurface;
        private Vector3 localPosition,localNormal;
        private Quaternion fixedRotation;
        private readonly Vector3[] velocities = new Vector3[Pieces];
        private readonly Quaternion[] angles = new Quaternion[Pieces];
        private Vector3 hitNormal, hitPosition;
        private Surface surface;
        private float begin, fragmentLife, markLife, markSize;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Pool.Clear();
            cursor = 0;
            DestroyAsset(scarMesh);
            DestroyAsset(splinterMesh);
            DestroyAsset(chipMesh);
            if (scars != null) foreach (var mat in scars) DestroyAsset(mat);
            if (flakes != null) foreach (var mat in flakes) DestroyAsset(mat);
            scars = flakes = null;
            scarMesh = splinterMesh = chipMesh = null;
        }

        private static void DestroyAsset(UnityEngine.Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }

        private static bool PrepareAssets()
        {
            if (scarMesh != null && scars != null) return true;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return false;
            scars = MakeMaterials(shader, new[] {
                new Color32(55, 49, 45, 255), new Color32(89, 91, 98, 255),
                new Color32(65, 37, 22, 255), new Color32(144, 41, 37, 255),
                new Color32(190, 220, 235, 180), new Color32(120, 108, 86, 255) }, "Mirage impact mark");
            flakes = MakeMaterials(shader, new[] {
                new Color32(181, 165, 148, 255), new Color32(255, 202, 97, 255),
                new Color32(175, 123, 76, 255), new Color32(140, 51, 49, 255),
                new Color32(220, 245, 255, 220), new Color32(210, 190, 140, 255) }, "Mirage impact chip");
            scarMesh = Fan("Chipped surface outline", 11, false);
            splinterMesh = Fan("Split fiber outline", 4, true);
            chipMesh = Fan("Small impact chip", 6, false);
            return true;
        }

        private static Material[] MakeMaterials(Shader shader, Color32[] colors, string label)
        {
            var mats = new Material[colors.Length];
            for (int i = 0; i < colors.Length; i++)
                mats[i] = new Material(shader) { color = colors[i], name = label };
            return mats;
        }

        private static Mesh Fan(string label, int sides, bool longShape)
        {
            var points = new Vector3[sides+1];
            var triangles = new int[sides*3];
            for (int i = 0; i < sides; i++)
            {
                float angle = 2f * Mathf.PI * i / sides;
                float radius = .5f * (.76f + ((i * 13 + 5) % 7) * .052f);
                points[i+1] = new Vector3(Mathf.Cos(angle)*radius, Mathf.Sin(angle)*radius*(longShape ? .32f : 1f), 0f);
                // Camera faces the negative Z side (like the Unity quad).
                triangles[3*i]=0;
                triangles[3*i+1]=1+((i+1)%sides);
                triangles[3*i+2]=i+1;
            }
            var mesh = new Mesh { name = label, vertices = points, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static void Prewarm(int count = 4)
        {
            if (!PrepareAssets()) return;
            for (int i = Pool.Count - 1; i >= 0; i--)
                if (Pool[i] == null) Pool.RemoveAt(i);
            count = Mathf.Clamp(count, 0, Capacity);
            while (Pool.Count < count)
            {
                var node = new GameObject("Pooled surface impact");
                node.SetActive(false);
                var entry = node.AddComponent<BulletImpact>();
                entry.Build();
                Pool.Add(entry);
            }
        }

        public static void Spawn(Vector3 position, Vector3 normal, bool isFleshHit, Collider collider = null)
        {
            if (!Finite(position) || !Finite(normal) || normal.sqrMagnitude < .01f || !PrepareAssets()) return;
            normal.Normalize();
            if (collider == null && !isFleshHit) collider = ResolveCollider(position,normal);
            for (int i=Pool.Count-1; i>=0; i--) if (Pool[i] == null) Pool.RemoveAt(i);
            BulletImpact impact = null;
            for (int i=0; i<Pool.Count && impact==null; i++)
                if (!Pool[i].gameObject.activeSelf) impact=Pool[i];

            if (impact == null && Pool.Count < Capacity)
            {
                var node = new GameObject("Pooled surface impact");
                impact = node.AddComponent<BulletImpact>();
                impact.Build();
                Pool.Add(impact);
            }
            else if (impact == null)
            {
                impact=Pool[cursor%Pool.Count];
                cursor=(cursor+1)%Pool.Count;
            }
            impact.Show(position,normal,isFleshHit ? Surface.Flesh : Classify(collider),collider);
        }

        private static bool Finite(Vector3 p) => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z);

        private static Collider ResolveCollider(Vector3 p,Vector3 normal)
        {
            int n=Physics.RaycastNonAlloc(p+normal*.04f,-normal,Query,.085f,~0,QueryTriggerInteraction.Ignore);
            int nearest=-1;
            for (int i=0;i<n;i++)
                if (nearest < 0 || Query[i].distance < Query[nearest].distance) nearest=i;
            return nearest < 0 ? null : Query[nearest].collider;
        }

                private static Surface Classify(Collider collider)
        {
            if (collider == null) return Surface.Concrete;
            var renderer = collider.GetComponent<Renderer>();
            var visual = renderer != null ? renderer.sharedMaterial : null;
            string name = collider.name, material = visual != null ? visual.name : "";
            if (Matches(name,"glass","vidro","window","janela") || Matches(material,"glass","vidro","window")) return Surface.Glass;
            if (Matches(name,"sand","dirt","soil","areia","terra","mud") || Matches(material,"sand","dirt","soil","areia")) return Surface.Sand;
            if (Matches(name,"metal","steel","aco","trilho","grade","container") || Matches(material,"metal","steel","aco","iron")) return Surface.Metal;
            if (Matches(name,"wood","crate","plank","madeira","caixote") || Matches(material,"wood","timber","madeira")) return Surface.Wood;
            return Surface.Concrete;
        }

        private static bool Matches(string value,string a,string b,string c,string d=null,string e=null,string f=null,string g=null) =>
            Has(value,a) || Has(value,b) || Has(value,c) || Has(value,d) || Has(value,e) || Has(value,f) || Has(value,g);
        private static bool Has(string value,string part) =>
            part != null && value.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0;

        private void Build()
        {
            scar = MakeRenderer(transform,"Mark",scarMesh);
            for(int i=0;i<Pieces;i++) fragment[i]=MakeRenderer(transform,"Fragment",chipMesh).transform;
        }

        private static MeshRenderer MakeRenderer(Transform parent,string label,Mesh mesh)
        {
            var item = new GameObject(label);
            item.transform.SetParent(parent,false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r=item.AddComponent<MeshRenderer>();
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            r.lightProbeUsage=LightProbeUsage.Off;
            r.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return r;
        }

        private void Show(Vector3 point,Vector3 normal,Surface type,Collider collider)
        {
            hitPosition = point;
            hitNormal = normal;
            surface = type;
            hasSurface = collider != null;
            surfaceCollider = collider;
            attachedSurface = hasSurface ? collider.transform : null;
            if (hasSurface)
            {
                localPosition=attachedSurface.InverseTransformPoint(point);
                localNormal=attachedSurface.InverseTransformDirection(normal);
            }
            Vector3 up=Mathf.Abs(normal.y)>.92f?Vector3.right:Vector3.up;
            fixedRotation=Quaternion.LookRotation(-normal,up);
            begin=Time.time;
            fragmentLife = type == Surface.Metal ? .145f : type == Surface.Wood ? .26f : type == Surface.Glass ? .18f : type == Surface.Sand ? .12f : .21f;
            markLife = type == Surface.Flesh ? .24f : type == Surface.Sand ? 4.5f : 7f;
            markSize = type == Surface.Metal ? .076f : type == Surface.Wood ? .105f : type == Surface.Glass ? .07f : type == Surface.Sand ? .11f : .092f;
            scar.sharedMaterial=scars[(int)type];
            scar.transform.SetPositionAndRotation(point+normal*.004f,fixedRotation);
            scar.transform.localScale=new Vector3(markSize,markSize,1f);
            scar.enabled=true;
            for (int i=0;i<Pieces;i++)
            {
                Transform piece=fragment[i];
                piece.GetComponent<MeshFilter>().sharedMesh = type==Surface.Wood || type==Surface.Metal ? splinterMesh : chipMesh;
                piece.GetComponent<MeshRenderer>().sharedMaterial = flakes[(int)type];
                float direction = i * 2.094395f + UnityEngine.Random.Range(-.32f,.32f);
                Vector3 lateral=fixedRotation*new Vector3(Mathf.Cos(direction),Mathf.Sin(direction),0f);
                float burst = type==Surface.Metal ? 1.55f : type==Surface.Glass ? 1.1f : type==Surface.Sand ? 0.45f : .76f;
                velocities[i]=normal*burst+lateral*(.45f+i*.20f);
                angles[i]=fixedRotation * Quaternion.Euler(0f,0f,direction*Mathf.Rad2Deg);
                piece.SetPositionAndRotation(point+normal*.014f,angles[i]);
                float pieceScale = type==Surface.Glass ? .028f : type==Surface.Sand ? .045f : .035f;
                piece.localScale=Vector3.one*pieceScale;
                piece.gameObject.SetActive(true);
            }
            gameObject.SetActive(true);
        }

        private void Update()
        {
            float elapsed=Time.time-begin;
            if (elapsed >= markLife || (hasSurface && (surfaceCollider == null ||
                !surfaceCollider.enabled || !surfaceCollider.gameObject.activeInHierarchy)))
            {
                gameObject.SetActive(false);
                return;
            }
            if (attachedSurface != null)
            {
                Vector3 n=attachedSurface.TransformDirection(localNormal);
                scar.transform.SetPositionAndRotation(attachedSurface.TransformPoint(localPosition)+n*.004f,
                    Quaternion.LookRotation(-n,Mathf.Abs(n.y)>.92f?Vector3.right:Vector3.up));
            }
            for (int i=0;i<Pieces;i++)
            {
                Transform piece=fragment[i];
                if (elapsed >= fragmentLife)
                {
                    if (piece.gameObject.activeSelf) piece.gameObject.SetActive(false);
                    continue;
                }
                float size=surface==Surface.Metal?.066f:surface==Surface.Wood?.058f:surface==Surface.Glass?.04f:surface==Surface.Sand?.05f:.052f;
                float fade=1f-elapsed/fragmentLife;
                piece.position=hitPosition+hitNormal*.014f+velocities[i]*elapsed+Vector3.down*(1.35f*elapsed*elapsed);
                piece.rotation=angles[i]*Quaternion.Euler(0f,0f,elapsed*(80+i*130));
                piece.localScale = size * fade * Vector3.one;
            }
        }
    }
}
