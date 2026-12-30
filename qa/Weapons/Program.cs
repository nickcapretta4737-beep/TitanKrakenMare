namespace KrakenMare;
internal static class Expeditions {internal static bool Queen; internal static bool Knows(int i)=>i==5 && Queen;}
internal static class ExpeditionState {internal const int Queen=5;}
internal static partial class AlienArms {
    static int checks;
    static void Test(bool ok,string reason){checks++;if(!ok)throw new Exception(reason);}
    static Stackable Ammo(string name,int n)=>new(){PrefabName=name,Quantity=n};
    static ProjectileLauncher Held(Human h,string id){
        var gun=new ProjectileLauncher{PrefabName=id};
        OnServer.MoveToSlot(gun,h.LeftHandSlot);return gun;
    }
    static void Shoot(ProjectileLauncher gun){
        AlienDirector.Damage=0;AlienTracers.Points=0;
        Fire(gun,gun.RootParentHuman,default,Vector3.right);
    }
    static void Main(){
        var pistol=new ProjectileLauncher{PrefabName=Pistol};
        for(int n=0;n<=2;n++){
            Research.Ranks[22]=n;
            Test(Math.Abs(ReloadTime(pistol)-1.15d*(1-.1d*n))<.0001d,"reload time at rank "+n);
        }
        Research.Ranks[22]=0;
        Expeditions.Queen=true;
        Test(Joules(ArcPistol)==450 && Joules(ArcCarbine)==900,"Queen tissue reduces both Arc draws by 25%");
        Expeditions.Queen=false;
        TestGuard();
        foreach(var (id,name,cap,power) in new[]{(Pistol,Magazine,10,25),(Smg,SmgMag,25,25),(Shotgun,Slugs,6,75),(Sniper,RifleAmmo,5,75)}){
            Test(AmmoFor(id)==name && LoadLimit(id)==cap && ReserveLimit==50,"capacity");
            var h=new Human();var gun=Held(h,id);var well=gun.Slots[0];
            var old=Ammo(name,3);OnServer.MoveToSlot(old,well);
            var wrong=Ammo(name==Magazine?Slugs:Magazine,1);h.Bag.Add(wrong);
            ReloadGun(h,gun,old.ReferenceId);Test(Loaded(gun)==old && old.Quantity==3,"no matching spare");
            well.item=wrong;Test(!Supply(gun),"stale chamber");
            well.item=old;
            var ghost=h.Bag.Add();ghost.item=old;
            Test(!Spare(gun,out int phantom) && phantom==0,"stale duplicate stack");
            ghost.item=null;
            Titan.Ready=true; AlienDirector.world=null; Shoot(gun);
            Test(old.Quantity==3 && AlienDirector.Damage==0,"world change");AlienDirector.world=OrbitalSimulation.System;
            NetworkManager.IsClient=true; Shoot(gun); NetworkManager.IsClient=false;
            Test(old.Quantity==3 && AlienDirector.Damage==0,"client cannot apply damage");
            var big=Ammo(name,50);var box=new Item{PrefabName=Box};h.Bag.Add(box);box.Add(big);
            Test(!RequestHandSwap(gun.ReferenceId,wrong.ReferenceId,0,-1),"wrong type");
            Test(!RequestHandSwap(gun.ReferenceId,box.ReferenceId,0,0),"oversize");
            Test(!RequestHandSwap(box.ReferenceId,gun.ReferenceId,0,0),"reverse oversize");
            Test(RequestHandSwap(gun.ReferenceId,Ammo(name,cap).ReferenceId,0,-1),"legal swap");
            var flare=new ProjectileLauncher{PrefabName="FlareGun"};flare.Slots[0].IsLocked=true;
            Test(RequestHandSwap(flare.ReferenceId,wrong.ReferenceId,0,-1),"vanilla");
            WorldManager.CurrentWorldId="Mars";
            Test(RequestHandSwap(gun.ReferenceId,wrong.ReferenceId,0,-1),"non-Titan");
            WorldManager.CurrentWorldId="KrakenMareDeep";
            Test(!RequestHandSwap(gun.ReferenceId,wrong.ReferenceId,0,-1),"deep");
            ReloadGun(h,gun,0);Test(Loaded(gun)==old && big.Quantity==50,"stale");
            OnServer.Fail=true;ReloadGun(h,gun,old.ReferenceId);OnServer.Fail=false;
            Test(Loaded(gun)==old && big.Quantity==50,"rollback");
            ReloadGun(h,gun,old.ReferenceId);Test(old.ParentSlot==null && old.Quantity==3 && Loaded(gun)?.Quantity==cap && big.Quantity==50-cap,"split and drop");
            Shoot(gun);Test(Loaded(gun).Quantity==cap,"reload lock");
            Time.timeAsDouble+=2;Titan.Ready=false;Shoot(gun);Test(Loaded(gun).Quantity==cap,"loading");
            int reports=AlienNoise.Reports;
            Titan.Ready=true;AlienDirector.Head=false;AlienDirector.Range=8;Shoot(gun);
            Test(AlienNoise.Reports==reports+1,"one noise event per trigger pull");
            Test(AlienDirector.Damage==power && AlienTracers.Points==(id==Shotgun?9:1) && Loaded(gun).Quantity==cap-1,"damage and tracer");
            Shoot(gun);Test(Loaded(gun).Quantity==cap-1,"cooldown");
            Time.timeAsDouble+=2;AlienDirector.Head=true;Shoot(gun);Test(AlienDirector.Damage==2*power,"critical");
            Time.timeAsDouble+=2;AlienDirector.Range=id==Pistol?69.9f:id==Smg?99.9f:id==Shotgun?17.5f:1000;Shoot(gun);
            Test(AlienDirector.Damage==(id==Shotgun?38:id==Sniper?150:2),"falloff "+id+" "+AlienDirector.Damage);
            Time.timeAsDouble+=2;AlienDirector.Head=false;Shoot(gun);
            Test(AlienDirector.Damage==(id==Shotgun?19:id==Sniper?75:1),"body falloff");
            Time.timeAsDouble+=2;AlienDirector.Range=100;Shoot(gun);
            Test(AlienDirector.Damage==(id==Sniper?75:0),"cutoff");
            for(int n=1;n<=50;n++){
                var player=new Human();var g=Held(player,id);
                player.Bag.Add(Ammo(name,n));player.Bag.Add(Ammo(name,3));player.Bag.Add(Ammo(name,20)).IsLocked=true;
                Auto(player,player.LeftHandSlot);Spare(g,out int spare);
                Test(Loaded(g)?.Quantity==Math.Min(cap,n+3) && Loaded(g).Quantity+spare==n+3,"auto "+n);
            }
        }
        foreach(var (id,cost,power) in new[]{(ArcPistol,600,100),(ArcCarbine,1200,150)}){
            var h=new Human();var gun=Held(h,id);
            var old=new BatteryCell{PrefabName=ArcCell,PowerStored=cost-1};
            var full=new BatteryCell{PrefabName=ArcCell,PowerStored=ArcCapacity};var slot=h.Bag.Add(full);
            var vanilla=new BatteryCell{PrefabName="ItemBatteryCell",PowerStored=ArcCapacity};
            OnServer.MoveToSlot(old,gun.Slots[0]);
            Test(!Supply(gun) && !RequestHandSwap(gun.ReferenceId,vanilla.ReferenceId,0,-1),"reject flat and vanilla");
            Test(RequestHandSwap(gun.ReferenceId,full.ReferenceId,0,-1),"allow arc cell");
            Auto(h,h.LeftHandSlot);Test(Supply(gun)==full && old.ParentSlot==slot,"swap");
            AlienDirector.Head=false;
            for(int i=0;i<ArcCapacity/cost;i++){Time.timeAsDouble+=2;Shoot(gun);Test(AlienDirector.Damage==power && full.PowerStored==ArcCapacity-cost*(i+1),"cell");}
            Time.timeAsDouble+=2;Shoot(gun);Test(!Supply(gun) && AlienDirector.Damage==0,"empty");
        }
        TestCells();
        Console.WriteLine($"{checks} isolated checks passed.");
    }

