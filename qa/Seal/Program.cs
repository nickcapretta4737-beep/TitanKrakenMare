using System.Runtime.CompilerServices;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Cysharp.Threading.Tasks;
using KrakenMare;
using Mono.Cecil;

static void Check(bool result,string description)
{
    if(!result)throw new InvalidOperationException(description);
}

using(var game=ModuleDefinition.ReadModule(typeof(AtmosphericItem).Assembly.Location)){
    static bool Calls(TypeDefinition type,string method,string called)=>
        type.Methods.Where(m=>m.Name==method && m.HasBody).Any(m=>m.Body.Instructions.Any(
            i=>i.Operand is MethodReference reference && reference.Name==called));
    var air=game.GetType(typeof(AtmosphericItem).FullName);
    foreach(var type in new[]{typeof(Suit),typeof(SuitBase)}){
        var clothing=game.GetType(type.FullName);
        Check(Calls(clothing,"SetWearableVisibility","EnableLeak") && Calls(clothing,"EnableLeak","WaitForEntity"),
            "Native leak effect entry points changed for "+type.Name);
    }
    foreach(string method in new[]{"DeserializeSave","DeserializeOnJoin","ProcessUpdate"})
        Check(Calls(air,method,"set_LeakRatio"),"Native leak path changed in "+method);
    var human=game.GetType(typeof(Human).FullName);
    Check(Calls(human,"OnNetworkCollision","set_LeakRatio") &&
        Calls(human,"OnNetworkCollision","Damage"),"Native collision wear changed");
    var registry=game.GetType("Referencable");
    foreach(string method in new[]{"RegisterNew","RegisterAs"})
        Check(Calls(registry,method,"OnAssignedReference"),"Native registration changed in "+method);
    Console.WriteLine("PASS installed collision, leak, save, network and spawn call sites");
}

// Use the game's actual damage channels, leak setter and network flags.
// No scene, renderer, Unity GameObject or live save is required.
NetworkManager.NetworkRole=NetworkRole.Server;
static AtmosphericItem Make(string id,float brute=0,float burn=0,float leak=0)
{
    var type=id.Contains("Helmet") ? typeof(GasMask) : typeof(AdvancedSuit);
    var item=(AtmosphericItem)RuntimeHelpers.GetUninitializedObject(type);
    item.PrefabName=id;
    item.DamageState=new ThingDamageState(null,200);
    item.DamageState.Damage(ChangeDamageType.Set,brute,DamageUpdateType.Brute);
    item.DamageState.Damage(ChangeDamageType.Set,burn,DamageUpdateType.Burn);
    item.LeakRatio=leak;
    item.NetworkUpdateFlags=0;
    item.DamageState.UpdateType=DamageUpdateType.None;
    return item;
}
static void ApplyLeak(AtmosphericItem item,float value)
{
    if(ArmouredSeal.PreventPuncture(item,ref value))item.LeakRatio=value;
}
foreach(string name in new[]{ExpeditionGear.Suit,ExpeditionGear.Helmet}){
    var part=Make(name,60,30);
    foreach(float ratio in new[]{.04f,.1f,.5f,1f})ApplyLeak(part,ratio);
    Check(!part.IsLeaking && part.NetworkUpdateFlags==0 && part.DamageState.Total==90,"blocked fresh puncture "+name);
    part.LeakRatio=.55f;
    part.NetworkUpdateFlags=0;
    ApplyLeak(part,.6f);
    Check(!part.IsLeaking && part.DamageState.Total==90 && (part.NetworkUpdateFlags&4096)!=0,"previous puncture "+name);
}
foreach(string name in new[]{"ItemHardSuit","ItemHardsuitHelmet"}){
    var normal=Make(name,60);
    ApplyLeak(normal,.35f);
    Check(normal.IsLeaking && normal.LeakRatio==.35f,"normal puncture "+name);
    ApplyLeak(normal,0);
    Check(!normal.IsLeaking,"normal patch "+name);
    ArmouredSeal.Repair(normal,.05f);
    Check(normal.DamageState.Total==60,"unexpected repair "+name);
}
Console.WriteLine("PASS independent suit and helmet immunity, existing leaks and ordinary gear");

var starts=SuitLeakEffects.Targets().ToArray();
var stops=DetachSuitLeaks.Targets().ToArray();
Check(starts.Length==2 && starts.All(m=>m!=null && m.GetParameters().Single().ParameterType==typeof(int))
    && stops.Length==4 && stops.All(m=>m!=null),"suit effect patch targets");
Check(SuitLeakEffects.Available(null,0)==null && SuitLeakEffects.Available(new(),0)==null &&
    SuitLeakEffects.Available(new(){null},0)==null,"missing emitters");
