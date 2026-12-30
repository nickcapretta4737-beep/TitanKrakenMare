using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Networking;
using Assets.Scripts.Serialization;
using LaunchPadBooster.Networking;
using UnityEngine;
using KrakenMare;
using Map=KrakenMare.ChartSurvey;

static void Check(bool success,string reason){if(!success)throw new Exception(reason);}
for(int n=0;n<=2;n++){
    Research.Ranks[24]=n;
    Check(Map.Radius==40+10*n,"chart radius at rank "+n);
}
Research.Ranks[24]=0;
static void Step(bool paused=false){Time.unscaledTime+=.25f;Map.Tick(paused);}
Map.Register();
var me=new Human{IsLocalPlayer=true,Position=new(-2048,20,-2048)};
var crew=new Human{Position=new(2047,20,2047)};
var absent=new Human{Position=new(0,50,0),OrganBrain=new(false)};
Human.AllHumans.AddRange([me,crew,absent]);
Step(true);
Check(Map.Total==0,"paused discovery");
Step();
Check(Map.Revealed(0,0) && Map.Revealed(255,255),"crew at world corners");
Check(!Map.Revealed(0,255) && !Map.Revealed(255,0) && !Map.Revealed(-1,0) &&
    !Map.Revealed(256,0) && !Map.Revealed(128,128),"bounds and offline player");
int rev=Map.Revision;
me.Position=new(0,2000,0);
crew.Position=new(200,20,200);
crew.ParentSlot=new Slot(new LanderCapsule{IsDescending=true});
Step();
Check(rev==Map.Revision,"capsule and orbit");
me.Position=new(8,20,8);
Step();
for(int x=123;x<=133;x++)for(int z=123;z<=133;z++)
    Check(Map.Revealed(x,z)==((x-128)*(x-128)+(z-128)*(z-128)<=6),"40 m circle");
var first=new Client(19);
NetworkBase.Clients.Add(first);
new ChartJoin{Session=127,Seed=WorldManager.Seed}.Copy().Process(first.Id);
Step();
Check(first.Messages.Count==1 && first.Messages[0].Total==Map.Total,"initial transfer");
rev=Map.Revision;
for(int i=0;i<200;i++)Step();
Check(rev==Map.Revision && first.Messages.Count==1,"idle traffic");
Map.UnlockDeep();Step();
Check(first.Messages.Count==2 && first.Messages[1].Upgrade && first.Messages[1].Count==0,"flag-only update");
for(int i=1;i<63;i++){
    me.Position=new(500,32,-2048+64*i);
    Step();
}
Check(first.Messages[^1].Count<10,"delta only");
var second=new Client(20);
NetworkBase.Clients.Add(second);
new ChartJoin{Session=456,Seed=WorldManager.Seed}.Copy().Process(second.Id);
Step();
Check(second.Messages.Count>1 && second.Messages.All(m=>m.Upgrade && m.Session==456),"late join snapshots");
int total=Map.Total;
var saved=new XmlSaveLoad.WorldData();
var occupied=LightningRodPersistence.Encode("TITAN-FAUNA-13/a");
saved.Things.AddRange([new HumanSaveData{LogicStack=occupied},new ThingSaveData{PrefabName="StructureFrame"}]);
Map.SaveTest(saved);
Check(saved.Things[0].LogicStack==occupied && saved.Things[1].LogicStack!=null,"empty carrier");
Human.AllHumans.Clear();
Map.FreshTest();Step();
Check(!Map.DeepUnlocked && Map.Total==0,"same-seed fresh world");
Map.LoadTest(saved);Map.Reset();Step();
Check(Map.DeepUnlocked && Map.Total==total && Map.Revealed(255,255),"save restores crew and upgrade");
WorldManager.Seed++;
Map.LoadTest(saved);Step();
Check(!Map.DeepUnlocked && Map.Total==0,"seed mismatch");
WorldManager.Seed--;
WorldManager.CurrentWorldId=Titan.Deep;
Map.LoadTest(saved);Step();
Check(!Map.DeepUnlocked && Map.Total==0,"planet mismatch");
WorldManager.CurrentWorldId="Standard";
Map.LoadTest(saved);Step();
OrbitalSimulation.System=new();
Step();
Check(!Map.DeepUnlocked && Map.Total==0,"world switch");
NetworkManager.NetworkRole=NetworkRole.Client;
GameManager.RunSimulation=false;
Human.AllHumans.Add(me);
Step();Map.UnlockDeep();Step();
Check(!Map.DeepUnlocked && Map.Total==0 && Wire.Request!=null,"client cannot grant or reveal");
var test=second.Messages[0].Copy();
test.Process(NetworkManager.Host);
test.Session=Wire.Request.Session;
test.Process(13);
test.Seed++;test.Process(NetworkManager.Host);test.Seed--;
test.Deep=true;test.Process(NetworkManager.Host);test.Deep=false;
test.Index[0]=1024;test.Process(NetworkManager.Host);
Step();
Check(!Map.DeepUnlocked && Map.Total==0,"sender, session, seed, planet and range");
foreach(var msg in second.Messages.AsEnumerable().Reverse().Skip(1)){
    msg.Session=Wire.Request.Session;
    msg.Process(NetworkManager.Host);
    msg.Process(NetworkManager.Host);
}
Step();
long session=Wire.Request.Session;
Wire.Request=null;
for(int i=0;i<14;i++){
    second.Messages[0].Process(NetworkManager.Host);
    Step();
}
Check(Wire.Request?.Session==session && Map.Total<total,"missing chunk repair request");
foreach(var msg in second.Messages){
    msg.Session=session;
    msg.Process(NetworkManager.Host);
}
Step();
Check(Map.DeepUnlocked && Map.Total==total && Map.Revealed(0,0),"out-of-order union");
Wire.Request=null;
for(int i=0;i<25;i++)Step();
Check(Wire.Request==null,"no repeated client traffic");
Console.WriteLine($"PASS chart, {total} cells, team discovery, idle suppression, saves, upgrades, late joins and packet validation.");