    static void TestGuard(){
        var turret=new Device{PrefabName=SentryKit.GuardName};
        var ammo=Ammo(GuardAmmo.Id,100);
        var guardSlot=turret.Add(ammo);
        var batch=1;
        Printed(ammo,ref batch);
        Test(batch==25 && StackLimit(GuardAmmo.Id)==100 && StackLimit(Magazine)==50,"guard batch and stack");
        Printed(Ammo(Magazine,1),ref batch);
        Test(batch==10,"handheld production unchanged");
        Test(!CellConflict(ammo,new Item{PrefabName=Box}.Add()),"guard carry box");
        Test(!WeaponSlotConflict(ammo,guardSlot) && WeaponSlotConflict(Ammo(GuardAmmo.Id,101),guardSlot),
            "guard stack size");
        var gun=Held(new Human(),Pistol);
        Test(WeaponSlotConflict(ammo,gun.Slots[0]),"no guard rounds in handgun");
        foreach(var name in new[]{Magazine,SmgMag,Slugs,RifleAmmo,ArcCell})
            Test(!RequestHandSwap(turret.ReferenceId,Ammo(name,1).ReferenceId,0,-1),"reject feed swap "+name);
        for(int i=1;i<4;i++)turret.Add(Ammo(GuardAmmo.Id,100));
        NetworkManager.IsClient=true;
        Test(!GuardAmmo.Spend(turret) && ammo.Quantity==100,"client never debits");
        NetworkManager.IsClient=false;
        turret.Powered=false;
        Test(!GuardAmmo.Spend(turret) && ammo.Quantity==100,"no shot on power loss");
        turret.Powered=true;
        for(int i=0;i<400;i++){
            Test(GuardAmmo.Spend(turret),"debit feed "+i);
            Test(turret.Slots.Sum(s=>s.Get<Stackable>()?.Quantity??0)==399-i,"debit exactly one");
        }
        Test(!GuardAmmo.Spend(turret) && !turret.HasOccupiedSlot,"all four depleted");
        OnServer.MoveToSlot(Ammo(Magazine,10),guardSlot);
        Test(!GuardAmmo.Spend(turret),"foreign round never consumed");
    }

