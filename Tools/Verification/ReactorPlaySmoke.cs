using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CS2Prototype.AI;
using CS2Prototype.Core;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;
using Unity.Pipeline.Scripting;
using UnityEditor;
using UnityEngine;

// Verification tool only: outside Assets, never compiled into the player.
public static class ReactorPlaySmoke
{
    private const string BackupKey="ReactorSmoke.CollectionBackup";
    private const string CollectionKey="Mirage.CosmeticCollection.v1";

    public static object Snapshot()
    {
        var game=UnityEngine.Object.FindFirstObjectByType<GameManager>();
        var menu=UnityEngine.Object.FindFirstObjectByType<MainMenuController>();
        return new {
            frames=Time.frameCount, playing=Application.isPlaying, pipeline=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.name??"Built-in",
            maps=game?.maps?.Where(m=>m!=null).Select(m=>m.mapId).ToArray(), activeMap=game?.ActiveMap?.mapId,
            menuVisible=menu?.mainMenuRoot?.activeInHierarchy,
            collectionInstalled=menu?.skinsTabPanel?.GetComponent<MirageCosmeticsPanel>()!=null,
            knifeModels=Enumerable.Range(0,KnifeLoadout.Count).Select(i=>KnifeLoadout.Name((KnifeModelId)i)).ToArray(),
            finishes=WeaponSkinManager.Count, bots=BotAI.ActiveBots.Count
        };
    }

    public static object OpenCase()
    {
        Require(Application.isPlaying,"Enter Play mode first.");
        if(!SessionState.GetBool(BackupKey,false))
        {
            SessionState.SetBool(BackupKey,true);
            SessionState.SetBool(BackupKey+".exists",PlayerPrefs.HasKey(CollectionKey));
            SessionState.SetString(BackupKey+".data",PlayerPrefs.GetString(CollectionKey,""));
            foreach(string key in new[]{"Mirage.KnifeModel","CS2_ActiveSkin"})
            {
                SessionState.SetBool(BackupKey+key+".exists",PlayerPrefs.HasKey(key));
                SessionState.SetInt(BackupKey+key,PlayerPrefs.GetInt(key,0));
            }
        }
        var menu=UnityEngine.Object.FindFirstObjectByType<MainMenuController>();
        Require(menu!=null&&menu.tabSkinsBtn!=null,"Collection navigation must exist.");
        menu.tabSkinsBtn.onClick.Invoke();
        int before=CosmeticCaseInventory.OpenedCount;
        var open=menu.skinsTabPanel.transform.Find("OpenFreeCase")?.GetComponent<UnityEngine.UI.Button>();
        Require(open!=null&&open.interactable,"Free case must be actionable.");
        open.onClick.Invoke();
        return new { before, after=CosmeticCaseInventory.OpenedCount,
            persisted=PlayerPrefs.HasKey(CollectionKey), reward=CosmeticCaseInventory.LastReward.ToString(), status=CaseState() };
    }

    public static object CaseState()
    {
        var menu=UnityEngine.Object.FindFirstObjectByType<MainMenuController>();
        var panel=menu?.skinsTabPanel?.GetComponent<MirageCosmeticsPanel>();
        Require(panel!=null,"Collection panel must be installed.");
        bool rolling=(bool)typeof(MirageCosmeticsPanel).GetField("rolling",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(panel);
        var text=panel.transform.Find("CaseResult")?.GetComponent<UnityEngine.UI.Text>();
        var button=panel.transform.Find("EquipCaseReward")?.GetComponent<UnityEngine.UI.Button>();
        var reel=panel.transform.Find("CaseReelViewport/AnimatedRewardReel") as RectTransform;
        return new {rolling, result=text?.text, canEquip=button?.interactable, reelX=reel?.anchoredPosition.x,
            rewardOwned=CosmeticCaseInventory.Owns(CosmeticCaseInventory.LastReward), opened=CosmeticCaseInventory.OpenedCount};
    }

    public static async Task<object> AwaitCase()
    {
        var panel=UnityEngine.Object.FindFirstObjectByType<MirageCosmeticsPanel>();
        Require(panel!=null,"Open the case first.");
        var field=typeof(MirageCosmeticsPanel).GetField("rolling",BindingFlags.NonPublic|BindingFlags.Instance);
        await Wait.Until(()=>!(bool)field.GetValue(panel),timeoutMs:30000,because:"case reveal must complete");
        return CaseState();
    }

