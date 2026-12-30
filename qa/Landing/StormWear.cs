using Assets.Scripts.Objects;
using UnityEngine;

namespace KrakenMare;

static partial class Checks
{
    const int Seed=431;
    static long nextId;

    // Use the same forecast and damage channel as the game. Only the world,
    // shelter response and network moves are simulated in this fixture.
    static Front Storm(int kind,double age) {
        int slot=Enumerable.Range(0,24).First(i=>Front.EventFor(i)==kind);
        var before=new Front(slot*Front.Cycle+620,Seed);
        return new Front(before.Seconds+before.Until+age,Seed,false,Titan.Rise);
    }
    static void ResetStorm() {
        EquinoxWear.Reset();
        OcclusionManager.AllDynamicThings.Clear();
        Thing.Registry.Clear();
        MissionControl.Host=null;
        WeatherManager.CurrentWeatherEvent=null;
    }
    static T Drop<T>(T item,float wear=0) where T:DynamicThing {
        item.ReferenceId=++nextId;
        item.CenterPosition=new Vector3(0,Titan.Rise+26,0);
        if(wear>0)item.DamageState.Damage(ChangeDamageType.Set,wear,DamageUpdateType.Burn);
        Thing.Registry.Add(item.ReferenceId,item);
        OcclusionManager.AllDynamicThings.Add(item);
        return item;
    }
    static Slot Store(DynamicThing parent,DynamicThing child,bool locked=false) {
        var slot=new Slot{Cargo=child,Locked=locked};
        child.ParentSlot=slot;
        parent.Slots.Add(slot);
        return slot;
    }
    static LanderCapsule Pod()=>Drop(new LanderCapsule{PrefabName="LanderCapsuleSmall"});
    static Lander Hull()=>Drop(new Lander{PrefabName="LanderMkII"});
    static LanderCapsuleDoor Door()=>Drop(new LanderCapsuleDoor{PrefabName="LanderCapsuleSmallDoor"});
    static void StormWear() {
        Assets.Scripts.Networking.NetworkManager.NetworkRole=Assets.Scripts.Networking.NetworkRole.Server;
        for (int kind=1;kind<=11;kind++) {
            ResetStorm();
            var front=Storm(kind,kind==11?250:40);
            Test(front.Mode==2 && front.Kind==kind,"active "+front.Name);
            var gear=Drop(new Item());
            var mk=Hull();
            var capsule=Pod();
            var hatch=Door();
            var roof=Drop(new Container {Roof=true});
            if(kind==11) foreach(var item in OcclusionManager.AllDynamicThings)
                item.CenterPosition=new Vector3(front.EyeX+100,item.CenterPosition.y,front.EyeZ);
            var remote=Drop(new Item());
            remote.CenterPosition=gear.CenterPosition+new Vector3(1000,0,1000);
            float hit=LooseWear.Fraction(front,gear.Position.x,gear.Position.z)*100;
            EquinoxWear.Tick(front);
            EquinoxWear.Tick(front);
            Test(hit>0 && Math.Abs(gear.DamageState.Total-hit)<.001f,"one local hit in "+front.Name);
            Test(Math.Abs(mk.DamageState.Total-hit*2.5f)<.001f &&
                Math.Abs(capsule.DamageState.Total-hit*2.5f)<.001f &&
                Math.Abs(hatch.DamageState.Total-hit*5f)<.001f,"debris wear in "+front.Name);
            Test(roof.DamageState.Total==0,"roof in "+front.Name);
            if(kind is 8 or 11)Test(remote.DamageState.Total==0,"outside "+front.Name);
        }
        StormGuards();
        StormCleanup();
        SevereStorm();
        ResetStorm();
        Console.WriteLine("PASS exposed gear and landing debris across 11 storms, cargo rescue and cleanup");
    }

    private static void SevereStorm()
    {
        ResetStorm();
        int slot=Enumerable.Range(0,48).Single(i=>Front.CategoryFor(i,Seed)==5);
        var early=new Front(slot*Front.Cycle+620,Seed);
        double start=early.Seconds+early.Until;
        Front At(double age)=>new(start+age,Seed,false,Titan.Rise);
        var pod=Pod();
        var cargo=Drop(new Item());
        pod.Slots[1].Cargo=new Human{ParentSlot=pod.Slots[1]};
        var hull=Hull();
        var hold=Store(hull,cargo);
        var tank=Drop(new GasCanister(),78);
        var fragile=Drop(new Item(),96);
        var crate=Drop(new Container());
        var stored=Store(crate,Drop(new Item()));
        var hidden=Drop(new Item { Roof=true });
        var hatch=Door();
        WeatherManager.CurrentWeatherEvent=new WeatherEvent{WeatherDamageMultiplier=5};
        Test(early.Category==5 && !early.InCategoryFive,"Forecast only before the storm");
        EquinoxWear.Tick(early);
        Test(tank.DamageState.Total==78,"No damage from a forecast");
        double duration=At(0).Remaining;
        for(int t=0;t<duration;t+=5){
            var f=At(t);
            Test(f.InCategoryFive && f.Electric==0 && !f.InCyclone,"Active Category 5");
            if(t==100)EquinoxWear.Reset();
            EquinoxWear.Tick(f); EquinoxWear.Tick(f);
        }
        Test(tank.DamageState.Total==80 && fragile.DamageState.Total==96,"Total mixed wear ceiling, no repair");
        Test(!hatch.IsBeingDestroyed && !tank.IsBeingDestroyed && !tank.IsBroken &&
            hatch.DamageState.Total==80 && hull.DamageState.Total>0 && hull.DamageState.Total<=80,"Tank and hull survival");
        Test(hold.Get()==cargo && stored.Get()!=null && crate.DamageState.Total>0 &&
            !crate.IsBroken && cargo.DamageState.Total==0,"Protected contents, no cargo ejection");
        Test(hidden.DamageState.Total==0 && pod.DamageState.Total==0,"Cover and occupied pods remain safe");
        Test(!At(duration).InCategoryFive,"Protection ends on all clear");
    }

