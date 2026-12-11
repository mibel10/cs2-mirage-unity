using System;
using System.Collections.Generic;
using CS2Prototype.Combat;
using UnityEngine;

namespace CS2Prototype.Player
{
    /// <summary>Shared original CT/T mesh rig for bots and network avatars. Never drives actor position.</summary>
    public sealed class MirageOperatorModel : MonoBehaviour
    {
        private readonly List<Mesh> meshes = new List<Mesh>(24);
        private readonly List<Material> materials = new List<Material>(8);
        private readonly Transform[] thighs = new Transform[2], shins = new Transform[2], boots = new Transform[2];
        private Transform torso, head, rifle;
        private Vector3 previous, motion;
        private float phase, gait, kick;
        private bool initialized, externalMotion, frozen;

        public static MirageOperatorModel ReplaceBot(GameObject actor, bool ct)
        {
            var existing = actor.GetComponentInChildren<MirageOperatorModel>();
            if (existing != null) { existing.frozen = false; return existing; }
            // Keep the movement controller, replace only the old art and damage volumes.
            foreach (Renderer r in actor.GetComponentsInChildren<Renderer>()) r.enabled = false;
            foreach (Collider c in actor.GetComponentsInChildren<Collider>())
                if (!(c is CharacterController)) c.enabled = false;
            var node = new GameObject("Mirage operator / " + (ct ? "Vanguard" : "Ember"));
            node.transform.SetParent(actor.transform, false);
            var model = node.AddComponent<MirageOperatorModel>();
            HealthSystem health = actor.GetComponent<HealthSystem>();
            model.Build(ct, (part, region) =>
            {
                var hit = part.AddComponent<Hitbox>();
                hit.targetHealth = health; hit.isHead = region == HitboxRegion.Head;
                hit.damageMultiplier = HitboxMultipliers.GetMultiplier(region);
            });
            return model;
        }

