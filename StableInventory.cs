using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Inventory;
using Inventory.Internal;
using GGUtil.Hash;
using GGUtil.Containers;
using GGECS;

static class StableInventory {
    public static bool Enabled;
    static Type system=typeof(GameUniverse).Assembly.GetType("Inventory.Internal.InventoryDatabaseSystemInternal",true);
    static Type job=system.GetNestedType("InventoryChecksumJob",BindingFlags.NonPublic|BindingFlags.Public);
    static FieldInfo map=job.GetField("cellMap"), items=job.GetField("fromStaticItemComp"),
        counts=job.GetField("fromItemCountComp"), output=job.GetField("result");
    public static void Install(Harmony h){
        if(map==null || items==null || counts==null || output==null)throw new MissingFieldException();
        h.Patch(AccessTools.Method(system,"ScheduleChecksum"),transpiler:new HarmonyMethod(typeof(StableInventory),"ReplaceSchedule"));
    }
    static IEnumerable<CodeInstruction> ReplaceSchedule(IEnumerable<CodeInstruction> code){
        int found=0;
        foreach(var op in code){
            var m=op.operand as MethodInfo;
            if(m!=null && m.DeclaringType==typeof(IJobExtensions) && m.Name=="Schedule" &&
               m.IsGenericMethod && m.GetGenericArguments()[0]==job){
                op.operand=AccessTools.Method(typeof(StableInventory),"Dispatch").MakeGenericMethod(job);
                found++;
            }
            yield return op;
        }
        if(found!=1)throw new InvalidOperationException("Inventory schedule changed");
    }
    // Use the game's dependency tracking. Only substitute the worker at a paired barrier.
    static JobHandle Dispatch<T>(T original,JobHandle deps) where T:struct,IJob {
        if(!Enabled)return original.Schedule(deps);
        object boxed=original;
        var worker=new OrderedInventoryJob{
            entries=(NativeHashMap<InventoryId,InventoryDatabaseEntry>)map.GetValue(boxed),
            types=(ComponentFromEntity<StaticItemComp>)items.GetValue(boxed),
            stacks=(ComponentFromEntity<ItemCountComp>)counts.GetValue(boxed),
            result=(NativeItem<uint>)output.GetValue(boxed)
        };
        return worker.Schedule(deps);
    }
    // The game's reader adds entries to an expected-empty map. Retain the map
    // itself so existing references remain valid during in-place reload.
    public static void PrepareLoad(){
        var source=AccessTools.Field(system,"_cellMap");
        foreach(var w in GameUniverse.worlds){
            if(!w.isSerializable)throw new InvalidOperationException("World resetting");
            foreach(var sys in w.world.GetSystems<object>()){
                if(!system.IsInstanceOfType(sys))continue;
                var db=(NativeHashMap<InventoryId,InventoryDatabaseEntry>)source.GetValue(sys);
                var values=db.GetValueArray(Allocator.Temp);
                try{
                    db.Clear();
                    for(int i=0;i<values.Length;i++){var entry=values[i];entry.Dispose();}
                }finally{values.Dispose();}
            }
        }
    }
}

public struct OrderedInventoryJob:IJob {
    public NativeHashMap<InventoryId,InventoryDatabaseEntry> entries;
    [ReadOnly] public ComponentFromEntity<StaticItemComp> types;
    [ReadOnly] public ComponentFromEntity<ItemCountComp> stacks;
    [NativeDisableContainerSafetyRestriction] public NativeItem<uint> result;
    public void Execute(){
        var keys=entries.GetKeyArray(Allocator.Temp);
        var values=new NativeList<uint>(keys.Length*10,Allocator.Temp);
        try{
            keys.Sort();
            for(int i=0;i<keys.Length;i++){
                var key=keys[i];
                if(key.worldId!=uint.MaxValue)continue;
                var row=entries[key];
                var cells=row.GetInventoryCellIds();
                for(int j=0;j<cells.Length;j++){
                    var item=row.GetCell(cells[j].cellIndex).item;
                    StaticItemComp type;
                    ItemCountComp count;
                    uint value=0;
                    if(item!=ItemEntity.invalid && types.IsEntityValid(item.entity) &&
                       types.TryGetComponent(item.entity,out type) && stacks.TryGetComponent(item.entity,out count))
                        value=GGHash.Combine(type.itemHandle.handle.id,(uint)count.count);
                    values.Add(ref value);
                }
            }
            result.SetValue(GGHash.CalculateChecksum<uint>(values));
        }finally{values.Dispose();keys.Dispose();}
    }
}

