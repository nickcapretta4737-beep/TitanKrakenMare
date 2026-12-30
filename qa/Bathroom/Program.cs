using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using KrakenMare;

static Action Hook(string name)=>typeof(AuroraBathroom)
    .GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic).CreateDelegate<Action>();
var apply=Hook("FlushQueued");
var notify=Hook("SendResults");
void Tick()
{
    ThreadedManager.IsThread=true;
    apply();apply();notify();
    ThreadedManager.IsThread=false;
}
int checks=0;
void Check(bool ok,string message)
{
    if(!ok)throw new Exception(message);
    ++checks;
}
var first=new Rig(7);
var second=new Rig(8);
Check(first.Use()==null && second.Use()==null,"two player requests");
Check(first.Use()!=null,"one pending request per player");
apply();notify();
Check(first.Reports==0 && first.Unchanged,"wrong thread skipped");
Tick();
Check(first.Reports==0 && second.Reports==0,"no callback on worker");
var third=new Rig(9);
Check(third.Use()==null,"arrival during callback handoff");
notify();
Check(first.Success && second.Success && first.Reports==1 && second.Reports==1 && third.Unchanged,"independent completions");
Check(first.Body.GasMixture.PollutedWater.Quantity.ToDouble()==0 && first.Wearer.SanitationRatio==0,"sanitation cleared");
Check(first.In.GasMixture.Water.Quantity.ToDouble()==150 && first.Out.GasMixture.PollutedWater.Quantity.ToDouble()==175,
    "50 mol water plus body waste added to dirty");
Check(first.In.GasMixture.Gas==1 && first.Out.GasMixture.Gas==.5 &&
    first.Out.GasMixture.PollutedWater.Energy.ToDouble()==25*8+100*9+50*5 &&
    first.Body.GasMixture.Water.Quantity.ToDouble()==21,"vapour, nutrients and heat conserved");
Check(first.Use()==null,"retry after success");
Tick();notify();
Check(third.Success && !first.Success && first.In.GasMixture.Water.Quantity.ToDouble()==150,"replay cannot duplicate waste");

void Reject(string name,Action<Rig> change)
{
    var rig=new Rig(1);
    Check(rig.Use()==null,name+" queued");
    change(rig);
    var before=rig.State;
    Tick();notify();
    Check(rig.State==before && !rig.Success,name+" failed without partial transfer");
}
Reject("low water",r=>r.In.GasMixture.Water=Rig.Water(49));
Reject("at vanilla threshold",r=>r.Body.GasMixture.PollutedWater=Rig.Waste(.25*5/.018));
Reject("concurrent bathroom",r=>r.Body.GasMixture.PollutedWater=default);
Reject("dirty feed",r=>r.In.GasMixture.PollutedWater=Rig.Waste(1));
Reject("contamination",r=>r.In.GasMixture=r.In.GasMixture with {OtherLiquid=1});
Reject("wrong output",r=>r.Out.GasMixture.Water=Rig.Water(1));
Reject("too full",r=>r.Out.GasMixture.PollutedWater=Rig.Waste(735));
Reject("min gas gap",r=>r.Out.Volume=new(3.25));
Reject("pressure after compression",r=>r.Out.GasMixture=r.Out.GasMixture with {Gas=55});
Reject("already at limit",r=>r.In.PressureGassesAndLiquids=r.Clean.MaxPressure);
Reject("bad volume",r=>r.Out.Volume=new(double.NaN));
Reject("bad pressure",r=>r.Out.PressureGassesAndLiquids=double.NaN);
Reject("bad energy",r=>r.Body.GasMixture.PollutedWater=Rig.Waste(120) with {Energy=new(double.NaN)});
Reject("tank moved",r=>r.Clean.ParentSlot=null);
Reject("tank swapped",r=>r.Dirty.ParentSlot.Item=new GasCanister());
Reject("uniform stowed",r=>r.Wearer.UniformSlot.Item=null);
Reject("wrong uniform",r=>r.Uniform.PrefabName="other");
Reject("uniform being dragged",r=>r.Uniform.IsBeingDragged=true);
Reject("open tank",r=>r.Dirty.IsOpen=true);
Reject("damaged",r=>r.Clean.IsBroken=true);
Reject("gas vessel",r=>r.Dirty.CanisterContentType=Pipe.ContentType.Gas);
Reject("already busy",r=>r.Out.IsAwaitingEvent=true);
Reject("shared cells",r=>r.Clean.InternalAtmosphere=r.Out);
Reject("expired body",r=>r.Wearer.State=EntityState.Dead);
Reject("new owner",r=>r.Wearer.OwnerClientId++);
Reject("stomach swapped",r=>r.Wearer.OrganStomach=new());
Reject("destroyed",r=>r.Clean.IsBeingDestroyed=true);
Reject("disconnected",r=>r.Wearer.OrganBrain.IsOnline=false);
Reject("sleep",r=>r.Wearer.IsSleeping=true);
Reject("cursor",r=>r.Wearer.IsCursor=true);
Reject("sanitation off",r=>DifficultySetting.Current.Sanitation=false);
DifficultySetting.Current.Sanitation=true;
Reject("world changed",r=>WorldManager.CurrentWorldId="Moon");
WorldManager.CurrentWorldId="KrakenMare";
Reject("pause",r=>WorldManager.IsGamePaused=true);
WorldManager.IsGamePaused=false;
var guard=new Rig(3);
NetworkManager.IsClient=true;
Check(guard.Use()!=null,"no client requests");
NetworkManager.IsClient=false;
GameManager.RunSimulation=false;
Check(guard.Use()!=null,"no non-simulation requests");
GameManager.RunSimulation=true;
Check(AuroraBathroom.Use(guard.Wearer,guard.Dirty.ParentSlot,guard.Clean.ParentSlot,null)!=null,"no swapped ports");
Check(guard.Use()==null,"queue before reset");
AuroraBathroom.Reset();Tick();notify();
Check(guard.Unchanged && guard.Reports==0,"unload cancels stale work");
var last=new Rig(44);
last.Wearer.IsLocalPlayer=true;
last.Wearer.OrganBrain=null;
last.In.GasMixture.Water=Rig.Water(50);
last.Out.GasMixture.PollutedWater=default;
Check(last.Use()==null,"empty waste tank");
Tick();notify();
Check(last.Success && last.Out.GasMixture.PollutedWater.Quantity.ToDouble()==150 &&
    last.In.GasMixture.Water.Quantity.ToDouble()==0,"exact last flush");