var begin=typeof(SuitLeakEffects).GetMethod("Begin",System.Reflection.BindingFlags.Static |
    System.Reflection.BindingFlags.NonPublic)!.CreateDelegate<StartLeak>();
var loose=Make("ItemHardSuit",60,0,.55f);
foreach(string world in new[]{"KrakenMare","KrakenMareDeep","Mars"}){
    KrakenMare.WorldManager.CurrentWorldId=world;
    Check(begin(loose,0,out var state)==(world=="Mars") && state==null,"unworn suit in "+world);
    Check(loose.LeakRatio==.55f,"effects changed real seal");
}
KrakenMare.WorldManager.CurrentWorldId="KrakenMareDeep";
Console.WriteLine("PASS unworn suit without a parent on both Titan maps, native behaviour elsewhere");
foreach(bool transferred in new[]{false,true}){
    var worn=Make("ItemHardSuit",60,0,.55f);
    using var source=new CancellationTokenSource();
    using var next=new CancellationTokenSource();
    var task=new UniTaskCompletionSource();
    var fx=new LeakReference{TaskCancel=source,LeakTask=task.Task};
    var shared=new List<LeakReference>{fx};
    worn.LeakReferences=shared;
    Check(SuitLeakEffects.Available(shared,0)==null && SuitLeakEffects.Available(shared,-1)==null &&
        SuitLeakEffects.Available(shared,1)==null,"duplicate or invalid effect");
    SuitLeakEffects.Remember(worn,fx);
    if(transferred)fx.TaskCancel=next;
    DetachSuitLeaks.Detach(worn);
    Check(source.IsCancellationRequested && !next.IsCancellationRequested,"cancel only the outgoing suit's effect");
    Check(worn.LeakReferences.Count==0 && shared.Count==1 && worn.LeakRatio==.55f && worn.DamageState.Total==60,
        "preserve shared emitters, real gas loss and wear");
    Check((SuitLeakEffects.Available(shared,0)==fx)==!transferred,"reusable after cancellation");
    Check(!SuitLeakEffects.Stop(worn),"duplicate cleanup");
}
Console.WriteLine("PASS suit effect targets, missing slots, cancellation, re-equipping and shared emitters");

var helmet=Make(ExpeditionGear.Helmet,6,24,.75f);
ArmouredSeal.Repair(helmet,.05f);
Check(helmet.DamageState.Total==20 && helmet.LeakRatio==0f,"mixed channels shared daily budget and immediate seal");
Check(helmet.DamageState.UpdateType==(DamageUpdateType.Brute|DamageUpdateType.Burn) &&
    (helmet.NetworkUpdateFlags&4096)!=0,"repair replication");
ArmouredSeal.Repair(helmet,.30f);
Check(helmet.DamageState.Total==0 && !helmet.IsLeaking,"cap at full integrity");
var broken=Make(ExpeditionGear.Suit,200);
ArmouredSeal.Repair(broken,.05f);
Check(broken.DamageState.Total==190,"damaged surviving item");
Console.WriteLine("PASS mixed wear, complete helmet seal repair, full cap and network flags");

foreach(int day in new[]{600,1200,2400}){
    double last=double.NaN;
    double Repair(double now)=>ArmouredSeal.RepairFraction(ref last,now,day);
    Check(Repair(10*day)==0 && Repair(10*day)==0,"load or pause granted free repair");
    double fraction=0;
    for(int i=1;i<=day;i++)fraction+=Repair(10*day+i);
    Check(Math.Abs(fraction-.05)<.00001,"daily rate");
    Check(Math.Abs(Repair(14*day)-.15)<.00001,"multi-day skip");
    Check(Repair(10*day)==0 && Repair(10*day)==0,"rewind");
    Check(Repair(50*day)==1,"long interval cap");
}
Console.WriteLine("PASS variable day length, pause, save load, time skip, rewind and cap");

delegate bool StartLeak(AtmosphericItem item,int index,out LeakReference state);

namespace KrakenMare
{
    internal static class WorldManager {
        internal static string CurrentWorldId;
        internal static void ClearWorld(){}
    }
    internal static class GameManager {
        internal static bool IsBatchMode=>false;
        internal static bool RunSimulation=>true;
    }
    internal static class Titan {
        internal static bool IsWorld(string id)=>id is "KrakenMare" or "KrakenMareDeep";
    }
    internal static class ExpeditionGear {
        internal const string Suit="ItemKrakenArmouredHardsuit";
        internal const string Helmet="ItemKrakenArmouredHelmet";
    }
}
