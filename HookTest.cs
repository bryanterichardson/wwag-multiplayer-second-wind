using System;
using System.Reflection;
using System.IO;
class HookTest {
 static void Main(string[] paths){
  AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
   foreach(var p in paths){
    var f=Path.Combine(p,new AssemblyName(e.Name).Name+".dll");
    if(File.Exists(f))return Assembly.LoadFrom(f);
   }
   return null;
  };
  var plugin=Assembly.LoadFrom("SecondWind.dll");
  var h=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony",true);
  var patch=Activator.CreateInstance(h,new object[]{"test.secondwind"});
  var type=plugin.GetType("Recovery",true);
  try{type.GetMethod("Install").Invoke(null,new object[]{patch});}
  catch(Exception e){
   if(!(bool)type.GetField("installed",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null))throw;
   Console.WriteLine("Unity log unavailable: "+e.GetBaseException().Message);
  }
  int n=0;
  foreach(MethodBase m in (System.Collections.IEnumerable)h.GetMethod("GetPatchedMethods").Invoke(patch,null)){
   Console.WriteLine(m.DeclaringType.Name+"."+m.Name);n++;
  }
  if(n!=11)throw new Exception("Hook count "+n);
  Console.WriteLine("PASS offline recovery hooks");
  var title=Assembly.Load("WizGun").GetType("TitleScreenMenuUI",true);
  var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  var menu=title.GetMethod("OnEnable",flags);
  var handler=plugin.GetType("SecondWind",true).GetMethod("OnTitleScreen",BindingFlags.NonPublic|BindingFlags.Static);
  if(menu==null || handler==null || handler.GetParameters().Length!=0)
   throw new Exception("Title screen hook missing");
  Console.WriteLine("PASS title menu target and overlay callback present");
  Type id=Assembly.Load("WizGun").GetType("Inventory.InventoryId",true);
  var ctor=id.GetConstructor(new[]{typeof(int),typeof(uint)});
  var compare=id.GetMethod("CompareTo",new[]{id});
  var ids=new int[]{2053,5,4101,1,2049,300};
  var list=new System.Collections.Generic.List<object>();
  foreach(int key in ids)list.Add(ctor.Invoke(new object[]{key,uint.MaxValue}));
  Array.Sort(ids);
  for(int run=0;run<10;run++){
   list.Reverse();list.Insert(0,list[3]);list.RemoveAt(4);
   list.Sort((a,b)=>(int)compare.Invoke(a,new object[]{b}));
   for(int i=0;i<ids.Length;i++)if((int)id.GetProperty("id").GetValue(list[i],null)!=ids[i])throw new Exception("order");
  }
  Console.WriteLine("PASS game InventoryId comparison across reordered keys");
 }
}
