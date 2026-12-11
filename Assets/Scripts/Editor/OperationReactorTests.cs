using System;
using System.Collections.Generic;
using System.IO;
using CS2Prototype.AI;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Player;
using CS2Prototype.Weapons;
using UnityEditor;
using UnityEngine;

/// <summary>Batch-compatible regression checks; creates only temporary scene fixtures.</summary>
public static class OperationReactorTests
{
    private static int passed;

    [MenuItem("CS2 Prototype/Run Operation Reactor Tests")]
    public static void RunAll()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Execute as regressões fora de Play Mode.");
        passed=0;
        TestKnives(); TestDropTable(); TestBombRules(); TestHostHoldProof(); TestRoutes(); TestOperators(); TestReactor();
        Check(LauncherGraphicsProfiles.Read(new[]{"--mirage-profile=low-spec"},"competitive")==LauncherGraphicsProfile.LowSpec,
            "Explicit launcher profile overrides bootstrap environment");
        Check(LauncherGraphicsProfiles.Read(Array.Empty<string>(),"balanced")==LauncherGraphicsProfile.Balanced,
            "Protected bootstrap inherits a bounded graphics profile");
        Check(LauncherGraphicsProfiles.Read(new[]{"--mirage-profile=invalid"},"competitive")==LauncherGraphicsProfile.Saved,
            "Unknown graphics profile preserves saved settings");
        // The pre-existing suite writes a rank profile; preserve the real profile around that suite.
        string profile=Path.Combine(Application.persistentDataPath,"competitive_profile.json");
        byte[] saved=File.Exists(profile)?File.ReadAllBytes(profile):null;
        var random=UnityEngine.Random.state;
        try { UnityEngine.Random.InitState(9127); CompetitiveTestSuite.RunAllTests(); }
        finally
        {
            UnityEngine.Random.state=random;
            if(saved!=null)File.WriteAllBytes(profile,saved);
            else if(File.Exists(profile))File.Delete(profile);
        }
        Debug.Log($"[OperationReactorTests] {passed} PASSED, 0 FAILED; existing competitive suite also passed.");
    }

    private static void Check(bool valid,string name)
    {
        if(!valid)throw new Exception("[OperationReactorTests] FAIL: "+name);
        passed++;Debug.Log("[OperationReactorTests] PASS: "+name);
    }

    private static void TestKnives()
    {
        Check(KnifeLoadout.Count==4&&KnifeLoadout.IsValid(3)&&!KnifeLoadout.IsValid(4),"Four validated knife models");
        var definition=WeaponDatabase.GetDefinition(WeaponId.Knife);
        Check((int)WeaponId.Knife==6&&definition.isMelee&&definition.range==2.6f&&definition.baseDamage==45,
            "Knife protocol id and combat balance unchanged");
        var names=new HashSet<string>();
        for(int i=1;i<KnifeLoadout.Count;i++)
        {
            var kind=(KnifeModelId)i;
            Mesh mesh=MirageKnifeView.BuildBlade(kind,.23f,kind==KnifeModelId.Stiletto?.023f:.055f);
            try
            {
                Check(names.Add(KnifeLoadout.Name(kind)),"Distinct knife name / "+kind);
                Check(mesh.vertexCount>=100&&mesh.uv.Length==mesh.vertexCount&&mesh.bounds.size.z>.22f,"Closed UV blade geometry / "+kind);
                bool valid=true;
                foreach(int index in mesh.triangles)valid&=index>=0&&index<mesh.vertexCount;
                Check(valid&&mesh.triangles.Length%3==0,"Valid mesh indices / "+kind);
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }

    private static void TestDropTable()
    {
        var counts=new int[WeaponSkinManager.Count];
        for(int ticket=0;ticket<CosmeticCaseCatalog.TicketCount;ticket++)counts[(int)CosmeticCaseCatalog.Roll(ticket)]++;
        int sum=0;
        for(int i=0;i<CosmeticCaseCatalog.DropCount;i++)
        {
            int expected=CosmeticCaseCatalog.WeightAt(i);sum+=expected;
            Check(counts[(int)CosmeticCaseCatalog.SkinAt(i)]==expected,"Exact disclosed probability / "+CosmeticCaseCatalog.SkinAt(i));
        }
        Check(sum==10000&&WeaponSkinManager.Count==14,"Eight new finishes and a complete probability table");
        bool rejected=false;
        try{CosmeticCaseCatalog.Roll(-1);}catch(ArgumentOutOfRangeException){rejected=true;}
        Check(rejected,"Invalid case ticket rejected");
    }

    private static void TestBombRules()
    {
        Check(BombInteractionRules.InSite(new Vector3(1,5,2),new Vector3(0,5,2)),"Upper-site placement accepted");
        Check(!BombInteractionRules.InSite(new Vector3(0,0,2),new Vector3(0,5,2)),"Stacked bombsite cannot be used through the floor");
        Check(!BombInteractionRules.InSite(new Vector3(float.NaN,0,0),Vector3.zero),"Non-finite objective coordinates rejected");
        Check(BombInteractionRules.Advance(.6f,false,.1f,3.2f)==0,"Releasing use resets hold progress");
        Check(BombInteractionRules.Advance(0,true,float.NaN,3.2f)==0,"Invalid objective delta rejected");
        Check(BombInteractionRules.Advance(0,true,3.2f,3.2f)==1,"Plant completes only after its full duration");
        var root=new GameObject("Replica bomb test");
        try
        {
            var bomb=root.AddComponent<PlantedBomb>();bomb.isAuthoritative=false;
            bomb.UpdateDefuse(true,20);
            Check(!bomb.IsFinished&&bomb.DefuseProgress==0,"Replica cannot complete or award a defuse");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }

    private static void TestHostHoldProof()
    {
        var clock=new ObjectiveHoldClock();
        for(int i=0;i<=13;i++)clock.Pulse(1,true,"A",Vector3.zero,i*.25,true,true);
        Check(clock.ProgressAt(3.25)==1,"Server-clock plant proof completes");
        clock.Pulse(1,true,"A",Vector3.zero,3.3,false,true);
        Check(!clock.Active&&clock.ProgressAt(3.3)==0,"Cancel invalidates host proof");
        clock.Pulse(1,false,"A",Vector3.zero,4,true,true);
        clock.Pulse(1,false,"A",Vector3.zero,10,true,true);
        Check(clock.ProgressAt(10)==0,"Missing heartbeat cannot bank defuse time");
        clock.Pulse(1,false,"A",Vector3.right,10.1,true,true);
        Check(clock.ProgressAt(10.1)==0,"Movement restarts objective timer");
        clock.Pulse(2,false,"B",Vector3.right,10.2,true,true);
        Check(clock.Round==2&&clock.Site=="B"&&clock.ProgressAt(10.2)==0,"Round/site changes cannot reuse hold time");
        clock.Pulse(2,false,"B",Vector3.right,double.NaN,true,true);
        Check(!clock.Active,"Non-finite host timestamp rejected");
    }

    private static void TestRoutes()
    {
        var nodes=new[]{new Vector3(0,0,0),new Vector3(4,0,0),new Vector3(0,0,3),new Vector3(4,0,3)};
        var path=new List<int>();
        bool Edge(int a,int b)=>(a==0&&b==2)||(a==2&&b==3)||(a==3&&b==1);
        Check(BotNavigationGraph.FindPath(nodes,0,1,Edge,null,path)&&path.Count==4&&path[1]==2,"A* finds a multi-corner route instead of pushing into a wall");
        Check(!BotNavigationGraph.FindPath(nodes,0,1,(a,b)=>false,null,path),"Unreachable route fails without teleporting");
        Check(BotNavigationGraph.FindPath(nodes,0,0,Edge,null,path)&&path.Count==1,"Already at route goal is stable");
    }

    private static void TestOperators()
    {
        foreach(bool ct in new[]{false,true})
        {
            var root=new GameObject("Operator fixture");
            try
            {
                var model=root.AddComponent<MirageOperatorModel>();int hitboxes=0;
                model.Build(ct,(part,region)=>hitboxes++);
                Check(hitboxes>=12,"Regional operator hitboxes / "+(ct?"CT":"T"));
                var renderers=root.GetComponentsInChildren<MeshRenderer>();
                bool valid=renderers.Length>=25;
                foreach(var renderer in renderers)valid&=renderer.sharedMaterial!=null&&renderer.sharedMaterial.name.StartsWith("Mirage operator:");
                Check(valid,"Original sculpted mesh parts, no default materials / "+(ct?"CT":"T"));
                Check(root.transform.Find("Articulated upper body/Faceted head")!=null,"Articulated head / "+(ct?"CT":"T"));
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }

    private static void TestReactor()
    {
        var parent=new GameObject("Reactor fixture");parent.transform.position=new Vector3(400,0,400);
        var original=new GameObject("Original fixture map");original.transform.SetParent(parent.transform,false);
        var baseline=original.AddComponent<MapDefinition>();baseline.mapId="fixture";
        try
        {
            var maps=MirageReactorMap.Append(new[]{baseline});
            Check(maps.Length==2&&maps[1].mapId==MirageReactorMap.MapId,"Reactor appended without replacing existing maps");
            var map=maps[1];map.GetComponent<MirageReactorMap>().EnsureBuilt();map.gameObject.SetActive(true);Physics.SyncTransforms();
            Check(Mathf.Abs(map.bombSiteA.position.y-map.bombSiteB.position.y-5)<.01f,"True stacked A/B objectives on separate floors");
            Check(map.waypoints.Length>=40&&map.ctBotSpawnPoints.Length==5&&map.tBotSpawnPoints.Length==5,"Both teams and multilevel tactical routes authored");
            foreach(Transform point in new[]{map.ctSpawnPoint,map.tSpawnPoint,map.bombSiteA,map.bombSiteB})
            {
                bool floor=Physics.Raycast(point.position+Vector3.up*.3f,Vector3.down,out var hit,.65f,~0,QueryTriggerInteraction.Ignore)&&hit.normal.y>.5f;
                Check(floor,"Supported map position / "+point.name);
            }
            var graph=BotNavigationGraph.For(map.waypoints);var route=new List<Vector3>();
            Check(graph.Plan(map.ctSpawnPoint.position,map.bombSiteB.position,route,null),"CT can path from outside to lower B");
            Check(graph.Plan(map.tSpawnPoint.position,map.bombSiteA.position,route,null),"T can path from lobby to upper A");
            Check(graph.Plan(map.tSpawnPoint.position,map.bombSiteB.position,route,null),"T can path through ramp to lower B");
        }
        finally{UnityEngine.Object.DestroyImmediate(parent);}
    }
}
