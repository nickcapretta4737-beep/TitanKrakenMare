using System.Reflection;
using static KrakenMare.ExpeditionState;

int tests=0;
void Assert(bool result,string message){
    if(!result)throw new Exception(message);
    ++tests;
}
var s=MissionControl.State;
var e=s.Expedition;
var h=new Human();
Human.AllHumans.Add(h);
var left=h.LeftHandSlot;
var right=h.RightHandSlot;
void Act(int action)=>Expeditions.Act(s,h,default,action);
bool Poll()=>Expeditions.Poll(s);
void Move(int n,float dx=0){
    var p=SitesPlan.Locations[n];
    h.CenterPosition=new Vector3(p.X+dx,p.Deck+Titan.Rise+1,p.Z);
}
Item Gear(string id)=>new(){PrefabName=id};
Stackable Stack(int n)=>new(){PrefabName=AlienRules.Organics,Quantity=n};
var tablet=Gear("ItemTablet");
left.Put(tablet);
Move(0);
Assert(!Poll() && right.IsEmpty(),"search opt-in");
NetworkManager.IsClient=true;
Act(160);
Assert(!e.Search,"clients cannot start server action");
NetworkManager.IsClient=false;
GameManager.RunSimulation=false;
Act(160);
Assert(!e.Search,"no simulation");
GameManager.RunSimulation=true;
s.StoryJob=0;
Act(160);
Assert(!e.Search,"story not started");
s.StoryJob=6;
Act(160);
Assert(e.Search && e.Files==0,"archive opened");
NetworkManager.IsClient=true;
Assert(!Poll(),"client cannot issue chips");
NetworkManager.IsClient=false;
Move(0,14.1f);
Assert(!Poll(),"outside site");
Move(0);
right.IsLocked=true;
Assert(!Poll(),"locked second hand");
right.IsLocked=false;
right.Put(Gear("Tool"));
Assert(!Poll(),"occupied second hand");
right.Put(null);
left.Put(Gear("WrongTablet"));
Assert(!Poll(),"wrong tablet");
left.Put(tablet);
h.IsSleeping=true;
Assert(!Poll(),"sleeping");
h.IsSleeping=false;
h.State=EntityState.Unconscious;
Assert(!Poll(),"downed");
h.State=EntityState.Alive;
tablet.IsBeingDragged=true;
Assert(!Poll(),"in transfer");
tablet.IsBeingDragged=false;
Prefab.Available=false;
Assert(!Poll(),"missing chip prefab");
Prefab.Available=true;
OnServer.Mode=OnServer.Result.Failed;
Assert(!Poll(),"chip creation failure");
foreach(var failure in new[]{OnServer.Result.Loose,OnServer.Result.WrongOccupant,OnServer.Result.WrongParent}){
    OnServer.Mode=failure;
    int before=OnServer.Calls;
    Assert(!Poll() && OnServer.Calls==before+1 && OnServer.Last.IsBeingDestroyed,"unassigned disk cancelled");
    right.Put(null);
}
OnServer.Mode=OnServer.Result.Success;
Assert(Poll() && right.Get()?.PrefabName==Expeditions.Chips[0],"first chip");
var original=right.Get();
right.Put(null);
Titan.SurfaceTime=80;
Assert(!Poll(),"missing chip respects cooldown");
var carrier=new Human {IsLocalPlayer=false};
carrier.LeftHandSlot.Put(original);
Titan.SurfaceTime=93;
Assert(!Poll(),"another player has chip");
carrier.LeftHandSlot.Put(null);
Titan.SurfaceTime=190;
Assert(Poll() && right.Get()?.PrefabName==Expeditions.Chips[0],"lost disk replacement");
right.IsLocked=true;
Act(160);
Assert(e.Files==0,"locked chip");
right.IsLocked=false;
for(int i=0;i<3;i++){
    var target=i==1?left:right;
    if(i>0){
        left.Put(null);
        right.Put(null);
        (i==1?right:left).Put(tablet);
        Move(i);
        Assert(Poll() && target.Get()?.PrefabName==Expeditions.Chips[i],"chip issued to free hand");
    }
    Act(160);
    Assert(e.ReadFile(i) && e.Files==(1<<(i+1))-1,"file uploaded");
    Act(160);
    Assert(e.Files==(1<<(i+1))-1,"idempotent upload");
    target.Put(null);
    Titan.SurfaceTime+=100;
    Assert(!Poll(),"no chip reissue for completed site");
}
e.LabPlaced=true;
h.Underwater=true;
Assert(Poll() && e.LabVisited && right.IsEmpty(),"first lab visit");
Titan.SurfaceTime+=89;
Assert(!Poll(),"recorder delay");
Titan.SurfaceTime+=2;
Assert(Poll() && right.Get()?.PrefabName==Abyss.Core,"recorder backup");
Act(160);
Assert(e.CaseSolved && !Poll() && e.ValidSnapshot(),"four files solve the case");
right.Put(null);
var lab=new Device{PrefabName="StructureKrakenLab"};
var input=Stack(50);
left.Put(input);
Act(161);
Assert(!e.Knows(0) && input.Quantity==50,"no bench");
Device.AllDevices.Add(new Centrifuge());
Device.AllDevices.Add(new CombustionCentrifuge());
Reject("centrifuges do not qualify");
Device.AllDevices.Add(lab);
void Reject(string label){
    Act(161);
    Assert(e.Research==0 && input.Quantity==50,label);
}
lab.Position=new(100.01f,0,0);
Reject("outside 100m");
lab.Position=new(100,0,0);
lab.Powered=false;
Reject("unpowered");
lab.Powered=true;
lab.OnOff=false;
Reject("off");
lab.OnOff=true;
lab.IsBroken=true;
Reject("broken");
lab.IsBroken=false;
lab.Error=1;
Reject("error");
lab.Error=0;
lab.IsStructureCompleted=false;
Reject("unfinished");
lab.IsStructureCompleted=true;
lab.GridController=new object();
Reject("away ship grid");
lab.GridController=GridController.World;
input.IsCursor=true;
Reject("cursor sample");
input.IsCursor=false;
input.IsBeingDestroyed=true;
Reject("pending removal");
input.IsBeingDestroyed=false;
input.ParentSlot=right;
Reject("incorrect parent");
input.ParentSlot=left;
input.PrefabName="WrongItem";
Reject("wrong material");
input.PrefabName=AlienRules.Organics;
foreach(int code in new[]{int.MinValue,-1,159,168,int.MaxValue,161+Tissue,161+Queen,167}){
    Act(code);
    Assert(e.Research==0 && input.Quantity==50 && right.IsEmpty(),"bad action or missing prerequisite");
}
var Costs=Studies.Select(study=>study.Cost).ToArray();
Assert(Costs.Take(6).SequenceEqual(new[]{5,12,6,18,15,30}),"fixed study costs");
for(int study=0;study<6;study++){
    if(study==Queen){
        right.Put(Gear(Blackout.Heart));
        e.Files=7;
        Act(161+study);
        Assert(!e.Knows(Queen),"heart alone cannot unlock");
        e.Files=15;
    }
    int cost=Costs[study];
    input=Stack(cost-1);
    left.Put(input);
    Act(161+study);
    Assert(!e.Knows(study) && input.Quantity==cost-1,"insufficient tissue");
    input.Quantity=cost+1;
    Act(161+study);
    Assert(Expeditions.Knows(study) && input.Quantity==1 && e.ValidSnapshot(),"upgrade paid");
    input.Quantity=cost;
    Act(161+study);
    Assert(input.Quantity==cost && !input.IsBeingDestroyed,"repeat prevented");
}
Assert(e.Research==63 && right.Get()?.PrefabName==Blackout.Heart,"research complete, heart retained");
Act(167);
Assert(input.Quantity==30,"no free hand for lamp");
right.Put(null);
right.IsLocked=true;
Act(167);
Assert(input.Quantity==30,"locked hand for lamp");
right.IsLocked=false;
Prefab.Available=false;
Act(167);
Assert(input.Quantity==30,"missing lamp");
Prefab.Available=true;
OnServer.Mode=OnServer.Result.Failed;
Act(167);
Assert(input.Quantity==30,"lamp creation failed");
foreach(var failure in new[]{OnServer.Result.Loose,OnServer.Result.WrongOccupant,OnServer.Result.WrongParent}){
    OnServer.Mode=failure;
    int before=OnServer.Calls;
    Act(167);
    Assert(input.Quantity==30 && OnServer.Calls==before+1 && OnServer.Last.IsBeingDestroyed,"unassigned lamp cancelled");
    right.Put(null);
}
OnServer.Mode=OnServer.Result.Success;
input.Fault=true;
try{Act(167);throw new Exception("expected failed write");}catch(IOException){}
Assert(right.IsEmpty() && input.Quantity==30,"lamp rolled back");
input.Fault=false;
Act(167);
Assert(input.Quantity==29 && right.Get()?.PrefabName==Expeditions.Lamp,"biolight from one tissue");
left.Put(null);
right.Put(Stack(1));
Act(167);
Assert(right.IsEmpty() && left.Get()?.PrefabName==Expeditions.Lamp,"last tissue consumed from right hand");
var patch=typeof(Expeditions).GetMethod("LightTime",BindingFlags.Static|BindingFlags.NonPublic)!;
var stick=new StackableLight{PrefabName=Expeditions.Lamp};
patch.Invoke(null,new object[]{stick});
Assert(stick.ActualLifetime==900,"biolight burn time");
stick.PrefabName="ordinary";
stick.ActualLifetime=120;
patch.Invoke(null,new object[]{stick});
Assert(stick.ActualLifetime==120,"ordinary lights untouched");
using var save=new MemoryStream();
using var writer=new BinaryWriter(save);
e.Save(writer);
writer.Flush();
var restored=new ExpeditionState();
save.Position=0;
restored.Load(new BinaryReader(save));
Assert(restored.Files==15 && restored.Research==63 && restored.Search && restored.LabVisited,"save roundtrip");
using var packet=new MemoryStream();
using var send=new RocketBinaryWriter(packet);
e.Write(send);
send.Flush();
packet.Position=0;
var remote=new ExpeditionState();
remote.Read(new RocketBinaryReader(packet));
Assert(remote.Files==15 && remote.Research==63 && remote.Notice==e.Notice && remote.ValidSnapshot(),"wire roundtrip");
remote.Notice=new string('x',151);
Assert(!remote.ValidSnapshot(),"notice length cap");
remote.Notice="";
remote.LabX=-2049;
Assert(!remote.ValidSnapshot(),"lab bounds");
remote.LabX=0;
foreach(var edit in new (int Index,byte Value)[]{(0,42),(1,32),(2,128),(5,64),(6,255)}){
    byte[] broken=save.ToArray();
    broken[edit.Index]=edit.Value;
    bool rejected=false;
    using var bad=new BinaryReader(new MemoryStream(broken));
    try{restored.Load(bad);}catch(InvalidDataException){rejected=true;}
    Assert(rejected && restored.Files==15 && restored.Research==63,"damaged save rejected atomically");
}
var fresh=new MissionState();
h.Underwater=false;
left.Put(Stack(Costs[Physiology]));
Expeditions.Act(fresh,h,default,161);
Assert(fresh.Expedition.Knows(Physiology) && left.IsEmpty(),"study consumes exact stack");
for(int files=-1;files<=16;files++)
for(int research=-1;research<=64;research++){
    remote.Files=files;
    remote.Research=research;
    bool valid=files>=0 && files<16 && research>=0 && research<=64 &&
        ((research&8)==0 || (research&1)!=0) && ((research&32)==0 || files==15);
    Assert(remote.ValidSnapshot()==valid,"research validation");
}
using var old=new BinaryReader(new MemoryStream(new byte[]{1,15,63,7,8,0,0,0,9,0,0,0}));
restored.Load(old);
Assert(restored.Research==63 && restored.LabX==8 && restored.LabZ==9 && restored.LabVisited,"legacy v1 save");
e.Research=0;
for(int i=6;i<30;i++){
    var study=Studies[i];
    int action=194+i, before=e.Research;
    var sample=study.Item is "ItemWheat" or "ItemPotato" or "ItemSoybean"
        ? new Plant{StackedGeneCollections=Enumerable.Range(1,study.Cost+2).ToList()} : new Stackable();
    sample.Quantity=study.Cost+2;
    left.Put(sample);
    sample.PrefabName=AlienRules.Organics;
    Act(action);
    Assert(!e.Knows(i) && sample.Quantity==study.Cost+2,"wrong sample "+i);
    sample.PrefabName=study.Item;
    if(study.Parent>=0){
        e.Research&=~(1<<study.Parent);
        Act(action);
        Assert(!e.Knows(i) && sample.Quantity==study.Cost+2,"locked "+i);
        e.Research=before;
    }
    sample.Fault=true;
    try{Act(action);throw new Exception("expected failed write");}catch(IOException){}
    Assert(e.Research==before && (sample is not Plant p || p.StackedGeneCollections.Count==study.Cost+2),"rollback "+i);
    sample.Fault=false;
    sample.Partial=true;
    try{Act(action);throw new Exception("expected incomplete write");}catch(InvalidOperationException){}
    Assert(e.Research==before && sample.Quantity==study.Cost+2,"reject partial debit "+i);
    Act(action);Act(action);
    Assert(e.ValidSnapshot() && e.Knows(i) && sample.Quantity==2,"one debit "+i);
    if(sample is Plant crop)Assert(crop.StackedGeneCollections.SequenceEqual(new[]{1,2}),"kept original genes");
}
Assert(e.Research==(1<<30)-64,"all 24 new skills without xenobiology");
Console.WriteLine($"{tests} archive checks passed.");