    static void StormGuards() {
        ResetStorm();
        var gear=Drop(new Item());
        var active=Pod();
        var mission=Drop(new Container());
        MissionControl.Host=new(){Crate=mission.ReferenceId,Capsule=active.ReferenceId};
        var busy=Pod(); busy.Slots[1].Cargo=new Human();
        var bay=Pod(); bay.Slots[0].Cargo=new LanderCapsuleDoor();
        var descending=Pod(); descending.IsDescending=true;
        var venting=Pod(); venting.LanderMode=LanderMode.Venting;
        var closed=Pod(); closed.IsOpen=false;
        var locked=Pod(); locked.IsLocked=true;
        var tank=Drop(new DynamicGasCanister{Joint=true});
        var hand=Drop(new Item{RootParentHuman=new Human()});
        var motor=Drop(new Item{OnConveyor=true});
        var dragged=Hull(); dragged.IsBeingDragged=true;
        var under=Drop(new Item()); under.CenterPosition=Vector3.up;
        var space=Drop(new Item()); space.CenterPosition=Vector3.up*800;
        var defend=Drop(new Item()); defend.DamageState.Defend=true;
        Drop(new Item{Indestructable=true});
        Drop(new Shuttle());
        Drop(new Lander{PrefabName="OtherLander"});
        Drop(new LanderCapsule{PrefabName="MissionPod"});
        Drop(new LanderCapsuleDoor{PrefabName="OtherDoor"});
        Drop(new Item{ParentSlot=new Slot()});
        Drop(new Plant{IsPlanted=true});
        var hazard=Storm(4,20);
        EquinoxWear.Tick(Storm(4,-60));
        NetworkManager.IsClient=true; EquinoxWear.Tick(hazard); NetworkManager.IsClient=false;
        WorldManager.IsGamePaused=true; EquinoxWear.Tick(hazard); WorldManager.IsGamePaused=false;
        string home=WorldSetting.Current.Id;
        WorldSetting.Current.Id="Mars"; EquinoxWear.Tick(hazard); WorldSetting.Current.Id=home;
        Test(gear.DamageState.Total==0,"warning, client, pause and other maps");
        EquinoxWear.Tick(hazard);
        float wear=gear.DamageState.Total;
        gear.Roof=true;
        EquinoxWear.Tick(Storm(4,25));
        Test(wear>0 && gear.DamageState.Total==wear,"shelter stops additional wear");
        gear.Roof=false;
        EquinoxWear.Tick(Storm(4,30));
        Test(gear.DamageState.Total>wear,"moving back outdoors");
        Test(Thing.Registry.Values.All(i=>i==gear || i.DamageState.Total==0),"occupied, moving, stored and protected");
        var protectedGear=Thing.Registry.Values.Where(i=>i!=gear).ToArray();
        EquinoxWear.Tick(Storm(10,329.9));
        Test(protectedGear.All(i=>!i.IsBeingDestroyed && i.DamageState.Total==0),"safe during final sweep");

        // The next group is inspected on the following frame.
        ResetStorm();
        for(int i=0;i<48;i++)Drop(new Item());
        var last=Drop(new Item());
        var stale=Drop(new Item());
        EquinoxWear.Tick(hazard);
        last.ParentSlot=new Slot();
        Thing.Registry[stale.ReferenceId]=new Item{ReferenceId=stale.ReferenceId};
        EquinoxWear.Tick(hazard);
        Test(last.DamageState.Total==0 && stale.DamageState.Total==0,"recheck slot and identity between batches");

        ResetStorm();
        var snow=Drop(new Container());
        WeatherManager.CurrentWeatherEvent=new WeatherEvent();
        EquinoxWear.Tick(new Front(10,Seed,true,Titan.Rise));
        EquinoxWear.Tick(new Front(15,Seed,true,Titan.Rise));
        float first=snow.DamageState.Total;
        WeatherManager.CurrentWeatherEvent.WeatherDamageMultiplier=1;
        EquinoxWear.Tick(new Front(20,Seed,true,Titan.Rise));
        EquinoxWear.Tick(hazard);
        Test(first>0 && snow.DamageState.Total==first,"standalone snow, no doubled native damage");
    }