        public void Build(bool ct, Action<GameObject, HitboxRegion> addHitbox = null)
        {
            Material cloth = Mat("Woven uniform", ct ? C(43,67,88) : C(133,105,69), .12f);
            Material armor = Mat("Ceramic armor", ct ? C(30,45,56) : C(65,68,51), .27f);
            Material dark = Mat("Rubber and webbing", C(24,31,35), .16f);
            Material accent = Mat("Team identifiers", ct ? C(93,177,210) : C(226,151,68), .30f);
            Material skin = Mat("Face detail", C(169,129,101), .16f);
            Material metal = Mat("Weapon alloy", C(67,78,86), .62f);
            Material wood = Mat("Weapon furniture", ct ? C(35,47,53) : C(116,68,37), .25f);

            torso = Node("Articulated upper body", transform, new Vector3(0, .94f, 0));
            Sculpt("Tailored torso", torso, new Vector3(0,.22f,0),
                new[] { -.27f,-.21f,.17f,.27f }, new[] { .18f,.22f,.25f,.185f },
                new[] { .115f,.145f,.14f,.105f }, cloth, HitboxRegion.UpperChest, addHitbox);
            Box("Front armor plate", torso, new Vector3(0,.24f,.133f), new Vector3(.34f,.34f,.065f), armor);
            Box("Back plate", torso, new Vector3(0,.23f,-.14f), new Vector3(.32f,.35f,.07f), armor);
            Box("Utility belt", transform, new Vector3(0,.87f,0), new Vector3(.43f,.075f,.28f), dark);
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Shoulder harness", torso, new Vector3(side*.15f,.34f,.155f), new Vector3(.045f,.31f,.025f), dark);
                Box("Magazine pouch", torso, new Vector3(side*.105f,.105f,.19f), new Vector3(.09f,.15f,.055f), armor);
                Box("Pouch clasp", torso, new Vector3(side*.105f,.14f,.224f), new Vector3(.043f,.022f,.012f), accent);
                Box("Team shoulder patch", torso, new Vector3(side*.253f,.33f,.015f), new Vector3(.018f,.075f,.10f), accent);
                Box("Radio aerial", torso, new Vector3(side*.15f,.50f,-.18f), new Vector3(.009f,.23f,.009f), dark);
            }
            Box("Backpack", torso, new Vector3(0,.17f,-.23f), new Vector3(.28f,.36f,.12f), armor);
            Sculpt("Pelvis", transform, new Vector3(0,.84f,0), new[] { -.10f,.08f },
                new[] { .19f,.20f }, new[] { .12f,.13f }, cloth);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1 : 1;
                HitboxRegion leg = i == 0 ? HitboxRegion.LeftLeg : HitboxRegion.RightLeg;
                HitboxRegion arm = i == 0 ? HitboxRegion.LeftArm : HitboxRegion.RightArm;
                thighs[i] = Sculpt("Thigh " + i, transform, Vector3.zero, new[] { -.5f,-.39f,.36f,.5f },
                    new[] { .066f,.088f,.095f,.071f }, new[] { .072f,.092f,.10f,.074f }, cloth, leg, addHitbox);
                shins[i] = Sculpt("Shin " + i, transform, Vector3.zero, new[] { -.5f,-.35f,.32f,.5f },
                    new[] { .054f,.065f,.079f,.065f }, new[] { .061f,.078f,.087f,.068f }, cloth, leg, addHitbox);
                boots[i] = Sculpt("Sculpted boot " + i, transform, Vector3.zero, new[] { -.07f,-.04f,.045f,.075f },
                    new[] { .073f,.084f,.077f,.057f }, new[] { .13f,.15f,.13f,.073f }, dark, leg, addHitbox);
                Box("Knee armor " + i, shins[i], new Vector3(0,.34f,.077f), new Vector3(.12f,.20f,.035f), armor);
                Transform sleeve = Sculpt("Sleeve " + i, torso, new Vector3(side*.245f,.22f,.04f),
                    new[] { -.19f,-.13f,.14f,.19f }, new[] { .06f,.083f,.087f,.065f },
                    new[] { .06f,.078f,.08f,.063f }, cloth, arm, addHitbox);
                sleeve.localRotation = Quaternion.Euler(55,side*12,side*15);
                Transform forearm = Sculpt("Forearm " + i, torso, new Vector3(side*.19f,.20f,.235f),
                    new[] { -.15f,-.10f,.09f,.15f }, new[] { .049f,.065f,.071f,.052f },
                    new[] { .05f,.061f,.068f,.051f }, cloth, arm, addHitbox);
                forearm.localRotation = Quaternion.Euler(85,side*30,side*-13);
                Box("Glove " + i, torso, new Vector3(side*.12f,.23f,.38f), new Vector3(.095f,.095f,.12f), dark, arm, addHitbox);
            }
            head = Sculpt("Faceted head", torso, new Vector3(0,.65f,0),
                new[] { -.16f,-.11f,.06f,.14f,.17f }, new[] { .09f,.14f,.15f,.12f,.06f },
                new[] { .10f,.145f,.14f,.12f,.065f }, ct ? armor : dark, HitboxRegion.Head, addHitbox);
            if (ct)
            {
                Sculpt("Ballistic helmet", head, new Vector3(0,.10f,-.012f), new[] { -.04f,.04f,.10f,.14f },
                    new[] { .17f,.169f,.14f,.07f }, new[] { .157f,.157f,.13f,.07f }, armor);
                Box("Helmet brow", head, new Vector3(0,.06f,.145f), new Vector3(.30f,.027f,.034f), accent);
                Box("Goggle lens", head, new Vector3(0,.015f,.145f), new Vector3(.235f,.071f,.031f), metal);
                for (int s=-1;s<=1;s+=2)
                    Box("Headset",head,new Vector3(s*.153f,-.006f,0),new Vector3(.045f,.10f,.09f),dark);
                Box("Comms microphone",head,new Vector3(.09f,-.08f,.15f),new Vector3(.10f,.018f,.025f),dark);
            }
            else
            {
                Box("Ember scarf",head,new Vector3(0,-.13f,0),new Vector3(.245f,.085f,.245f),accent);
                Box("Eye opening",head,new Vector3(0,.035f,.14f),new Vector3(.205f,.046f,.018f),skin);
                for(int s=-1;s<=1;s+=2)
                    Box("Eye",head,new Vector3(s*.051f,.039f,.152f),new Vector3(.029f,.016f,.008f),dark);
            }
            rifle = Node(ct ? "Vanguard carbine" : "Ember rifle", torso, new Vector3(.13f,.27f,.40f));
            Box("Receiver",rifle,Vector3.zero,new Vector3(.065f,.10f,.34f),metal);
            Box("Stock",rifle,new Vector3(0,-.012f,-.28f),new Vector3(.055f,.11f,.23f),wood);
            Box("Handguard",rifle,new Vector3(0,.01f,.24f),new Vector3(.063f,.075f,.22f),wood);
            Box("Barrel",rifle,new Vector3(0,.02f,.43f),new Vector3(.024f,.024f,.22f),metal);
            Transform mag = Box("Magazine",rifle,new Vector3(0,-.13f,.08f),new Vector3(.044f,.19f,.072f),dark);
            mag.localRotation = Quaternion.Euler(ct ? 5 : 18,0,0);
            Box("Sight rail",rifle,new Vector3(0,.071f,0),new Vector3(.035f,.026f,.24f),dark);
            previous = transform.parent != null ? transform.parent.position : transform.position;
            Animate(0f);
            initialized = true;
        }

        public void SetMotion(Vector3 worldMotion) { externalMotion = true; motion = worldMotion; }
        public void PulseShot(float strength) => kick = Mathf.Max(kick, strength);
        public void Freeze() => frozen = true;

        private void LateUpdate()
        {
            if (!initialized || frozen || Time.deltaTime <= .00001f) return;
            Vector3 now = transform.parent != null ? transform.parent.position : transform.position;
            if (!externalMotion) motion = Vector3.ClampMagnitude((now - previous) / Time.deltaTime, 8f);
            previous = now;
            Animate(Time.deltaTime);
        }

        private void Animate(float dt)
        {
            Vector3 local = transform.parent != null ? transform.parent.InverseTransformDirection(motion) : motion;
            local.y = 0;
            float speed = local.magnitude;
            gait = Mathf.Lerp(gait, Mathf.Clamp01(speed / 4.4f), 1 - Mathf.Exp(-12 * dt));
            phase += dt * Mathf.Lerp(1.3f, 2.5f, gait) * Mathf.PI * 2;
            for (int i=0;i<2;i++)
            {
                float side = i == 0 ? -1 : 1;
                float step = Mathf.Sin(phase + i * Mathf.PI);
                Vector3 ankle = new Vector3(side*.135f,.14f+Mathf.Max(0,step)*.14f*gait,step*.23f*gait);
                Vector3 hip = new Vector3(side*.135f,.87f,0);
                Vector3 knee = (hip+ankle)*.5f + Vector3.forward*(.07f+Mathf.Max(0,-step)*gait*.10f);
                Bone(thighs[i], hip, knee); Bone(shins[i], knee, ankle);
                if (boots[i] != null) boots[i].localPosition = ankle + new Vector3(0,-.065f,.035f);
            }
            if (torso != null)
            {
                torso.localPosition = new Vector3(0,.94f+Mathf.Sin(phase*2)*.012f*gait+Mathf.Sin(Time.time*2)*.004f,0);
                torso.localRotation = Quaternion.Euler(Mathf.Clamp(local.z*1.2f,-6,6),0,Mathf.Clamp(-local.x*1.6f,-8,8));
            }
            if (head != null) head.localRotation = Quaternion.Euler(Mathf.Sin(Time.time*1.7f)*1.4f,Mathf.Sin(Time.time*.7f)*2.4f,0);
            if (rifle != null) rifle.localRotation = Quaternion.Euler(-kick*11,0,kick*2);
            kick *= Mathf.Exp(-18*dt);
        }

        private static void Bone(Transform bone,Vector3 from,Vector3 to)
        {
            if (bone == null) return;
            Vector3 delta=to-from;
            bone.localPosition=(from+to)*.5f;
            bone.localRotation=Quaternion.FromToRotation(Vector3.up,delta.normalized);
            bone.localScale=new Vector3(1,delta.magnitude,1);
        }

        public static Mesh BuildSectionMesh(string label, float[] levels, float[] widths, float[] depths)
        {
            const int sides = 10;
            if (levels == null || widths == null || depths == null || levels.Length < 2 || widths.Length != levels.Length || depths.Length != levels.Length)
                throw new ArgumentException("Operator mesh sections must have matching profiles.");
            var v=new List<Vector3>(); var uv=new List<Vector2>(); var tr=new List<int>();
            for(int y=0;y<levels.Length;y++)
                for(int s=0;s<sides;s++)
                {
                    float angle=(s+.5f)*Mathf.PI*2/sides;
                    v.Add(new Vector3(Mathf.Cos(angle)*widths[y],levels[y],Mathf.Sin(angle)*depths[y]));
                    uv.Add(new Vector2(s/(float)sides,y/(float)(levels.Length-1)));
                    if(y==0)continue;
                    int a=(y-1)*sides+s,b=(y-1)*sides+(s+1)%sides,c=y*sides+s,d=y*sides+(s+1)%sides;
                    tr.Add(a);tr.Add(c);tr.Add(d);tr.Add(a);tr.Add(d);tr.Add(b);
                }
            for(int end=0;end<2;end++)
            {
                int center=v.Count, ring=end*(levels.Length-1)*sides;
                v.Add(new Vector3(0,levels[end*(levels.Length-1)],0)); uv.Add(new Vector2(.5f,end));
                for(int s=0;s<sides;s++)
                {
                    tr.Add(center);tr.Add(ring+(end==0?s:(s+1)%sides));tr.Add(ring+(end==0?(s+1)%sides:s));
                }
            }
            var mesh=new Mesh { name=label };
            mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(tr,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            return mesh;
        }

        private Transform Sculpt(string label,Transform parent,Vector3 p,float[] levels,float[] widths,float[] depths,
            Material mat,HitboxRegion? region=null,Action<GameObject,HitboxRegion> attach=null)
        {
            var node=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            node.transform.SetParent(parent,false);node.transform.localPosition=p;
            Mesh mesh=BuildSectionMesh(label,levels,widths,depths);meshes.Add(mesh);
            node.GetComponent<MeshFilter>().sharedMesh=mesh;node.GetComponent<MeshRenderer>().sharedMaterial=mat;
            if(region.HasValue&&attach!=null)
            {
                var collider=node.AddComponent<BoxCollider>();collider.center=mesh.bounds.center;collider.size=mesh.bounds.size;
                attach(node,region.Value);
            }
            return node.transform;
        }
        private Transform Box(string label,Transform parent,Vector3 p,Vector3 size,Material mat,
            HitboxRegion? region=null,Action<GameObject,HitboxRegion> attach=null) =>
            Sculpt(label,parent,p,new[]{-size.y*.5f,-size.y*.41f,size.y*.41f,size.y*.5f},
                new[]{size.x*.40f,size.x*.52f,size.x*.52f,size.x*.40f},
                new[]{size.z*.40f,size.z*.52f,size.z*.52f,size.z*.40f},mat,region,attach);

        private Material Mat(string label,Color tint,float smooth)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
            var mat=new Material(shader){name="Mirage operator: "+label,color=tint,enableInstancing=true};
            if(mat.HasProperty("_Glossiness"))mat.SetFloat("_Glossiness",smooth);
            if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",smooth);
            materials.Add(mat);return mat;
        }
        private static Transform Node(string label,Transform parent,Vector3 p)
        {
            var t=new GameObject(label).transform;t.SetParent(parent,false);t.localPosition=p;return t;
        }
        private static Color C(byte r,byte g,byte b)=>new Color32(r,g,b,255);
        private void OnDestroy()
        {
            foreach(Mesh mesh in meshes)Release(mesh);
            foreach(Material mat in materials)Release(mat);
        }
        private static void Release(UnityEngine.Object value)
        {
            if(value==null)return;
            if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);
        }
    }
}