    public static void RestoreCollection()
    {
        if(!SessionState.GetBool(BackupKey,false))return;
        if(SessionState.GetBool(BackupKey+".exists",false))PlayerPrefs.SetString(CollectionKey,SessionState.GetString(BackupKey+".data",""));
        else PlayerPrefs.DeleteKey(CollectionKey);
        foreach(string key in new[]{"Mirage.KnifeModel","CS2_ActiveSkin"})
        {
            if(SessionState.GetBool(BackupKey+key+".exists",false))PlayerPrefs.SetInt(key,SessionState.GetInt(BackupKey+key,0));
            else PlayerPrefs.DeleteKey(key);
        }
        PlayerPrefs.Save();SessionState.SetBool(BackupKey,false);
    }

    public static async Task<object> StartReactor()
    {
        var game=UnityEngine.Object.FindFirstObjectByType<GameManager>();
        var menu=UnityEngine.Object.FindFirstObjectByType<MainMenuController>();
        Require(game!=null&&menu!=null,"Game and menu must exist.");
        menu.ShowMainMenu();
        game.SelectMapById(MirageReactorMap.MapId);
        menu.startMatchBtn.onClick.Invoke();
        menu.chooseCtBtn.onClick.Invoke();
        await Wait.Until(()=>!menu.IsInMenuOrPaused&&game.CurrentRoundPhase==GameManager.LocalRoundPhase.Live,
            timeoutMs:120000,because:"reactor loading, team selection and freeze must reach live gameplay");
        return Snapshot();
    }

    public static async Task<object> ObserveBots()
    {
        var before=BotAI.ActiveBots.Where(b=>b!=null).ToDictionary(b=>b.GetInstanceID(),b=>b.transform.position);
        int initialFrame=Time.frameCount;float initialTime=Time.time;
        await Wait.Until(()=>Time.time>=initialTime+1.5f,timeoutMs:30000,because:"AI must advance during live frames");
        int moved=0;var positions=new List<object>();
        foreach(var bot in BotAI.ActiveBots)
        {
            if(bot==null||!before.TryGetValue(bot.GetInstanceID(),out var old))continue;
            float distance=Vector3.Distance(old,bot.transform.position);if(distance>.25f)moved++;
            positions.Add(new {name=bot.name,distance,rebuilt=bot.GetComponentInChildren<MirageOperatorModel>()!=null,
                x=bot.transform.position.x,y=bot.transform.position.y,z=bot.transform.position.z});
        }
        Require(moved>0,"At least one living bot must navigate.");
        return new {frames=Time.frameCount-initialFrame,moved,bots=positions};
    }

    public static object ShowBuyMenu()
    {
        var menu=UnityEngine.Object.FindFirstObjectByType<BuyMenuController>();
        Require(menu!=null,"Buy controller exists.");menu.SetOpen(true);
        return new {open=menu.IsOpen,comparison=menu.panelRoot.transform.Find("WeaponComparison")!=null,
            cards=menu.panelRoot.GetComponentsInChildren<BuyWeaponCard>(true).Length,
            width=((RectTransform)menu.panelRoot.transform).rect.width,balance=menu.balanceText?.text};
    }

    public static object EquipKnife(int id)
    {
        Require(KnifeLoadout.IsValid(id),"Knife id must be valid.");
        var buy=UnityEngine.Object.FindFirstObjectByType<BuyMenuController>();buy?.SetOpen(false);
        var weapon=UnityEngine.Object.FindFirstObjectByType<WeaponController>();
        Require(weapon!=null,"Player weapon controller exists.");
        KnifeLoadout.Select((KnifeModelId)id);weapon.GiveWeapon(WeaponId.Knife);
        var rig=weapon.weaponHolder.GetComponentsInChildren<MirageKnifeView>(true).FirstOrDefault();
        return new {name=weapon.ActiveWeaponDisplayName,articulated=rig!=null,
            parts=rig!=null?rig.GetComponentsInChildren<MeshRenderer>().Length:0,weaponId=(int)WeaponId.Knife};
    }

    public static object CharacterCamera()
    {
        var bot=BotAI.ActiveBots.FirstOrDefault(b=>b!=null&&b.GetComponentInChildren<MirageOperatorModel>()!=null);
        Require(bot!=null,"A rebuilt bot must be spawned.");
        var old=GameObject.Find("Reactor verification camera");if(old!=null)UnityEngine.Object.Destroy(old);
        var node=new GameObject("Reactor verification camera",typeof(Camera));
        var camera=node.GetComponent<Camera>();camera.enabled=false;camera.fieldOfView=38;
        camera.transform.position=bot.transform.TransformPoint(new Vector3(-1.7f,1.45f,2.7f));
        camera.transform.LookAt(bot.transform.position+Vector3.up*1.03f);
        return new {camera=node.name,character=bot.name,meshParts=bot.GetComponentsInChildren<MirageOperatorModel>()[0].GetComponentsInChildren<MeshRenderer>().Length};
    }

    private static void Require(bool condition,string message)
    {if(!condition)throw new InvalidOperationException(message);}
}
