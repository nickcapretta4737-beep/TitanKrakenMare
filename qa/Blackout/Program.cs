using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;
using KrakenMare;
using B=KrakenMare.BlackoutState;

static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
var state=MissionControl.Host=new MissionState();
var b=state.Blackout;
var actor=new Human();
Human.AllHumans.Add(actor);
int t=0;
bool Click(int stage)=>Blackout.Handle(state,actor,default,180+stage,t);
void Wait(int n){for(int i=0;i<n;i++)Blackout.Tick(state,++t);}
void Reload()
{
    Check(b.ValidSnapshot(),"Invalid production record at phase "+b.Stage);
    using var bytes=new MemoryStream();
    b.Save(new BinaryWriter(bytes));
    bytes.Position=0;
    var fresh=new MissionState{StoryJob=state.StoryJob,Expedition=state.Expedition};
    fresh.Blackout.Load(new BinaryReader(bytes));
    Check(bytes.Position==bytes.Length && fresh.Blackout.ValidSnapshot(),"Save");
    using var wire=new MemoryStream();
    b.Write(new RocketBinaryWriter(wire));
    wire.Position=0;
    var remote=new B();
    remote.Read(new RocketBinaryReader(wire));
    Check(remote.ValidSnapshot() && remote.Stage==b.Stage && remote.Seconds==b.Seconds &&
        remote.Launch==b.Launch && remote.Waves==b.Waves && remote.Tower==b.Tower &&
        remote.Cleared==b.Cleared && wire.Position==wire.Length,"Wire");
    state=MissionControl.Host=fresh;b=state.Blackout;
    Check(b.Stage==remote.Stage && b.Seconds==remote.Seconds && b.Collected==remote.Collected,"Migration");
}
new B().Load(new BinaryReader(new MemoryStream()));
try{b.Load(new BinaryReader(new MemoryStream(new byte[51])));throw new Exception("Bad version accepted");}catch(InvalidDataException){}
Check(!new B{Stage=6,Tower=4,Seconds=181}.ValidSnapshot(),"Duration bound");
Check(!new B{Stage=7,Tower=4,Launch=double.NaN}.ValidSnapshot(),"Invalid epoch");
Check(!new B{Stage=8,Tower=4,Launch=7,Nest=new(float.NaN,0,0)}.ValidSnapshot(),"Invalid target");
Check(!new B{Sector=3}.ValidSnapshot(),"Sector bound");
Reload();Wait(5000);
Check(!Click(0),"Early access");
state.StoryJob=59;
Check(!Click(0),"Archive bypass");
state.Expedition.CaseSolved=true;
NetworkManager.IsClient=true;
Check(!Click(0),"Client bypass");
NetworkManager.IsClient=false;
Check(Click(0) && b.Stage==1 && !Click(0),"Start");
var a=new Device{PrefabName=Blackout.Sensor};
var d=new Device{PrefabName=Blackout.Sensor};
var silo=new Device{PrefabName=Blackout.Silo,ReferenceId=123};
Thing.Registry.Add(123,silo);
Check(Device.AllDevices.Scans==0,"Idle scan");
Device.AllDevices.AddRange([a,d,silo]);
var dish=new Beacon{PrefabName=MissionBoard.SurveyId};
ITrackable.Trackables.Add(dish);
for(int i=0;i<3;i++){
    a.Position=new(88,0,0);
    d.Position=new(99,0,0);
    Check(Click(1) && b.Stage==1,"Sensor spacing");
    d.Position=new(100.01f,0,0);
    Check(Click(1) && b.Stage==1,"Second sensor outside terminal radius");
    d.Position=new(100,0,0);
    var centre=new Device{PrefabName=Blackout.Sensor,Position=new(94,0,0)};
    Device.AllDevices.Insert(0,centre);
    Check(Click(1) && b.Stage==2,"Triangulate at 100 m with 12 m baseline");
    Device.AllDevices.Remove(centre);
    Reload();
    Wait(10);
    Check(b.Seconds==0,"Out of bounds");
    actor.Position=dish.Position=b.Nest;
    AlienDirector.Reset();
    Wait(20);
    dish.Powered=false;
    Wait(10);
    Check(b.Seconds==20,"Scan pauses");
    Reload();
    dish.Powered=true;Wait(25);
    Check(AlienDirector.Spawned==2 && b.Stage==3,"Scan and waves");
    WeatherRelay.Live=false;Click(3);
    Check(b.Stage==3,"Receiver off");
    WeatherRelay.Live=true;Click(3);
    Check(b.Stage==4,"Receiver on");
    actor.Position=default;actor.LeftHandSlot.Contents=null;
    silo.Position=new(60,0,80.01f);
    Click(4);Check(b.Stage==4,"Silo beyond 100 m rejected");
    silo.Position=new(60,0,80);
    Physics.Blocked=true;
    Click(4);Check(b.Stage==4,"Obstruction");
    Physics.Blocked=false;
    Click(4);Check(b.Stage==5 && b.Tower==123,"Clear silo at exactly 100 m");
    actor.Position=silo.Position;
    Click(5);Wait(2);
    Check(b.Stage==5 && b.Seconds==0,"Free fabrication");
    var steel=new Stackable{Quantity=10,PrefabName="ItemSteelSheets",ParentSlot=actor.LeftHandSlot};
    actor.LeftHandSlot.Contents=steel;
    Check(Click(5) && !Click(5) && steel.Quantity==6,"Single debit");
    silo.Powered=false;Wait(25);Check(b.Seconds==1,"No reserve without power");
    Reload();
    silo.Powered=true;Wait(59);
    Check(b.Stage==6 && b.Seconds==0,"Charge");
    AlienDirector.Reset();
    Click(6);Wait(30);
    actor.State=EntityState.Down;Wait(50);
    Check(b.Seconds==31,"Defender required");
    actor.State=EntityState.Alive;Reload();
    int scans=Device.AllDevices.Scans;
    Wait(149);
    Check(AlienDirector.Spawned==6 && b.Stage==7 && scans==Device.AllDevices.Scans,"Three minute defence");
    Check(Click(7) && !Click(7),"Single launch");
    Wait(10);Reload();Wait(4);
    Check(b.Stage==7,"Flight duration");
    Wait(1);Check(b.Stage==8 && b.Cleared==i+1 && Blackout.Suppress(b.Nest),"Impact");
    AlienDirector.activeWindow=4;
    Check(!Blackout.Suppress(b.Nest),"Residual wildlife");
    AlienDirector.activeWindow=5;
    actor.Position=b.Nest;
    actor.RightHandSlot.Contents=null;
    Wait(5);Reload();Wait(10);
    Check(b.Stage==9 && MissionLedger.Credits==5000*(i+1) && OnServer.Hearts==i+1 &&
        actor.RightHandSlot.Get()?.PrefabName==Blackout.Heart,"Single heart and one award");
    state.StoryJob=1;
    Check(!Click(9) && b.Stage==9 && b.Sector==i && b.ValidSnapshot(),"denied rotation preserves save");
    state.StoryJob=MissionControl.LastWatch;
    Check(Blackout.Open(state) && Click(9)==(i!=2),"Sector rotation at extraction");
}
Console.WriteLine("PASS Blackout, 3 sectors, access control, dry survey, 24 wave cues, power and crew interruption, save and network continuity, one-shot rewards and scan budget.");