    static void StormCleanup() {
        ResetStorm();
        var hull=Hull();
        var capsule=Pod();
        var hatch=Door();
        var gear=Drop(new Item());
        // Do not allow the old 98.5% cap to keep exposed litter alive.
        var damaged=Drop(new Item(),98.5f);
        var loaded=Drop(new Item(),98.5f);
        var battery=Drop(new Item());
        var batterySlot=Store(loaded,battery);
        var large=Drop(new DynamicGasCanister(),99.9f);
        var small=Drop(new GasCanister(),99.9f);
        for(int age=0;age<=Front.RedDuration;age+=LooseWear.Period)EquinoxWear.Tick(Storm(4,age));
        Test(damaged.IsBeingDestroyed && hatch.IsBeingDestroyed,"old wear and torn-off hatch");
        Test(!large.IsBeingDestroyed && !small.IsBeingDestroyed && large.IsBroken && small.IsBroken,
            "tanks reach native damage handler");
        Test(!loaded.IsBeingDestroyed && battery.ParentSlot==batterySlot && battery.DamageState.Total==0,
            "loaded tool keeps its battery");
        Test(!hull.IsBeingDestroyed && hull.DamageState.Total>75 && !capsule.IsBeingDestroyed,
            "first red lightning storm leaves worn hulls");
        for(int age=0;age<=310;age+=LooseWear.Period)EquinoxWear.Tick(Storm(5,age));
        Test(hull.IsBeingDestroyed && capsule.IsBeingDestroyed && !gear.IsBeingDestroyed,
            "cumulative storm damage destroys both hulls ahead of general gear");

        // Losing a loaded carrier drops complete crates at their original
        // positions. A failed move leaves the carrier available to retry.
        ResetStorm();
        hull=Hull();
        var crate=Drop(new Container());
        var kit=Drop(new Item());
        var pocket=Store(crate,kit);
        var payload=Drop(new PlayloadDeliveryContainer());
        var supplies=Drop(new Item());
        var locked=Store(hull,supplies,true);
        Store(hull,crate);
        var parcel=Drop(new Item());
        const string fault="simulated callback fault after detachment";
        Debug.ExpectedWarning=fault;
        Store(payload,parcel).AfterMove=()=>throw new InvalidOperationException(fault);
        var pos=crate.CenterPosition;
        EquinoxWear.Tick(Storm(10,325));
        Test(!hull.IsBeingDestroyed && supplies.ParentSlot==locked && crate.ParentSlot==null &&
            crate.CenterPosition==pos && kit.ParentSlot==pocket,"partial cargo release");
        Test(Debug.ExpectedWarning==null && payload.IsBeingDestroyed && parcel.ParentSlot==null,
            "payload release despite a callback fault after detachment");
        locked.Locked=false;
        EquinoxWear.Tick(Storm(10,326));
        Test(hull.IsBeingDestroyed && supplies.ParentSlot==null,"retry only remaining cargo");
        EquinoxWear.Tick(Storm(10,329.8));
        var late=Drop(new Item());
        EquinoxWear.Tick(Storm(10,329.9));
        Test(late.IsBeingDestroyed && !crate.IsBeingDestroyed && !kit.IsBeingDestroyed &&
            !supplies.IsBeingDestroyed && !parcel.IsBeingDestroyed && kit.ParentSlot==pocket,
            "last sweep preserves all released cargo and nested stock");
        EquinoxWear.Tick(Storm(1,25));
        Test(crate.DamageState.Total>0 && supplies.DamageState.Total>0 && kit.DamageState.Total==0,
            "released cargo exposed again in a later storm");

        ResetStorm();
        var cache=Drop(new Container(),99.9f);
        var nested=Drop(new Item());
        Store(cache,nested);
        EquinoxWear.Tick(Storm(4,30));
        Test(cache.IsBeingDestroyed && nested.ParentSlot==null && !nested.IsBeingDestroyed,
            "normal storm retires a damaged crate and rescues its contents");

        ResetStorm();
        capsule=Pod();
        var ration=Drop(new Item());
        var seat=capsule.Slots[1];
        var passenger=new Human{ParentSlot=seat};
        Store(capsule,ration).AfterMove=()=>seat.Cargo=passenger;
        EquinoxWear.Tick(Storm(10,325));
        EquinoxWear.Tick(Storm(10,326));
        Test(!capsule.IsBeingDestroyed && seat.Get()==passenger && ration.ParentSlot==null &&
            !ration.IsBeingDestroyed,"a newly occupied pod survives ejection of leftover supplies");
        seat.Cargo=null;
        EquinoxWear.Tick(Storm(10,327));
        Test(capsule.IsBeingDestroyed && !ration.IsBeingDestroyed,"empty pod retired after player exits");
    }
}
