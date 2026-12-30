using System;
using System.Collections.Generic;

record struct Vector3(float X,float Y,float Z)
{
    public float sqrMagnitude => X*X+Y*Y+Z*Z;
    public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
}
class Thing
{
    public string PrefabName;
    public static implicit operator bool(Thing t)=>t!=null;
    public class DelayedActionInstance { public DelayedActionInstance Fail(string reason)=>this; }
}
class Structure:Thing {}
class Item:Thing {public List<Slot> Slots=new();}
record Slot(Item Item) { public Item Get()=>Item; }
record Attack(Item Item) {public Item OtherHandOccupant()=>Item;}
static class Titan {public static bool IsWorld(string id)=>id is "KrakenMare" or "KrakenMareDeep";}
static class WorldManager {public static string CurrentWorldId="KrakenMare";}
static class GridController {public static object World=new();}
class Device:Structure
{
    public static Devices AllDevices=new();
    public long ReferenceId=1;
    public int Error;
    public bool IsCursor, IsBeingDestroyed, IsBroken;
    public bool IsStructureCompleted=true, OnOff=true, Powered=true;
    public object PowerCableNetwork=new(),GridController=global::GridController.World;
    public Vector3 Position=new(3,0,4);
}
class Devices: List<Device> { public Devices Active()=>this; }
static partial class Check
{
    static void Main()
    {
        int n=0;
        void Expect(bool result,string name)
        {
            if (!result) throw new Exception(name);
            n++;
        }
        Expect(KitId=="ItemKrakenLabKit" && BenchId=="StructureKrakenLab" && Watts==250f,"lab hardware");
        Expect(Analyzer=="AppliancePlantGeneticAnalyzer","native analyzer");
        var all=Device.AllDevices;
        var lab=new Device{PrefabName=BenchId};
        all.Add(new Device{PrefabName=Analyzer});
        all.Add(new Device{PrefabName="StructureCentrifuge"});
        Expect(!IsReady(default,5),"no generic replacement");
        all.Add(lab);
        Expect(IsReady(default,5),"powered lab right on boundary");
        lab.Position=new(100,0,0);
        Expect(IsReady(default,100),"100 m lab placement");
        lab.Position=new(100.01f,0,0);
        Expect(!IsReady(default,100),"outside 100 m");
        lab.Position=new(3,0,4);
        Expect(!IsReady(default,4.99f),"range");
        Expect(!IsReady(default,-6),"invalid range");
        Expect(!IsReady(default,float.PositiveInfinity),"infinite range");
        Expect(!IsReady(new(float.NaN,0,0),5),"invalid position");
        WorldManager.CurrentWorldId="Mars"; Expect(!IsReady(default,5),"other world");
        WorldManager.CurrentWorldId="KrakenMareDeep"; Expect(IsReady(default,5),"deep");
        foreach(Action<Device> alter in new Action<Device>[] {
            x=>x.Powered=false,x=>x.OnOff=false,x=>x.IsBroken=true,x=>x.IsStructureCompleted=false,x=>x.Error=1,
            x=>x.IsBeingDestroyed=true,x=>x.IsCursor=true,x=>x.PowerCableNetwork=null,
            x=>x.ReferenceId=0,x=>x.GridController=new object(),x=>x.Position=new(0,6,0)})
        {
            all[^1]=new Device{PrefabName=BenchId};
            alter(all[^1]);
            Expect(!IsReady(default,5),"invalid lab "+n);
        }
        all.Add(lab); Expect(IsReady(default,5),"second bench in range");
        var analyzer=new Item{PrefabName=Analyzer};
        analyzer.Slots.Add(new Slot(null));
        var action=new Thing.DelayedActionInstance();
        Thing.DelayedActionInstance result=null;
        bool Allowed(Structure s)=>CheckAnalyzer(s,action,new Attack(analyzer),analyzer,ref result);
        Expect(Allowed(lab),"empty appliance");
        analyzer.Slots.Add(new Slot(new Item{PrefabName="ItemPlantSampler"}));
        Expect(!Allowed(lab) && result==action,"preserve sampler inside analyzer");
        Expect(Allowed(new Structure()),"unrelated construction unaffected");
        Console.WriteLine($"PASS Lab recipe, construction and {n} readiness and analyzer assertions");
    }
}