    static void TestCells(){
        BatteryCell Cell()=>new(){PrefabName=ArcCell,PowerStored=ArcCapacity};
        var h=new Human();
        var gun=Held(h,ArcPistol);
        var well=gun.Slots[0];well.Type=Slot.Class.Battery;
        var box=new Item{PrefabName=Box};var cargo=h.Bag.Add(box);
        var root=Cell();var storage=box.Add(root);
        var made=new List<DynamicThing>{root};
        Test(!PackArcCells(root,6,made) && made.Count==1,"six refused");
        Test(PackArcCells(root,5,made) && VerifyArcCells(root,5) && made.Count==5,"group delivery");
        Test(!CanCombine(storage,Cell()) && CellConflict(root,well) && !CellConflict(root,storage),"group rules");
        Test(!CellConflict(Ammo(Magazine,40),storage) && CellConflict(new BatteryCell(),storage),"cargo whitelist");
        Test(CellConflict(root,Cell().Slots[0]) && !CanGroup((BatteryCell)made[1]),"no nesting");
        Test(SpareArcCell(gun)==made[1],"equal cells before outer cell");
        cargo.IsLocked=true;Test(!SpareArcCell(gun),"locked case");cargo.IsLocked=false;
        OnServer.MoveToWorld(box);Test(!SpareArcCell(gun),"case on ground");OnServer.MoveToSlot(box,cargo);
        var spent=Cell();spent.PowerStored=25;OnServer.MoveToSlot(spent,well);
        root.IsBroken=true;
        var backup=Cell();backup.PowerStored=5000;h.Bag.Add(backup);
        Test(SpareArcCell(gun)==backup,"skip group that rejects spent cell");
        root.IsBroken=false;OnServer.MoveToWorld(backup);
        ReloadGun(h,gun,0);Test(well.Get()==spent,"stale request");
        for(int i=1;i<=5;i++){
            Time.timeAsDouble+=5;
            ReloadGun(h,gun,well.Get().ReferenceId);
            var loaded=well.Get<BatteryCell>();
            Test(loaded==made[i%5] && !loaded.HasOccupiedSlot && loaded.PowerStored==ArcCapacity,"each loaded once");
            Test(CellCount(storage.Get<BatteryCell>())==5 && made.All(x=>x.RootParentHuman==h) &&
                 spent.RootParentHuman==h && spent.PowerStored==25,"no loss or refill");
            loaded.PowerStored=i;
        }
        Test(!SpareArcCell(gun),"no usable spare");
        var other=Cell();var a=h.Bag.Add(other);var b=Cell();h.Bag.Add(b);
        var c=Cell();h.Bag.Add(c);
        Test(PackArcCells(b,3,new()) && CanCombine(a,b) && !CombineCells(a,b) && CellCount(other)==4,"merge");
        Test(PackArcCells(c,3,new()) && !CombineCells(a,c) && CellCount(other)==5 && CellCount(c)==2,"overflow");
        for(int fail=0;fail<=5;fail++){
            h=new Human();gun=Held(h,ArcCarbine);well=gun.Slots[0];
            root=Cell();storage=h.Bag.Add(root);made=new(){root};
            Test(PackArcCells(root,5,made),"fixture");
            for(int j=1;j<=4;j++)((BatteryCell)made[j]).PowerStored=j;
            OnServer.RejectMove=fail;
            ReloadGun(h,gun,0);
            Test(made.All(x=>x.RootParentHuman==h) && (fail==0 ?
                well.Get()==root && CellCount(storage.Get<BatteryCell>())==4 :
                well.IsEmpty() && storage.Get()==root && CellCount(root)==5),"empty well and rollback "+fail);
        }
    }
}
