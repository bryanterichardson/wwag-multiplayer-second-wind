using System;
using System.IO;
using System.Reflection;
using GGNet;
using GGUtil.Serialization;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;

static class Recovery {
    static object owner;
    static ClientConnection peer;
    static Exchange x;
    static bool installed,manual,fail,diverged;
    static Pairing pair=new Pairing();
    static JoinMismatch mismatch=new JoinMismatch();
    static bool armed {get{return pair.active;}}
    static ClientConnection partner;
    static float cooldown,displayUntil;
    static string status;
    static NetHostManager Host {get{return owner as NetHostManager;}}
    static NetClientManager Guest {get{return owner as NetClientManager;}}
    static int Frame {get{return Host!=null?Host.simulationFrame:Guest.simulationFrame;}}
    static int Session {get{return Host!=null?Host.sessionId:Guest.sessionId;}}
    static float Now {get{return Time.realtimeSinceStartup;}}
    static object Field(object obj,string name){return AccessTools.Field(obj.GetType(),name).GetValue(obj);}
    static void Note(string s){status="Second Wind | "+s;displayUntil=Now+6;Debug.Log(status);}
    static void Hook(Harmony h,Type t,string method,string before,string after){
        h.Patch(AccessTools.Method(t,method),before==null?null:new HarmonyMethod(typeof(Recovery),before),
            after==null?null:new HarmonyMethod(typeof(Recovery),after));
    }
    public static void Install(Harmony h){
        if(typeof(GameUniverse).Module.ModuleVersionId!=new Guid("b171e2cb-f9f1-46fe-855f-b79d2ab007a6"))throw new NotSupportedException("Unknown WizGun");
        Type c=typeof(NetClientManager),s=typeof(NetHostManager);
        foreach(Type t in new[]{c,s}){
            Hook(h,t,"SimulateFrame","Step",null);
            Hook(h,t,"Update","Tick",null);
            Hook(h,t,"OnDisconnected","Reset",null);
        }
        Hook(h,s,"OnClientDisconnected","Left",null);
        Hook(h,s,"OnClientLargeDataReceived","FromGuest",null);
        Hook(h,c,"OnHostLargeDataReceived","FromHost",null);
        Hook(h,c,"CheckChecksum","BeforeCheck","AfterCheck");
        StableInventory.Install(h);
        installed=true;
        Note("Automatic recovery available for compatible peers.");
    }
    static void Reset(object __instance){
        if(owner!=__instance)return;
        StableInventory.Enabled=false;owner=null;peer=default(ClientConnection);x=null;pair=new Pairing();mismatch=new JoinMismatch();manual=fail=diverged=false;cooldown=0;status=null;
    }
    static void Left(object __instance){Reset(__instance);}
    public static void Keys(){
        if(!installed || x!=null)return;
        if(Guest!=null && Input.GetKeyDown(KeyCode.F9)){
            if(!armed)Note("Waiting for a compatible host");
            else if(Now<cooldown)Note("Recovery cooling down");
            else manual=true;
        }
    }
    public static void Draw(){
        if(status!=null && (x!=null || Now<displayUntil))GUI.Box(new Rect(12,12,470,30),status);
    }
    static bool Ready(){
        if(owner==null || !GameUniverse.isValid || GameUniverse.WorldsAreResetting())return false;
        if(Host!=null)return Host.IsHostAndConnected() && Host.clients.Count==1 && (int)Host.GetSimulationState()==3 && Host.connection.GetType().Name=="SteamHostConnection";
        return Guest.IsClientAndConnected() && (int)Guest.GetSimulationState()==3 && Guest.connection.GetType().Name=="SteamClientConnection";
    }
    static int Header(object conn){
        return (int)AccessTools.Method(conn.GetType(),"GetPacketHeaderSize").Invoke(conn,new object[]{(NetQosType)0});
    }
    static void Send(byte kind, byte[] raw=null){
        object conn=Field(owner,"_connection");
        var p=new Wire{session=Session,token=x.token,kind=kind,frame=x.target<0?Frame:x.target,checksum=x.checksum,payload=raw};
        Transmit(conn,peer,p);
    }
    static void Transmit(object conn,ClientConnection recipient,Wire p){
        byte[] data=p.Pack(Header(conn));
        if(Host!=null)AccessTools.Method(conn.GetType(),"HostSendLargeDataToClient").Invoke(conn,new object[]{recipient,Wire.Channel,data,data.Length});
        else AccessTools.Method(conn.GetType(),"ClientSendLargeData").Invoke(conn,new object[]{Wire.Channel,data,data.Length});
    }
    static void End(bool ok,string message){
        if(!ok)StableInventory.Enabled=false;
        if(!ok && x!=null)try{Send(Wire.Abort);}catch(Exception e){Debug.LogWarning(e);}
        fail=!ok && Guest!=null && diverged; diverged=false;
        x=null;peer=default(ClientConnection);manual=false;cooldown=Now+15;
        Note(message);
    }
    static void Error(Exception e){Debug.LogError(e);End(false,"Recovery failed. Returning to normal mismatch handling");}
    static bool BeforeCheck(object __instance,ref bool __result, out bool __state){
        __state=owner==__instance && (x!=null || fail);
        if(__state){__result=!fail;fail=false;return false;}
        // Replay the consumed mismatch to our postfix, leaving newer checks queued.
        if(owner==__instance && mismatch.Pending){__result=false;return false;}
        return true;
    }
    static void AfterCheck(object __instance,ref bool __result,bool __state){
        if(!installed || __state || owner!=__instance || (__result && !manual))return;
        try{
            manual=false;
            if(!__result){
                bool first=!mismatch.Pending;
                int state=(int)Guest.GetSimulationState();
                bool eligible=Now>=cooldown && (state==2 || state==3) && Guest.IsClientAndConnected()
                    && Guest.connection.GetType().Name=="SteamClientConnection";
                var decision=mismatch.Decide(Now,armed,armed && Ready(),eligible);
                if(first)Debug.Log("[Second Wind] Mismatch at guest frame "+Frame+" state="+state+" paired="+armed+" offer="+(pair.id!=Guid.Empty));
                if(decision==JoinMismatch.Action.Report){
                    Note("Recovery unavailable. Reporting original mismatch");return;
                }
                if(decision==JoinMismatch.Action.Wait){
                    if(first)Note("Mismatch during join. Waiting for host confirmation");
                    __result=true;return;
                }
            }else if(!armed || Now<cooldown || !Ready())return;
            diverged=!__result; x=new Exchange(false,Guid.NewGuid(),Now);
            Send(Wire.Request);__result=true;
            Note("Requesting host snapshot at guest frame "+Frame);
        }catch(Exception e){mismatch=new JoinMismatch();Error(e);fail=false;}
    }
    static bool FromGuest(object __instance,ClientConnection client,uint largeDataId,byte[] packet,int packetSize){
        return Receive(__instance,client,largeDataId,packet,packetSize);
    }
    static bool FromHost(object __instance,uint largeDataId,byte[] data,int dataSize){
        return Receive(__instance,default(ClientConnection),largeDataId,data,dataSize);
    }
    static bool Receive(object manager,ClientConnection sender,uint id,byte[] data,int size){
        if(id!=Wire.Channel)return true;
        if(!installed || owner!=manager)return false;
        if(x==null){
            try{
                if(!Ready() || (Host!=null && (!Host.clients.Contains(sender) || sender.id!=partner.id)))return false;
                object conn=Field(owner,"_connection");
                int offset=Header(conn);
                if(size-offset==33 && data.Length>=size && data[offset+4]>=Pairing.Offer){
                    bool was=armed;
                    byte response=pair.Receive(Host!=null,data,offset,size,Session);
                    if(response!=0){
                        Transmit(conn,sender,pair.Message(response,Session));
                        if(response==Pairing.Confirm)pair.active=true;
                    }
                    if(!was && armed)Note("Automatic recovery enabled");
                    if(was && !armed){manual=false;Note("Recovery off. Waiting for one compatible peer");}
                    return false;
                }
            }catch(Exception e){Debug.LogWarning(e);return false;}
        }
        if(!armed || (x==null && (Guest!=null || Now<cooldown)))return false;
        try{
            if(!Ready() || (Host!=null && !Host.clients.Contains(sender)))return false;
            var p=Wire.Parse(data,Header(Field(owner,"_connection")),size,x==null?Guid.Empty:x.token,Host!=null,Session);
            if(p==null)return false;
            if(p.kind==Wire.Request){
                Debug.Log("[Second Wind] Received snapshot request. Guest frame "+p.frame+", host frame "+Frame);
                peer=sender;x=new Exchange(true,p.token,Now);
                x.Schedule(Frame,p.frame);Send(Wire.Plan);
                Note("Pausing at frame "+x.target);
            }else if(x!=null && x.Accept(p,Frame)){
                if(x.phase==Wire.Abort)End(false,"Other player cancelled recovery");
                else if(x.phase==Wire.Resume){
                    if(Host!=null)Send(Wire.Resume);
                    End(true,"World verified. Resuming");
                }else Note("Synchronizing frame "+x.target);
            }
        }catch(Exception e){if(x!=null)Error(e);else Debug.LogWarning(e);}
        return false;
    }
    static bool Step(object __instance){return owner!=__instance || x==null || !x.Frozen(Frame);}
    static void Tick(object __instance){
        if(!installed)return;
        try{
            if(owner!=null && owner!=__instance && !(Host!=null ? Host.IsHostAndConnected() : Guest.IsClientAndConnected()))Reset(owner);
            if(owner==null){
                var s=__instance as NetHostManager;
                if(s!=null ? s.IsHostAndConnected() : ((NetClientManager)__instance).IsClientAndConnected())owner=__instance;
            }
            if(owner!=__instance)return;
            if(Host!=null && pair.id!=Guid.Empty && (Host.clients.Count!=1 || Host.clients[0].id!=partner.id)){
                if(x!=null)End(false,"Player count changed");
                StableInventory.Enabled=false;var old=pair;pair=new Pairing();
                if(Host.clients.Contains(partner))Transmit(Field(owner,"_connection"),partner,old.Message(Pairing.Revoke,Session));
                Note("Recovery off. Requires one guest");return;
            }
            if(Host!=null && !armed && x==null && Ready()){
                var player=Host.handler as NetworkSimpleHostPlayer;
                if(player!=null && player.IsClientFullyConnected(Host.clients[0]) && pair.Probe(Now)){
                    partner=Host.clients[0];
                    Transmit(Field(owner,"_connection"),partner,pair.Message(Pairing.Offer,Session));
                }
            }
            if(x==null)return;
            if(x.phase==Wire.Request && Now>x.deadline-20){End(false,"No response from host");return;}
            if(!Ready() || x.Expired(Now,Frame)){End(false,"Sync timed out or world changed");return;}
            if(!x.Frozen(Frame))return;
            if(x.host && x.phase==Wire.Plan){
                var u=Confirmed();
                var bytes=Save(u);
                x.checksum=OrderedChecksum(u);
                x.phase=Wire.World;Send(Wire.World,bytes);
                Note("Waiting for guest verification");
            }else if(!x.host && x.phase==Wire.World){
                var u=Confirmed();
                uint before=OrderedChecksum(u);
                Debug.Log("[Second Wind] Host ordered checksum "+x.checksum+" guest "+before);
                var ring=Field(owner,"_checksums");
                if((int)AccessTools.Property(ring.GetType(),"lastIndex").GetValue(ring,null)!=x.target)throw new InvalidDataException("Frame history mismatch");
                if(before!=x.checksum){
                    var original=Save(u);
                    if(BitConverter.ToInt32(original,0)!=BitConverter.ToInt32(x.pending,0))throw new InvalidDataException("ECS type mismatch");
                    try{
                        Load(u,x.pending);
                        uint after=u.GetChecksum(false).worldChecksum;
                        Debug.Log("[Second Wind] Restored ordered checksum "+after);
                        if(after!=x.checksum)throw new InvalidDataException("Restored checksum differs");
                    }catch{
                        Load(u,original);
                        if((bool)Field(Field(owner,"_settings"),"enablePrediction"))u.StorePredictableState();
                        throw;
                    }
                }else Debug.Log("[Second Wind] Ordered checksums agree. No live reload needed.");
                if((bool)Field(Field(owner,"_settings"),"enablePrediction"))u.StorePredictableState();
                Debug.Log(JoinBoundary.Apply(owner));
                x.pending=null;x.phase=Wire.Ack;Send(Wire.Ack);
                Note("Snapshot verified. Waiting for host");
            }
        }catch(Exception e){if(x!=null)Error(e);else Debug.LogWarning(e);}
    }
    static uint OrderedChecksum(GameUniverse u){
        uint prior=u.GetChecksum(false).worldChecksum;
        StableInventory.Enabled=true;
        uint ordered=u.GetChecksum(false).worldChecksum;
        Debug.Log("[Second Wind] Frame "+Frame+" prior="+prior+" ordered="+ordered);
        return ordered;
    }
    static GameUniverse Confirmed(){
        var u=GameUniverse.instance;
        u.CompleteAllJobs();
        if((bool)Field(Field(owner,"_settings"),"enablePrediction"))u.RollbackPredictedState();
        u.CompleteAllJobs();return u;
    }
    static byte[] Save(GameUniverse u){
        var w=new MemoryWriter(Allocator.Persistent);
        try{
            u.WriteWorldState(w);
            var bytes=new byte[w.bytesWritten];
            Unity.Collections.NativeArray<byte> array=w.bytes;
            NativeArray<byte>.Copy(array,bytes,bytes.Length);
            return bytes;
        }finally{w.Dispose();}
    }
    static void Load(GameUniverse u,byte[] bytes){
        u.CompleteAllJobs();
        var buffer=new NativeList<byte>(bytes.Length,Allocator.Persistent);
        try{
            buffer.Resize(bytes.Length,NativeArrayOptions.UninitializedMemory);
            NativeArray<byte> array=buffer;
            NativeArray<byte>.Copy(bytes,array,bytes.Length);
            var r=new MemoryReader(Allocator.Persistent);
            try{
                r.SetBytes(buffer);StableInventory.PrepareLoad();u.ReadWorldState(r);u.CompleteAllJobs();
                if(r.bytesRead!=bytes.Length)throw new InvalidDataException("Incomplete world");
            }finally{r.Dispose();}
        }finally{buffer.Dispose();}
    }
}