for(int i=0;i<10000;i++){apply();notify();}
long before=GC.GetAllocatedBytesForCurrentThread();
for(int i=0;i<10000;i++){apply();notify();}
long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
Check(allocated==0,$"idle heap cost {allocated} B");
Console.WriteLine($"PASS {checks} Aurora sanitation checks, including roles, replays, pressure, energy, failed transfers and 10,000 idle tick pairs at {allocated} B.");

class Rig
{
    internal readonly Human Wearer=new();
    internal readonly Thing Uniform=new(){PrefabName=AuroraUniform.Id};
    internal readonly GasCanister Clean=new(),Dirty=new();
    internal Atmosphere In=>Clean.InternalAtmosphere;
    internal Atmosphere Out=>Dirty.InternalAtmosphere;
    internal Atmosphere Body=>Wearer.OrganStomach.InternalAtmosphere;
    internal int Reports;
    internal bool Success;
    private readonly (GasMixture,GasMixture,GasMixture) original;
    internal (GasMixture,GasMixture,GasMixture) State=>(In.GasMixture,Out.GasMixture,Body?.GasMixture??default);
    internal bool Unchanged=>State==original;
    internal static Mole Water(double n)=>new(Chemistry.GasType.Water,new(n),new(n*5));
    internal static Mole Waste(double n)=>new(Chemistry.GasType.PollutedWater,new(n),new(n*9));
    internal Rig(long id)
    {
        Wearer.ReferenceId=id;
        Wearer.UniformSlot=new(Wearer,Uniform);
        new Slot(Uniform,new Thing());
        new Slot(Uniform,Clean);
        new Slot(Uniform,Dirty);
        Clean.InternalAtmosphere=new(){Thing=Clean,GasMixture=new(Water(200),default,1)};
        Dirty.InternalAtmosphere=new(){Thing=Dirty,GasMixture=new(default,Waste(25) with {Energy=new(25*8)},.5)};
        Wearer.OrganStomach.InternalAtmosphere=new(){Thing=Wearer.OrganStomach,GasMixture=new(Water(21),Waste(100))};
        Wearer.UpdateSanitationRatio();
        original=State;
    }
    internal string Use()=>AuroraBathroom.Use(Wearer,Clean.ParentSlot,Dirty.ParentSlot,s=>{
        Reports++;Success=s.StartsWith("Flushed");
    });
}
