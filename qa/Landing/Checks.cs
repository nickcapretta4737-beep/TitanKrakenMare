using System.Reflection;
using System.Xml.Linq;
using UnityEngine;
namespace KrakenMare;
static partial class Checks
{
    static int n;
    static void Test(bool truth,string note) { if (!truth) throw new InvalidOperationException(note); n++; }
    static void Call(string name,params object[] args) => typeof(Landing).GetMethod(name, BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args);
    static Vector3? Select(string id,Thing parent=null,SpawnPositionRule rule=SpawnPositionRule.Radial) {
        var original = new SpawnPositionData { SpawnPositionRule=rule };
        var data = new ThingSpawnData { PrefabId=id,SpawnPositionData=original };
        object[] args=[data,parent,null,null];
        Call("SelectPad",args);
        var selected=data.SpawnPositionData;
        Call("RestorePlan",data,args[3]);
        Test(ReferenceEquals(data.SpawnPositionData,original),"Must restore native original");
        return selected!=original ? selected.Offset.Data : null;
    }
    static void Main() {
        string root=Path.Combine(AppContext.BaseDirectory,"../../../../../Mod/GameData");
        CheckStarts(XDocument.Load(Path.Combine(root,"KrakenStarts.xml")).Root);
        string maps=Path.Combine(root,"Worlds","KrakenMare");
        var worlds=XDocument.Load(Path.Combine(maps,"KrakenMare.xml")).Descendants("World").ToArray();
        Test(worlds.Select(x=>(string)x.Attribute("Id")).ToHashSet().SetEquals([Titan.World,Titan.Deep]),"both maps");
        foreach(var world in worlds) {
            WorldSetting.Current.Id=(string)world.Attribute("Id");
            Test(Titan.IsWorld(WorldManager.CurrentWorldId),"known map");
            VoxelTerrain.Load(Path.Combine(maps,Titan.Rise==0?"Terrain":"DeepTerrain"));
            Console.WriteLine(WorldManager.CurrentWorldId);
            Run(world);
        }
        Console.WriteLine($"{n} assertions passed");
    }
    static void Run(XElement world) {
        var sites = new[]{("KrakenMareLanding",new Vector3(0,26,0)),("KrakenMareRidge",new Vector3(-736,90,-532)),("KrakenMareKnife",new Vector3(720,64,704))};
        foreach(var (site,baseCentre) in sites) {
            var centre=baseCentre+Vector3.up*Titan.Rise;
            var xy=world.Elements("StartLocation").Single(s=>(string)s.Attribute("Id")==site).Element("Position");
            Test(centre.x==(float)xy.Attribute("x") && centre.z==(float)xy.Attribute("y"),"registered site");
            WorldSetting.Current.StartLocationData=new StartLocationData { Id=site,Position=new(centre.x,0f,centre.z) };
            foreach(string id in new[]{"LanderCapsuleSmall","LanderMkII","DynamicCrate","DynamicGasTankAdvanced"}){
                float release=id=="LanderCapsuleSmall"?.36f:id=="LanderMkII"?.025f:.60f;
                for(int j=0;j<8;j++) {
                    var result=Select(id);
                    Test(result!=null,$"no pad {id}/{site}/{j}");
                    var pos=result.Value;
                    Test(Mathf.Abs(pos.y-centre.y-release)<.12f,$"height {pos.y}");
                    Test((pos.x>centre.x)==(id=="LanderCapsuleSmall"),"sides");
                    if(j==0) Console.WriteLine($"{site} {id} X={pos.x} Y={pos.y} Z={pos.z}");
                    FreshDelivery(id,pos,centre.y);
                    OcclusionManager.AllThings.Add(new Thing {CenterPosition=pos+Vector3.up,Bounds=new Bounds(pos,Vector3.one)});
                }
                Test(Select(id)==null,"occupied");
                OcclusionManager.AllThings.Clear();
            }
            for(int crew=0;crew<8;crew++) {
                var crate=Select("DynamicCrate").Value;
                var tank=Select("DynamicGasTankAdvanced").Value;
                Test(tank.x-crate.x==4.5f && tank.z==crate.z,"dedicated space beside each crate");
                OcclusionManager.AllThings.Add(new Thing{CenterPosition=crate,Bounds=new Bounds(crate,Vector3.one*1.2f)});
                Test(Select("DynamicGasTankAdvanced")==tank,"registered crate does not displace tank");
                OcclusionManager.AllThings.Add(new Thing{CenterPosition=tank,Bounds=new Bounds(tank,Vector3.one*1.2f)});
            }
            Test(Select("DynamicGasTankAdvanced")==null,"no free tank positions");
            OcclusionManager.AllThings.Clear();
        }
        var main = WorldSetting.Current.StartLocationData=new StartLocationData{ Id=sites[0].Item1,Position=Vector3.zero };
        const string gear="LanderMkII";
        WorldSetting.Current.Id="Mars"; Test(Select(gear)==null,"other world"); WorldSetting.Current.Id=(string)world.Attribute("Id");
        NetworkManager.IsClient=true; Test(Select(gear)==null,"client"); NetworkManager.IsClient=false;
        Test(Select("LanderMkII",new Thing())==null,"child"); Test(Select("Door")==null,"unrelated");
        Test(Select("DynamicGasTankAdvanced",new Lander())==null,"do not relocate tank inside Expedition lander");
        Test(Select(gear,null,SpawnPositionRule.Explicit)==null,"explicit");
        WorldSetting.Current.StartLocationData=new Pin{Id=main.Id}; Test(Select(gear)==null,"pinned");
        WorldSetting.Current.StartLocationData=main;
        main.Position=Vector3.left; Test(Select(gear)==null,"moved"); main.Position=Vector3.zero;
        Physics.Parts=[new Part()]; Test(Select(gear)==null,"collider"); Physics.Parts=[];
        RoomController.Filled=true; Test(Select(gear)==null,"room"); RoomController.Filled=false;
        VoxelTerrain.Mutated[new(-5,25+Titan.Rise,-4)]=0f; Test(Select(gear)?.x==-14f,"excavated"); VoxelTerrain.Mutated.Clear();
        VoxelTerrain.Mutated[new(5,100,-4)]=1f; Test(Select("LanderCapsuleSmall")?.x==14f,"obstruction above"); VoxelTerrain.Mutated.Clear();
        foreach(var (_,baseCentre) in sites) foreach(bool pod in new[]{true,false})
            SavedDelivery(baseCentre+Vector3.up*Titan.Rise,pod);
        Salvage();
        StormWear();
    }

