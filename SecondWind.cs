using System;
using System.Reflection;
using System.Collections;
using BepInEx;
using HarmonyLib;

[BepInPlugin("local.wwag.secondwind","Second Wind","0.2.3")]
public sealed class SecondWind : BaseUnityPlugin {
    static Harmony patch;
    void Awake() {
        try {
            var target = JoinBoundary.Target(typeof(GGNet.NetClientManager));
            patch = new Harmony("local.wwag.secondwind");
            patch.Patch(target, postfix: new HarmonyMethod(typeof(SecondWind),"AfterStart"));
            Logger.LogInfo("Second Wind ready for guest joins"); Recovery.Install(patch);
        } catch(Exception e) { Logger.LogError(e); }
    }
    void Update(){Recovery.Keys();} public void OnGUI(){Recovery.Draw();} 
    static void AfterStart(object __instance) {
        try { UnityEngine.Debug.Log("[Second Wind] " + JoinBoundary.Apply(__instance)); }
        catch(Exception e) { UnityEngine.Debug.LogError("[Second Wind] " + e); }
    }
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




