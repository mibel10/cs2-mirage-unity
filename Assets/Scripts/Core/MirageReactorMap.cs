using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>Original nuclear-facility arena: stacked sites, outside, ramp, secret stairs and Heaven.</summary>
    public sealed class MirageReactorMap : MonoBehaviour
    {
        public const string MapId = "reactor";
        public const float UpperFloor = 5f;
        private MapDefinition map;
        private Transform geometry;
        private readonly List<Material> materials = new List<Material>(8);
        private Material concrete, ceramic, blue, steel, amber, teal, red;

        public static MapDefinition[] Append(MapDefinition[] original)
        {
            if (original == null || original.Length == 0) return original;
            foreach (MapDefinition item in original) if (item != null && item.mapId == MapId) return original;
            var result = new MapDefinition[original.Length + 1];
            Array.Copy(original, result, original.Length);
            var root = new GameObject("REATOR / instalação nuclear");
            root.SetActive(false);
            root.transform.SetParent(original[0].transform.parent, false);
            var builder = root.AddComponent<MirageReactorMap>();
            builder.map = root.AddComponent<MapDefinition>();
            var def = builder.map;
            def.mapId = MapId; def.displayName = "REATOR";
            def.subtitle = "Instalação nuclear · A superior / B inferior · Exterior · Rampa · Secreto · Heaven";
            def.radarBounds = new Rect(-34, -38, 68, 76);
            def.radarDeckHeight = UpperFloor;
            def.menuCamCenter = new Vector3(0, 5, 0); def.menuCamRadius = 48; def.menuCamHeight = 24;
            def.sunEuler = new Vector3(43, -32, 0); def.sunIntensity = 1.17f;
            def.sunColor = C(255,237,207); def.skyColor = C(110,154,190);
            def.ambientSky = C(146,177,197); def.ambientEquator = C(124,139,143); def.ambientGround = C(66,68,64);
            def.fogColor = C(159,185,197); def.fogDensity = .0028f;
            result[original.Length] = def;
            return result;
        }

        public void EnsureBuilt()
        {
            if (geometry != null) return;
            if (map == null) map = GetComponent<MapDefinition>();
            geometry = Marker("Original reactor geometry", Vector3.zero, transform);
            concrete = Mat("Concrete", C(87,101,108));
            ceramic = Mat("Institutional cladding", C(199,211,211));
            blue = Mat("Cobalt siding", C(45,93,126));
            steel = Mat("Structural graphite", C(39,55,66));
            amber = Mat("Safety amber", C(237,173,60), .12f);
            teal = Mat("Wayfinding teal", C(99,214,192), .24f);
            red = Mat("Reactor red", C(163,65,53));

            Box("Lower foundation", new Vector3(0,-.5f,0), new Vector3(68,1,76), concrete);
            // Real holes in the upper floor. A full plane here would seal the lower routes.
            for (int x=-30;x<=30;x+=4)
                for (int z=-34;z<=34;z+=4)
                {
                    bool ramp = x >= -26 && x <= -18 && z >= 2 && z <= 22;
                    bool secret = x >= 18 && x <= 26 && z >= -18 && z <= 2;
                    bool vent = x == -10 && z >= -2 && z <= 10;
                    if (!ramp && !secret && !vent)
                        Box("Upper deck slab", new Vector3(x,4.8f,z), new Vector3(4,.4f,4), concrete);
                }
            for (int side=-1;side<=1;side+=2)
            {
                Box("Facility boundary",new Vector3(side*33,5.7f,0),new Vector3(1,12,76),blue);
                Box("Facility boundary",new Vector3(0,5.7f,side*37),new Vector3(66,12,1),steel);
            }

            // Lower B hall, with two opposing decontamination entrances.
            for(int side=-1;side<=1;side+=2)
            {
                Box("Lower north/south shielding",new Vector3(0,2.25f,side*14),new Vector3(29,4.5f,.7f),ceramic);
                for(int end=-1;end<=1;end+=2)
                    Box("Lower side shielding",new Vector3(side*14.5f,2.25f,end*9),new Vector3(.7f,4.5f,10),blue);
                Box("Lower conduit",new Vector3(side*13.8f,3.7f,0),new Vector3(.18f,.18f,26),teal,false);
            }
            BuildStair("RAMP / lower access",new Vector3(-22,0,2),new Vector3(-22,5,24),6,concrete);
            BuildStair("SECRET / lower access",new Vector3(22,0,2),new Vector3(22,5,-20),6,concrete);
            // Rails flank both stairs; never run across a doorway or a landing.
            Rail(-26,2,24); Rail(-18,2,24); Rail(18,-20,2); Rail(26,-20,2);
            Sign("RAMPA  /  B ↓",new Vector3(-22,7.2f,25),180,amber);
            Sign("SECRETO  /  B ↓",new Vector3(22,7.2f,-22),0,teal);
            Sign("DESCONTAMINAÇÃO  → B",new Vector3(-16,2.8f,0),90,teal,.08f);

            // Main A hall. Open door bays preserve three separate approaches.
            for(int side=-1;side<=1;side+=2)
            {
                Box("Hall north wing",new Vector3(side*10,8.3f,14.5f),new Vector3(9,6.6f,.7f),ceramic);
                if(side<0)Box("Hall south wing",new Vector3(-10,8.3f,-14.5f),new Vector3(9,6.6f,.7f),ceramic);
                else
                {
                    Box("Heaven door west jamb",new Vector3(6.5f,8.3f,-14.5f),new Vector3(2,6.6f,.7f),ceramic);
                    Box("Heaven door east jamb",new Vector3(13,8.3f,-14.5f),new Vector3(3,6.6f,.7f),ceramic);
                }
                Box("Door transom",new Vector3(0,10.3f,side*14.5f),new Vector3(11,2.6f,.7f),blue);
                Box("Side cladding",new Vector3(side*14.5f,8.3f,5.5f),new Vector3(.7f,6.6f,18),ceramic);
                Box("Side cladding",new Vector3(side*14.5f,8.3f,-12.5f),new Vector3(.7f,6.6f,4),blue);
                Box("Mini entrance lintel",new Vector3(side*14.5f,10,-7),new Vector3(.7f,3.2f,7),blue);
                for(int z=-12;z<=12;z+=6)
                    Box("Steel upright",new Vector3(side*14.1f,8.3f,z),new Vector3(.24f,6.6f,.24f),steel,false);
            }
            // Roof has a broad skylight; beams and the crane provide a readable industrial silhouette.
            Box("West roof",new Vector3(-10,11.8f,0),new Vector3(10,.35f,30),blue);
            Box("East roof",new Vector3(10,11.8f,0),new Vector3(10,.35f,30),blue);
            for(int z=-12;z<=12;z+=6)
                Box("Skylight crossbeam",new Vector3(0,11.6f,z),new Vector3(29,.30f,.24f),steel,false);
            Box("Overhead crane",new Vector3(0,10.8f,2),new Vector3(28,.65f,.65f),amber,false);
            Box("Crane carriage",new Vector3(4,10.2f,2),new Vector3(1.3f,.6f,1.1f),steel,false);
            Box("Crane cable",new Vector3(4,9.2f,2),new Vector3(.04f,1.6f,.04f),steel,false);

            // Heaven uses walkable stairs, not teleports or an unreachable floating platform.
            BuildStair("HEAVEN / gallery access",new Vector3(10,5,-24),new Vector3(10,8.5f,-12),3,steel);
            Box("Heaven catwalk",new Vector3(10,8.35f,0),new Vector3(3,.3f,24),steel);
            for(int z=-10;z<=10;z+=4)
            {
                Box("Gallery rail post",new Vector3(8.55f,9,z),new Vector3(.08f,1.1f,.08f),amber);
                Box("Gallery handrail",new Vector3(8.55f,9.5f,z),new Vector3(.09f,.09f,4),amber);
            }
            Sign("HEAVEN",new Vector3(12,9.8f,-11),180,teal,.10f);

            // A crouch-height maintenance vent links the decks. Bots use the full-height stairs.
            BuildStair("VENT / maintenance",new Vector3(-10,0,-4),new Vector3(-10,5,12),2.5f,steel);
            for(int i=0;i<16;i++)
            {
                float z=-3.5f+i, y=(z+4)/16*5;
                Box("Vent roof",new Vector3(-10,y+1.55f,z),new Vector3(2.5f,.12f,1.04f),steel);
                Box("Vent west wall",new Vector3(-11.3f,y+.72f,z),new Vector3(.12f,1.55f,1.04f),blue);
                Box("Vent east wall",new Vector3(-8.7f,y+.72f,z),new Vector3(.12f,1.55f,1.04f),blue);
            }
            Sign("VENTILAÇÃO / AGACHE",new Vector3(-10,6.9f,13),180,amber,.07f);

            // Lobby/hut, outside cover and original silo/pipe landmarks.
            Box("Lobby west wall",new Vector3(-7,6.6f,22),new Vector3(.5f,3.2f,10),blue);
            Box("Lobby east wall",new Vector3(7,6.6f,22),new Vector3(.5f,3.2f,10),ceramic);
            Box("Lobby roof",new Vector3(0,8.3f,22),new Vector3(14.5f,.25f,10),blue);
            Box("Hut side",new Vector3(-3,6.3f,10),new Vector3(.35f,2.6f,5),amber);
            Box("Hut roof",new Vector3(-.5f,7.7f,10),new Vector3(5.3f,.25f,5.2f),amber);
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=0;i<3;i++)
                    Crate("Exterior cargo",new Vector3(side*(17+i%2*11),5,side*(18+i*6)),new Vector3(3,2.2f,3.3f),i%2==0?blue:steel);
                Cylinder("Outside cooling silo",new Vector3(side*28,9.5f,-side*28),new Vector3(5,4.5f,5),ceramic);
                Cylinder("Silo crown",new Vector3(side*28,14.1f,-side*28),new Vector3(5.2f,.10f,5.2f),blue,false);
            }
            for(int deck=0;deck<2;deck++)
            {
                float y=deck*UpperFloor;
                for(int side=-1;side<=1;side+=2)
                {
                    Cylinder("Reactor target vessel",new Vector3(side*2.6f,y+1.6f,-1),new Vector3(2.5f,1.6f,2.5f),red);
                    Cylinder("Target vessel band",new Vector3(side*2.6f,y+2.65f,-1),new Vector3(2.58f,.08f,2.58f),ceramic,false);
                    Box("Safety stripe",new Vector3(side*2.6f,y+1.3f,.29f),new Vector3(2.1f,.25f,.04f),amber,false);
                }
                for(int side=-1;side<=1;side+=2)
                    Box("Site boundary",new Vector3(side*4.7f,y+.012f,2),new Vector3(.10f,.024f,8),deck==0?teal:amber,false);
            }
            Crate("Upper site cover",new Vector3(5,5,5),new Vector3(2.5f,1.5f,2.3f),steel);
            Crate("Lower site cover",new Vector3(-5,0,-5),new Vector3(2.7f,1.7f,2.1f),blue);
            Sign("A / REATOR SUPERIOR",new Vector3(0,8,-13.95f),0,amber,.16f);
            Sign("B / REATOR INFERIOR",new Vector3(0,2.8f,-13.55f),0,teal,.16f);
            Sign("REATOR / COMPLEXO 07",new Vector3(0,10.2f,14.95f),180,ceramic,.18f);
            Lamp(new Vector3(0,3.8f,4),C(139,213,216));
            Lamp(new Vector3(0,3.8f,-8),C(238,192,128));
            Lamp(new Vector3(-8,8.5f,5),C(243,215,172));

            map.ctSpawnPoint=Marker("CT spawn",new Vector3(22,5.1f,-30),geometry);
            map.tSpawnPoint=Marker("T spawn",new Vector3(-18,5.1f,30),geometry,180);
            map.ctBotSpawnPoints=Spawns("CT",new Vector3(20,5.1f,-31),0);
            map.tBotSpawnPoints=Spawns("T",new Vector3(-18,5.1f,32),180);
            map.bombSiteA=Marker("A upper objective",new Vector3(0,5.06f,2),geometry);
            map.bombSiteB=Marker("B lower objective",new Vector3(0,.06f,2),geometry);
            BuildRoutes();
            Physics.SyncTransforms();
        }

        private void BuildRoutes()
        {
            var points=new List<Vector3> {
                new Vector3(22,5.1f,-30),new Vector3(13,5.1f,-27),new Vector3(0,5.1f,-25),new Vector3(-15,5.1f,-26),
                new Vector3(-29,5.1f,-19),new Vector3(-29,5.1f,0),new Vector3(-29,5.1f,26),new Vector3(-18,5.1f,30),
                new Vector3(-3,5.1f,29),new Vector3(0,5.1f,22),new Vector3(2,5.1f,13),new Vector3(2,5.1f,7),
                new Vector3(6,5.1f,0),new Vector3(0,5.1f,-7),new Vector3(15.5f,5.1f,-7),new Vector3(29,5.1f,-10),
                new Vector3(29,5.1f,12),new Vector3(29,5.1f,30),new Vector3(-22,5.1f,25),
                new Vector3(-22,.1f,1),new Vector3(-14,.1f,0),new Vector3(-7,.1f,2),new Vector3(0,.1f,2),
                new Vector3(8,.1f,2),new Vector3(14,.1f,0),new Vector3(22,.1f,3),new Vector3(22,5.1f,-22),
                new Vector3(10,5.1f,-25),new Vector3(10,8.6f,-11),new Vector3(10,8.6f,0),new Vector3(10,8.6f,9)
            };
            for(int i=1;i<5;i++)
            {
                float f=i/5f;
                points.Add(Vector3.Lerp(new Vector3(-22,.1f,2),new Vector3(-22,5.1f,24),f));
                points.Add(Vector3.Lerp(new Vector3(22,.1f,2),new Vector3(22,5.1f,-20),f));
                points.Add(Vector3.Lerp(new Vector3(10,5.1f,-24),new Vector3(10,8.6f,-12),f));
            }
            map.waypoints=new Transform[points.Count+2];
            for(int i=0;i<points.Count;i++)map.waypoints[i]=Marker("Tactical route "+i,points[i],geometry);
            map.waypoints[points.Count]=map.bombSiteA;map.waypoints[points.Count+1]=map.bombSiteB;
        }

        private void BuildStair(string label,Vector3 bottom,Vector3 top,float width,Material mat)
        {
            const int count=24;
            Vector3 direction=top-bottom;
            float run=new Vector2(direction.x,direction.z).magnitude;
            for(int i=0;i<count;i++)
            {
                float f=(i+.5f)/count;
                Vector3 p=Vector3.Lerp(bottom,top,f);
                float surface=Mathf.Lerp(bottom.y,top.y,(i+1f)/count);
                p.y=(surface+bottom.y)*.5f;
                var step=Box(label+" step "+i,p,new Vector3(width,Mathf.Max(.07f,surface-bottom.y),run/count+.035f),mat);
                step.localRotation=Quaternion.Euler(0,Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,0);
            }
        }
        private void Rail(float x,float z1,float z2)
        {
            Box("Stair safety parapet",new Vector3(x,5.5f,(z1+z2)*.5f),new Vector3(.18f,1,Mathf.Abs(z2-z1)),amber);
        }
        private Transform[] Spawns(string team,Vector3 center,float yaw)
        {
            var result=new Transform[5];
            for(int i=0;i<5;i++)result[i]=Marker(team+" start "+i,center+Vector3.right*(i-2)*1.7f,geometry,yaw);
            return result;
        }
        private Transform Box(string label,Vector3 p,Vector3 size,Material mat,bool collide=true)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=label;g.transform.SetParent(geometry,false);
            g.transform.localPosition=p;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=mat;
            if(!collide){var c=g.GetComponent<Collider>();c.enabled=false;Remove(c);}
            return g.transform;
        }
        private void Cylinder(string label,Vector3 p,Vector3 size,Material mat,bool collide=true)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cylinder);g.name=label;g.transform.SetParent(geometry,false);
            g.transform.localPosition=p;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=mat;
            var c=g.GetComponent<Collider>();c.enabled=false;Remove(c);
            if(collide)g.AddComponent<BoxCollider>(); // No scaled capsule dome around the vessel.
        }
        private void Crate(string label,Vector3 feet,Vector3 size,Material mat)
        {
            Box(label,feet+Vector3.up*size.y*.5f,size,mat);
            for(int side=-1;side<=1;side+=2)
                Box("Cargo band",feet+new Vector3(side*size.x*.32f,size.y*.5f,0),new Vector3(.07f,size.y+.03f,size.z+.03f),amber,false);
        }
        private void Sign(string text,Vector3 p,float yaw,Material mat,float size=.12f)
        {
            var node=Marker("Callout / "+text,p,geometry,yaw);
            var label=node.gameObject.AddComponent<TextMesh>();label.text=text;label.characterSize=size;label.fontSize=48;
            label.fontStyle=FontStyle.Bold;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;label.color=mat.color;
        }
        private void Lamp(Vector3 p,Color tint)
        {
            var node=Marker("Industrial light",p,geometry);
            var light=node.gameObject.AddComponent<Light>();light.type=LightType.Point;light.color=tint;
            light.intensity=1.6f;light.range=17;light.shadows=LightShadows.None;
            Box("Light fixture",p,new Vector3(1.2f,.08f,.32f),teal,false);
        }
        private Material Mat(string label,Color tint,float glow=0)
        {
            var mat=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")) {
                name="Reactor / "+label,color=tint,enableInstancing=true
            };
            if(mat.HasProperty("_Glossiness"))mat.SetFloat("_Glossiness",.26f);
            if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",.26f);
            if(glow>0&&mat.HasProperty("_EmissionColor")){mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",tint*glow);}
            materials.Add(mat);return mat;
        }
        private static Transform Marker(string label,Vector3 p,Transform parent,float yaw=0)
        {
            var t=new GameObject(label).transform;t.SetParent(parent,false);t.localPosition=p;t.localRotation=Quaternion.Euler(0,yaw,0);return t;
        }
        private static Color C(byte r,byte g,byte b)=>new Color32(r,g,b,255);
        private static void Remove(UnityEngine.Object value)
        {
            if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);
        }
        private void OnDestroy()
        {
            foreach(Material mat in materials)
                if(mat!=null){if(Application.isPlaying)Destroy(mat);else DestroyImmediate(mat);}
        }
    }
}