    static void Step() { Time.unscaledTime+=.5f; Landing.Tick(); }

    static void FreshDelivery(string id,Vector3 selected,float floor) {
        Landing.Reset();
        var original=new SpawnPositionData {SpawnPositionRule=SpawnPositionRule.Radial};
        var plan=new ThingSpawnData {PrefabId=id,SpawnPositionData=original};
        object[] args=[plan,null,new Human{StartLocation=WorldSetting.Current.StartLocationData},null];
        Call("SelectPad",args);
        Test(plan.SpawnPositionData.Offset.Data==selected,"same site for shared and personal deliveries");
        DynamicThing Root(long key,Vector3 at) {
            DynamicThing item=id switch { "LanderMkII"=>new Lander(),"LanderCapsuleSmall"=>new LanderCapsule(),_=>new DynamicThing() };
            item.PrefabName=id;
            item.ReferenceId=key;
            var body=item.ActiveRigidbody;
            item.CenterPosition=body.position=at+Vector3.up;
            var bottom=new Vector3(at.x,floor+1,at.z);
            body.Parts=[new BoxCollider{attachedRigidbody=body,bounds=new Bounds(bottom+Vector3.up,Vector3.one*2)}];
            return Thing.Registry[key]=item;
        }
        var other=Root(2,selected+Vector3.right*9);
        var child=Root(3,selected);
        child.ParentSlot=new Slot();
        var target=Root(4,selected);
        ThingSpawnData.PreSpawnedThingIds=[1,2,3,4];
        Call("TrackDelivery",plan,args[3],true);
        Call("RestorePlan",plan,args[3]);
        Step();
        Test(target.Snapped && !other.Snapped && !child.Snapped,"only the matching delivery may settle");
        Test(ReferenceEquals(original,plan.SpawnPositionData),"restore shared plan after tracking");
        Thing.Registry.Clear();
        ThingSpawnData.PreSpawnedThingIds.Clear();
    }

