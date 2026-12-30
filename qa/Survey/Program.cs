using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Networking;
using KrakenMare;

int count=0;
void Check(bool pass,string label) {
    if(!pass)throw new Exception(label);
    count++;
}
var site=new FieldSurvey("Mast",73,35,14,20);
MissionControl.Jobs[9]=("Beacon Point",100,site);
MissionControl.Jobs[360]=("Repeat",100,site);
var state=MissionControl.Host=new MissionState{Job=9,Stage=1};
var b=new Beacon{ReferenceId=12,PrefabName="beacon",Position=new(73,.584f,35)};
ITrackable.Trackables.Add(b);
void Step(int n=1){
    while(n-->0) {Titan.SurfaceTime++;site.Tick(state,-1);}
}
Step();
Check(!state.Recording && state.Scanner==0,"placement alone");
b.OnOff=true;
Check(!FieldSurvey.Grounded(b,1),"submerged");
b.Velocity=Vector3.forward;
Check(!FieldSurvey.Grounded(b,-1),"moving");
b.Velocity=default;
b.up=Vector3.right;
Check(!FieldSurvey.Grounded(b,-1),"tipped");
b.up=Vector3.up;
Physics.miss=true;
Check(FieldSurvey.Grounded(b,-1),"no collider");
Physics.miss=false;
Check(site.InRange(new(14,0))&&!site.InRange(new(14.01f,0)),"site boundary");
Step(4);
Check(state.Recording&&state.Scanned==3&&state.Waves==0,"day one");
b.Powered=false;Step(5);
Check(!state.Recording&&state.Scanned==3,"pause");
b.Powered=true;Step();
Check(state.Scanned==4,"resume");
var b2=new Beacon{ReferenceId=2,PrefabName="beacon",Position=b.Position,OnOff=true};
ITrackable.Trackables.Add(b2);
Step();
Check(state.Scanned==5 && state.Scanner==12,"second dish cannot steal active scan");
int revision=state.Serial;
b.OnOff=false;
Step();
Check(state.Scanned==0 && state.Scanner==2 && state.Serial>revision,"replacement announced");
Physics.blocked=true;
Step(22);
Check(state.Scanned==20 && !state.Recording && state.Chip==0 && state.Note.Contains("Clear space"),"blocked");
Physics.blocked=false;
OnServer.mode=1;
Step(3);
Check(state.Scanned==20&&state.Scanner==2&&state.Chip==0&&state.Note.Contains("retry")&&Debug.warnings==1,"transient exception");
OnServer.mode=2;
Step();
Check(state.Scanned==20&&state.Note.Contains("retry"),"null chip");
OnServer.mode=3;
Step(6);
Check(OnServer.created==1&&state.Chip==1000&&!b2.OnOff,"issued once despite rename failure");
var chip=Thing.last;
chip.Position=new(-20,0,30);
Check(FieldSurvey.LooseChip(state,out var point)&&point.x==-20&&point.z==30,"track rolling chip");
Check(site.Instruction(state).Contains("X -20   Z 30"),"rolled chip");
var box=new DynamicThing();
var slot=new Slot{cargo=chip,Parent=box};
chip.ParentSlot=slot;
box.Slots.Add(slot);
Check(site.Instruction(state).Contains("stowed"),"stowed");
Check(!FieldSurvey.LooseChip(state,out _),"stop tracking stowed chip");
Check(FieldSurvey.Inspect(state,box),"original verified");
state.CountA=0; FieldSurvey.Clear(state);
Check(!FieldSurvey.Inspect(state,box),"voided rejected");
chip.ParentSlot=null;
Check(!FieldSurvey.LooseChip(state,out _),"ignore voided chip");
OnServer.mode=0;
AlienDirector.activeWindow=AlienRules.Window(1200,1200);
b2.OnOff=true;
NetworkManager.IsClient=true;
Step(3);
Check(state.Waves==0,"client");
NetworkManager.IsClient=false;
AlienDirector.defender=false;
Step();
Check(state.Waves==0,"no defender");
AlienDirector.defender=true;
AlienTerrain.blocked=true;
Step();
Check(state.Waves==0,"no approach");
AlienTerrain.blocked=false;
Step();
Check(state.Waves==1 && state.Note.Contains("Wave 1"),"first attack retry");
state.Extras[0]=360;
state.Parked[1]=new MissionState{Job=360,Stage=1,Scanner=7,Scanned=12,Waves=2};
state.Track(1);
Check(state.Scanning(2)&&state.Waves==2&&state.Parked[0].Waves==1,"track");
var bytes=new MemoryStream();
state.SaveRoster(new BinaryWriter(bytes));
bytes.Position=0;
state=MissionControl.Host=new MissionState{Job=360,Stage=1};
state.LoadRoster(new BinaryReader(bytes));
Check(state.Waves==2 && state.Parked[0].Waves==1 && state.Parked[0].Scanned==5,"reload");
state.Track(0);
Step(5);
Check(state.Scanned==10 && state.Waves==2 && AlienDirector.animals.Count(h=>h!=null)==4,"only second attack on reload");
Step(18);
Check(state.Chip==1001&&OnServer.created==2,"replacement only");
Array.Clear(AlienDirector.animals);
var tasks=new MissionState[3];
for(int i=0;i<tasks.Length;i++)
    tasks[i]=new MissionState{Job=360+i,Scanner=i+20,Stage=1,Recording=true,Anchor=new(i*150,0,0)};
MissionControl.Host=tasks[0];
tasks[0].Parked[1]=tasks[1];
tasks[0].Parked[2]=tasks[2];
AlienDirector.AssaultReserved=true;
tasks[0].Scanned=2;
AlienDirector.ScanPulse(tasks[0],20,-1);
Check(tasks[0].Waves==0 && AlienDirector.animals.All(h=>h==null),"survey cannot double an incoming assault");
AlienDirector.AssaultReserved=false;
for(int t=0;t<=20;t++){
    foreach(var task in tasks){
        task.Scanned=t;
        AlienDirector.ScanPulse(task,20,-1);
        Check(task.Waves==(t<2?0:t<10?1:2),"co-op wave "+t);
    }
    Check(AlienDirector.animals.Count(h=>h!=null)==(t<2?0:t<10?3:6),"live cap "+t);
}
foreach(var h in AlienDirector.animals)if(h!=null)h.Health=0;
tasks[0].Waves=0;tasks[0].Scanned=2;
AlienDirector.ScanPulse(tasks[0],20,-1);
Check(tasks[0].Waves==0 && AlienDirector.animals.Count(h=>h!=null&&h.Health==0)==6,"corpse slots protected");
for(int i=0;i<70;i++){
    var survey=SurveySites.Get(i).Site;
    int waves=0;
    for(int t=0;t<=survey.Duration;t++){
        int w=AlienRules.ScanWave(t,survey.Duration,waves);
        if(w==0)continue;
        Check(w==waves+1&&t==(w==1?2:survey.Duration/2),"timing "+i);
        waves=w;
    }
    Check(waves==2,"wave count "+i);
}
Console.WriteLine($"PASS {count} survey assertions");
