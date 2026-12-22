using System;
using System.Reflection;
using System.Runtime.Serialization;
using System.IO;
class Test {
 const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static void Main(string[] paths) {
  AppDomain.CurrentDomain.AssemblyResolve += (sender,e) => {
   foreach(string p in paths) {
    string f=Path.Combine(p,new AssemblyName(e.Name).Name+".dll");
    if(File.Exists(f))return Assembly.LoadFrom(f);
   }
   return null;
  };
  Run(paths[0]);
 }
  static Assembly Offline(string path){
  var resolver=new Mono.Cecil.DefaultAssemblyResolver(); resolver.AddSearchDirectory(path); var mod=Mono.Cecil.ModuleDefinition.ReadModule(Path.Combine(path,"GGNet.dll"),new Mono.Cecil.ReaderParameters{AssemblyResolver=resolver});
  foreach(var method in mod.GetType("GGNet.NetClientManager").Methods){
   if(method.Name!="CheckChecksum")continue;
   foreach(var i in method.Body.Instructions){
    if(Convert.ToString(i.Operand)=="System.Void UnityEngine.Debug::LogError(System.Object)")
     i.Operand=mod.ImportReference(typeof(Console).GetMethod("WriteLine",new Type[]{typeof(object)}));
   }
  }
  var data=new MemoryStream();
  mod.Write(data);
  return Assembly.Load(data.ToArray());
 }
 static void Run(string path){
  var t=Offline(path).GetType("GGNet.NetClientManager",true);
  Console.WriteLine(JoinBoundary.Target(t));
  foreach(int n in new[]{-1,0,1414,1431,100000}) foreach(bool early in new[]{false,true}){
   var o=FormatterServices.GetUninitializedObject(t);
   var r=t.GetField("_checksums",F);
   var ring=Activator.CreateInstance(r.FieldType,new object[]{32});
   r.SetValue(o,ring);
   r.FieldType.GetMethod("FastForward").Invoke(ring,new object[]{n+1});
   if(n>=0 && (uint)r.FieldType.GetMethod("Get").Invoke(ring,new object[]{n})!=0)throw new Exception();
   var q=t.GetField("_checksumsFromHost",F);
   var queue=Activator.CreateInstance(q.FieldType);
   q.SetValue(o,queue);
   var last=t.GetField("_largestChecksumFrame",F);
   last.SetValue(o,-1);
   if(early){
    foreach(int frame in new[]{n-1,n,n+1,n+2}){
     if(frame<0)continue;
     var item=Activator.CreateInstance(q.FieldType.GetGenericArguments()[0]);
     item.GetType().GetField("simulatedFrame",F).SetValue(item,frame);
     q.FieldType.GetMethod("Enqueue").Invoke(queue,new[]{item});
     last.SetValue(o,frame);
    }
   }
   Console.WriteLine(JoinBoundary.Apply(o));
   if((int)last.GetValue(o)!=(early?n+2:n))throw new Exception("watermark");
   if(((System.Collections.ICollection)queue).Count!=(early?2:0))throw new Exception("queue");
   if(early){
    var item=q.FieldType.GetMethod("Peek").Invoke(queue,null);
    if((int)item.GetType().GetField("simulatedFrame",F).GetValue(item)!=n+1)throw new Exception("first");
   }
   r.FieldType.GetMethod("Add").Invoke(ring,new object[]{123u});
   if((uint)r.FieldType.GetMethod("Get").Invoke(ring,new object[]{n+1})!=123u)throw new Exception("ring");
  }
    foreach(bool fix in new[]{false,true})foreach(bool different in new[]{false,true}){
   var o=FormatterServices.GetUninitializedObject(t);
   var sim=t.GetField("_simulation",F);
   var s=FormatterServices.GetUninitializedObject(sim.FieldType);
   var state=s.GetType().GetField("_simulationState",F);
   state.SetValue(s,Enum.ToObject(state.FieldType,2));
   sim.SetValue(o,s);
   var r=t.GetField("_checksums",F);
   var ring=Activator.CreateInstance(r.FieldType,new object[]{32});
   r.SetValue(o,ring);
   r.FieldType.GetMethod("FastForward").Invoke(ring,new object[]{1415});
   var q=t.GetField("_checksumsFromHost",F);
   var queue=Activator.CreateInstance(q.FieldType);
   q.SetValue(o,queue);
   foreach(int frame in new[]{1414,1415}){
    var item=Activator.CreateInstance(q.FieldType.GetGenericArguments()[0]);
    item.GetType().GetField("simulatedFrame",F).SetValue(item,frame);
    item.GetType().GetField("checksum",F).SetValue(item,123u);
    q.FieldType.GetMethod("Enqueue").Invoke(queue,new[]{item});
   }
   t.GetField("_largestChecksumFrame",F).SetValue(o,1415);
   if(fix)JoinBoundary.Apply(o);
   r.FieldType.GetMethod("Add").Invoke(ring,new object[]{different?456u:123u});
   bool pass=(bool)t.GetMethod("CheckChecksum",F).Invoke(o,null);
   Console.WriteLine("plugin={0} different={1} accepted={2}",fix,different,pass);
   if(pass!=(fix&&!different))throw new Exception("comparison");
  }
  Console.WriteLine("PASS");
 }
}