    static void SavedDelivery(Vector3 centre,bool pod) {
        string id=pod?"LanderCapsuleSmall":"LanderMkII";
        float foot=pod?.327f:0f;
        var position=centre+new Vector3(pod?5:-5,foot+1,-4);
        var data=new DynamicThingSaveData{PrefabName=id,ReferenceId=121,WorldPosition=position,WorldRotation=Quaternion.identity};
        DynamicThing Item() {
            Landing.Reset();
            DynamicThing item=pod?new LanderCapsule():new Lander();
            item.ReferenceId=data.ReferenceId;
            item.PrefabName=id;
            var body=item.ActiveRigidbody;
            item.CenterPosition=body.position=data.WorldPosition;
            Bounds bounds=new(data.WorldPosition+Vector3.up*(1-foot),Vector3.one*2);
            body.Parts=[new BoxCollider{bounds=bounds,attachedRigidbody=body},
                new BoxCollider{isTrigger=true,attachedRigidbody=body},new SphereCollider{attachedRigidbody=new Body()}];
            return item;
        }
        void Load(DynamicThing item) {
            Call(pod?"RememberPod":"RememberCargo",item,data);
            Call("SettleOnLoad",item);
            Step();
        }
        var repair=Item();
        if(!pod) {
            Call("RememberCargo",repair,data);
            data.WorldPosition.y++;
            data.WorldRotation.y=180;
            Call("KeepOriginalPose",repair,data);
            Test(data.WorldPosition==position && data.WorldRotation==Quaternion.identity,"restore before network interpolation");
        }
        Physics.Parts=[new Part { Object = new DynamicThing{RootParent=repair}},new Part {transform=new Transform {parent=repair.transform}}];
        Load(repair); Physics.Parts=[];
        Test(repair.Snapped && repair.Cached && repair.ActiveRigidbody.Awake && repair.InterpolationReset,"self collider");
        Test(Mathf.Abs(repair.CenterPosition.y-foot-centre.y-.003f)<.01f && repair.CenterPosition==repair.ActiveRigidbody.position,"real collider clearance");
        repair.Snapped=false; Call("SettleOnLoad",repair); Step(); Test(!repair.Snapped,"single apply");
        data.WorldPosition.y-=1; repair=Item(); Load(repair); Test(!repair.Snapped,"already seated"); data.WorldPosition=position;
        repair=Item(); data.IsCustomName=true; Load(repair); Test(!repair.Snapped,"named"); data.IsCustomName=false;
        repair=Item(); repair.IsBeingDragged=true; Load(repair); Test(!repair.Snapped,"dragged");
        repair=Item(); repair.ParentSlot=new object(); Load(repair); Test(!repair.Snapped,"slotted");
        repair=Item(); repair.HasAuthority=false; Load(repair); Test(!repair.Snapped,"authority");
        repair=Item(); Physics.Parts=[new Part()]; Load(repair); Test(!repair.Snapped,"construction"); Physics.Parts=[];
        repair=Item(); RoomController.Filled=true; Load(repair); Test(!repair.Snapped,"indoors"); RoomController.Filled=false;
        repair=Item(); NetworkManager.IsClient=true; Load(repair); Test(!repair.Snapped,"nonhost"); NetworkManager.IsClient=false;
        repair=Item(); var map=WorldManager.CurrentWorldId; WorldSetting.Current.Id="Mars"; Load(repair); Test(!repair.Snapped,"other world"); WorldSetting.Current.Id=map;
        repair=Item(); repair.ReferenceId++; Load(repair); Test(!repair.Snapped,"reused item");
        repair=Item(); repair.ActiveRigidbody.velocity=Vector3.down; Load(repair); Test(!repair.Snapped,"moving");
        repair.ActiveRigidbody.velocity=Vector3.zero; Step(); Test(repair.Snapped,"recheck");
        repair=Item(); Physics.Surface=false; Load(repair); for(int i=1;i<50;i++) Step();
        Physics.Surface=true; Step(); Test(!repair.Snapped,"expiry");
        if(pod) {
            var capsule=(LanderCapsule)Item(); capsule.IsDescending=true; Load(capsule);
            Test(!capsule.Snapped,"descending"); capsule.IsDescending=false; capsule.IsOpen=false; Step();
            Test(!capsule.Snapped,"closed"); capsule.IsOpen=true; Step(); Test(capsule.Snapped,"opened");
        }
        repair=Item(); data.WorldPosition.x+=35; Load(repair); Test(!repair.Snapped,"outside spawn");
    }
    static void Salvage() {
        var lander=new Lander{PrefabName="LanderMkII"};
        Slot Add(bool locked) {
            var slot=new Slot{Locked=locked,Cargo=new DynamicThing{CenterPosition=Vector3.right}};
            lander.Slots.Add(slot); slot.Cargo.ParentSlot=slot;
            return slot;
        }
        var a=Add(false); var b=Add(true); var cargo=a.Cargo;
        bool Release() => (bool)typeof(LanderSalvage).GetMethod("ReleaseCargo",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,[lander]);
        NetworkManager.IsClient=true; Test(Release() && a.Cargo==cargo,"client untouched"); NetworkManager.IsClient=false;
        Test(!Release() && a.Cargo==null && cargo.ParentSlot==null && cargo.CenterPosition==Vector3.right && b.Cargo!=null,"retain blocked lander");
        b.Locked=false; Test(Release() && b.Cargo==null,"finish salvage");
    }
    static void CheckStarts(XElement root) {
        string Id(XElement x)=>(string)x.Attribute("Id");
        Test(root.Elements("StartCondition").Count()==8,"eight starts");
        foreach(var start in root.Elements("StartCondition")) {
            var events=start.Elements("Spawn");
            string Event(XElement s)=>(string)s.Attribute("Event");
            var respawns=events.Where(e=>Event(e).StartsWith("Respawn"));
            Test(respawns.Count()==2 && Id(respawns.Single(s=>Event(s)=="RespawnPlayerKit"))=="KrakenMareRespawnPlayer"
                && Id(respawns.Single(s=>Event(s)=="RespawnPlayer"))=="LanderCapsuleSmallRespawn","personal respawn only");
            Test(Event(events.Single(s=>Id(s).EndsWith("Lander") || Id(s).EndsWith("Crate")))==
                (Id(start).Contains("Community")?"NewPlayer":"NewWorld"),"one initial delivery");
        }
        XElement Group(string id)=>root.Elements("Spawn").Single(s=>Id(s)==id);
        var kit=Group("KrakenMareRespawnPlayer");
        foreach(var (species,group,gas) in new[]{("Human","KrakenMareRespawnHuman","Oxygen"),("Zrilian","KrakenMareRespawnZrilian","Volatiles"),("Robot","DefaultRobot","")}) {
            Test(Id(kit.Elements("Spawn").Single(s=>Id(s.Element("Species"))==species))==group,"species");
            if(gas!="")Test((string)Group(group).Descendants("Gas").Single().Attribute("Type")==gas,"respawn gas");
        }
        Test((int)Group("KrakenMareRespawnClothing").Descendants("Item").Single(s=>Id(s)=="ItemCreditCard").Element("Quantity").Attribute("Value")==0,"empty card");
    }
}
