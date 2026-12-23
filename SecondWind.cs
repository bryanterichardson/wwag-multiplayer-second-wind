using System;
using System.Reflection;
using System.Collections;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

[BepInPlugin("local.wwag.secondwind","Second Wind",SecondWind.Version)]
public sealed class SecondWind : BaseUnityPlugin {
    public const string Version = "0.2.4";
    static bool enabledAtStartup;
    static Harmony patch;
    void Awake() {
        try {
            var target = JoinBoundary.Target(typeof(GGNet.NetClientManager));
            patch = new Harmony("local.wwag.secondwind");
            patch.Patch(AccessTools.Method(typeof(TitleScreenMenuUI),"OnEnable"),
                postfix: new HarmonyMethod(typeof(SecondWind),"OnTitleScreen"));
            patch.Patch(target, postfix: new HarmonyMethod(typeof(SecondWind),"AfterStart"));
            Recovery.Install(patch);
            enabledAtStartup = true;
            Logger.LogInfo("Second Wind v" + Version + " | Enabled");
        } catch(Exception e) { Logger.LogError(e); }
    }
    // The BepInEx object can disappear during boot. Create the overlay from
    // the real menu lifecycle and let its own persistent object drive updates.
    static StatusOverlay overlay;
    static void OnTitleScreen(){
        try {
            if(overlay==null || !overlay.Alive)overlay=new StatusOverlay(enabledAtStartup);
            Debug.Log("[Second Wind] Title screen overlay initialized");
        } catch(Exception e){Debug.LogError(e);}
    }
    static void AfterStart(object __instance) {
        try { UnityEngine.Debug.Log("[Second Wind] " + JoinBoundary.Apply(__instance)); }
        catch(Exception e) { UnityEngine.Debug.LogError("[Second Wind] " + e); }
    }
}

// A separate screen-space canvas stays above the menu through scene changes.
// No raycaster or selectable controls, so the overlay cannot consume input.
public sealed class SecondWindDisplay : MonoBehaviour {
    internal StatusOverlay overlay;
    void Update(){
        Recovery.Keys();
        if(overlay!=null)overlay.Refresh(Recovery.CurrentNotice);
    }
}

sealed class StatusOverlay {
    readonly GameObject root;
    readonly Text badge,notice;
    readonly bool started;
    public StatusOverlay(bool success){
        started=success;
        root=new GameObject("Second Wind Status",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        UnityEngine.Object.DontDestroyOnLoad(root);
        var canvas=root.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=32000;
        var scaler=root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1920,1080);
        scaler.matchWidthOrHeight=1;
        var font=Resources.GetBuiltinResource<Font>("Arial.ttf");
        badge=Panel("Plugin",true,success?310:390,font,success);
        badge.text=success?"Second Wind v"+SecondWind.Version+" | Enabled":"Second Wind | Startup failed - see log";
        notice=Panel("Recovery",false,680,font,true);
        notice.transform.parent.gameObject.SetActive(false);
        root.AddComponent<SecondWindDisplay>().overlay=this;
    }
    Text Panel(string name,bool right,float width,Font font,bool success){
        var panel=new GameObject(name,typeof(RectTransform),typeof(Image));
        var rect=panel.GetComponent<RectTransform>();
        rect.SetParent(root.transform,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(right?1:0,1);
        rect.anchoredPosition=new Vector2(right?-16:16,-12);
        rect.sizeDelta=new Vector2(width,40);
        var bg=panel.GetComponent<Image>();
        bg.color=new Color(0.03f,0.05f,0.09f,0.96f);
        bg.raycastTarget=false;
        var text=new GameObject("Label",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
        var label=text.rectTransform;
        label.SetParent(rect,false);
        label.anchorMin=Vector2.zero;
        label.anchorMax=Vector2.one;
        label.offsetMin=new Vector2(8,0);
        label.offsetMax=new Vector2(-8,0);
        text.font=font;
        text.fontStyle=FontStyle.Bold;
        text.fontSize=19;
        text.resizeTextForBestFit=true;
        text.resizeTextMinSize=13;
        text.resizeTextMaxSize=19;
        text.alignment=TextAnchor.MiddleCenter;
        text.color=success?new Color(0.4f,1f,0.8f):new Color(1f,0.56f,0.4f);
        text.raycastTarget=false;
        return text;
    }
    public void Refresh(string message){
        if(!root)return;
        var title=badge.transform.parent.gameObject;
        bool visible=!started || !SimUtil.worldRunning;
        if(title.activeSelf!=visible)title.SetActive(visible);
        var alert=notice.transform.parent.gameObject;
        if(message!=null && notice.text!=message)notice.text=message;
        if(alert.activeSelf!=(message!=null))alert.SetActive(message!=null);
    }
    public bool Alive {get{return root!=null;}}
}

public static class JoinBoundary {
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static MethodInfo Target(Type t) {
        if(t.Module.ModuleVersionId != new Guid("988e4caf-6580-4d1c-961f-4e128721f0bb"))
            throw new NotSupportedException("Unknown GGNet build. Second Wind disabled.");
        var method = t.GetMethod("GGNet.INetworkMessageHandler<GGNet.StartClientMsg>.HandleMessage",Flags);
        if(method == null) throw new MissingMethodException();
        return method;
    }
    // Immediately after StartClientMsg the ring's last index is the loaded snapshot.
    // Only SimulateFrame writes checksums, starting at the NEXT index.
    public static string Apply(object client) {
        var t = client.GetType();
        var ring = t.GetField("_checksums",Flags).GetValue(client);
        int frame = (int)ring.GetType().GetProperty("lastIndex",Flags).GetValue(ring,null);
        if(frame < 0) return "No snapshot history";
        var largest = t.GetField("_largestChecksumFrame",Flags);
        var queue = (ICollection)t.GetField("_checksumsFromHost",Flags).GetValue(client);
        var q = queue.GetType();
        var peek = q.GetMethod("Peek");
        var pop = q.GetMethod("Dequeue");
        var index = peek.ReturnType.GetField("simulatedFrame",Flags);
        int removed = 0;
        // OnHostPacketReceived enqueues strictly increasing frame numbers.
        while(queue.Count > 0 && (int)index.GetValue(peek.Invoke(queue,null)) <= frame) {
            pop.Invoke(queue,null);
            removed++;
        }
        if((int)largest.GetValue(client) < frame) largest.SetValue(client,frame);
        return "Snapshot " + frame + ", discarded " + removed + " queued entries. Validate from " + (frame+1);
    }
}
