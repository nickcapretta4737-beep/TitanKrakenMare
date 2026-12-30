using static KrakenMare.AlienDirector;
using static KrakenMare.AlienWorldHit;

namespace KrakenMare;
internal static class Program {
    private static readonly Vector3 eye=new(0,2,0);
    private static int checks;
    private static void Check(bool ok,string message){
        if(!ok)throw new Exception(message);
        checks++;
    }
    private static AlienHunter Spawn(float z,float x=0,int kind=AlienRules.Stalker){
        int slot=Array.IndexOf(animals,null);
        return animals[slot]=new AlienHunter{Feet=new(x,1,z),Kind=kind,
            Health=AlienRules.Health(kind),Serial=slot+1};
    }
    private static Device Wired(long id=17){
        var turret=new Device{ReferenceId=id,PrefabName=SentryKit.StructureName};
        turret.ThingTransform.position=eye-SentryKit.Pivot;
        return turret;
    }
    private static void Clear(){
        ArcSentry.Reset();
        Array.Clear(animals);
        Device.AllDevices.Clear();
        Device.AllDevices.Scans=0;
        SentryKit.Following=null;
        ITrackable.Trackables.Clear();
        Shots.Clear();
        AlienLink.Arcs=AlienTracers.Traces=0;
        Panels.Clear();
        Rays=0;
        AlienWaterHit.LiquidZ=float.PositiveInfinity;
    }
    private static void Eligibility(){
        Clear();
        var turret=Wired();
        Spawn(3).Health=0;
        Spawn(4).Burrow=.26f;
        Spawn(5).Feet=new(0,0,5);
        Spawn(6).Feet=new(0,-1,6);
        Spawn(float.NaN);
        Spawn(33);
        Check(SentryTarget(eye,0,out _,turret)==null && Rays==0,"invalid targets skipped before physics");
        var scout=Spawn(27);
        Check(SentryTarget(eye,0,out _)==null,"portable cannot reach beach");
        Check(SentryTarget(eye,0,out _,turret)==scout,"wired covers beach");
        Check(SentryTarget(eye,2,out _,turret)==null,"submerged sentry");
        foreach(var mount in new[]{null,turret}){
            float range=mount==null ? 25 : 32;
            scout.Feet=new(0,1.1f,range+.05f);
            Check(SentryTarget(eye,0,out _,mount)==scout,"body at range limit "+range);
            scout.Feet=new(0,1.1f,range+.06f);
            Check(SentryTarget(eye,0,out _,mount)==null,"body outside range "+range);
        }
        Clear();
        var giant=Spawn(10,kind:AlienRules.Burrower);
        Check((SentryAim(giant,true)-new Vector3(0,2.68f,11.62f)).sqrMagnitude<.000001f &&
              (SentryAim(giant,false)-new Vector3(0,2.65f,9.85f)).sqrMagnitude<.000001f,
              "Burrower head and chest scale about feet");
        giant.Feet=new(0,1,27);
        giant.Forward=Vector3.forward*-1;
        Check(SentryTarget(eye,0,out _)==null,"giant outside portable range");
        giant.Attack=.47f;
        Check(SentryTarget(eye,0,out var claw)==giant && claw==SentryAim(giant,true),
            "only lunging head enters portable range");
    }
    private static void Obstructions(){
        Clear();
        var turret=Wired();
        var h=Spawn(10,kind:AlienRules.Mantis);
        Check(SentryTarget(eye,0,out var hit,turret)==h && hit==SentryAim(h,false),"prefer visible chest");
        Panels.Add(new(5,Top:2.2f));
        Check(SentryTarget(eye,0,out hit,turret)==h && hit==SentryAim(h,true),"head above low cover");
        Panels.Add(new(6));
        Check(SentryTarget(eye,0,out _,turret)==null,"solid cover blocks both points");
        Panels.Clear();
        Panels.Add(new(.2f,turret));
        Check(SentryTarget(eye,0,out _,turret)==h,"ignore own turret");
        Check(SentryTarget(eye,0,out _)==null,"other emitter blocks");
        Check(SentryTarget(eye,0,out _,emitter:turret)==h,"ignore own portable emitter");
        Panels.Add(new(.4f,new Thing()));
        Check(SentryTarget(eye,0,out _,turret)==null,"crew just behind emitter blocks");
        // The real barrel is offset left when aiming along positive Z.
        foreach(float z in new[]{.5f,1.5f}){
            Panels.Clear();
            Panels.Add(new(z,Right:-.03f));
            Check(SentryTarget(eye,0,out _)==h && SentryTarget(eye,0,out _,turret)==null,
                  "obstructed barrel path at "+z);
        }
        Panels.Clear();
        AlienWaterHit.LiquidZ=3;
        Check(SentryTarget(eye,0,out _,turret)==null,"liquid intercept");
    }
    private static void Priorities(){
        Clear();
        var close=Spawn(10,4);
        var other=Spawn(12);
        Check(SentryTarget(eye,0,out _)==close,"closest idle hunter");
        Check(SentryTarget(eye,0,out _,tracked:other)==other,"lock survives small range difference");
        other.Health=AlienRules.ShotDamage;
        Check(SentryTarget(eye,0,out _)==other,"finish wounded contact");
        other.Health=100; other.Speed=9;
        Check(SentryTarget(eye,0,out _)==other,"charging contact");
        close.Howling=true;
        Check(SentryTarget(eye,0,out _,tracked:other)==close,"howler overrides running lock");
        other.Attack=.4f;
        Check(SentryTarget(eye,0,out _)==other,"immediate strike overrides caller");
        other.Attack=0; other.LeapPhase=.5f;
        Check(SentryTarget(eye,0,out _)==other,"leaping threat");
        Panels.Add(new(5,Left:-1,Right:1));
        Check(SentryTarget(eye,0,out _,tracked:other)==close,"blocked priority cannot hide visible target");
        close.Health=0;
        Check(SentryTarget(eye,0,out _,tracked:close)==null,"dead lock dropped");
        Panels.Clear();
        Check(SentryTarget(eye,0,out _,tracked:close)==other,"retarget after death");
    }
    private static void Cooldown(){
        Clear();
        var turret=Wired();
        Device.AllDevices.Add(turret);
        var first=Spawn(10,kind:AlienRules.Mantis);
        Panels.Add(new(5,Top:2.2f));
        NetworkManager.IsClient=true; ArcSentry.Tick(0,0); NetworkManager.IsClient=false;
        WorldManager.IsGamePaused=true; ArcSentry.Tick(0,0); WorldManager.IsGamePaused=false;
        ArcSentry.Tick(double.NaN,0);
        Check(Shots.Count==0 && Device.AllDevices.Scans==0,"paused, invalid or client ticks do nothing");
        ArcSentry.Tick(0,0);
        Check(Shots.Count==1 && Shots[0]==(turret.ReferenceId,first) &&
            ArcSentry.Locked(turret.ReferenceId,out bool head)==first && head,"first shot records exposed head");
        int initialRays=Rays;
        ArcSentry.Tick(.1,0);
        Check(Rays==initialRays,"no per-frame probes between scans");
        first.Burrow=1;
        ArcSentry.Tick(.21,0);
        Check(ArcSentry.Locked(turret.ReferenceId,out _)==null,"concealment ends lock");
        var second=Spawn(7);
        Panels.Clear();
        ArcSentry.Tick(.42,0);
        Check(Shots.Count==1 && ArcSentry.Locked(turret.ReferenceId,out head)==second && !head &&
              SentryKit.Following==turret,"track new target without bypassing cooldown");
        Panels.Add(new(4));
        ArcSentry.Tick(.63,0);
        Check(ArcSentry.Locked(turret.ReferenceId,out _)==null,"cover drops live lock");
        Panels.Clear();
        ArcSentry.Tick(.84,0);
        ArcSentry.Tick(.99,0);
        Check(Shots.Count==1 && Device.AllDevices.Scans==1,"no early shot or station-wide rescan");
        ArcSentry.Tick(1,0);
        Check(Shots.Count==2 && Shots[1].target==second,"fire at one second on new lock");
        turret.Powered=false;
        ArcSentry.Tick(2,0);
        Check(Shots.Count==2 && ArcSentry.Locked(turret.ReferenceId,out _)==null,"unpowered mount cannot fire");
        turret.Powered=true;
        ArcSentry.Tick(10,0);
        Check(Shots.Count==3,"no catch-up burst after time skip");
        ArcSentry.Reset();
        Check(ArcSentry.Locked(turret.ReferenceId,out _)==null,"world reset clears locks");
    }
    private static void Portable(){
        Clear();
        var b=new Beacon{ReferenceId=19,PrefabName=ArcSentry.Id,CenterPosition=new(0,1,0)};
        b.Battery.ParentSlot=b.BatterySlot;
        b.Battery.PowerStored=1200;
        ITrackable.Trackables.Add(b);
        Spawn(8);
        Panels.Add(new(.1f,b));
        Panels.Add(new(3));
        ArcSentry.Tick(0,0);
        Check(Shots.Count==0 && b.Battery.PowerStored==1200,"no energy spent on blocked shot");
        Panels.RemoveAt(1);
        ArcSentry.Tick(.21,0);
        ArcSentry.Tick(.5,0);
        Check(Shots.Count==1 && b.Battery.PowerStored==600 && b.Battery.Updates==1,
            "portable ignores itself and spends 600 J once");
        ArcSentry.Tick(1.1,0);
        Check(Shots.Count==1,"refresh cannot bypass individual cooldown");
        ArcSentry.Tick(1.21,0);
        ArcSentry.Tick(2.3,0);
        Check(Shots.Count==2 && b.Battery.PowerStored==0 && b.Battery.Updates==2,"empty cell cannot fire");
    }
    private static void Guard(){
        Clear();
        var guard=Wired();
        guard.PrefabName=SentryKit.GuardName;
        Device.AllDevices.Add(guard);
        var off=Spawn(5,3);
        var behind=Spawn(0,-3);
        var far=Spawn(0,12.1f);
        Check(SentryTarget(eye,0,out _,guard)==null && Rays==0,"guard front sector and range");
        var h=Spawn(2,8);
        Check(SentryTarget(eye,0,out _,guard)==h,"guard covers visible hunter");
        Panels.Add(new(1));
        guard.Ammo=10;
        ArcSentry.Tick(0,0);
        Check(h.Health==100 && guard.Ammo==10,"cover conserves guard rounds");
        Panels.Clear();
        NetworkManager.IsClient=true;
        ArcSentry.Tick(.21,0);
        NetworkManager.IsClient=false;
        guard.Powered=false;
        ArcSentry.Tick(.22,0);
        guard.Powered=true;
        Check(h.Health==100 && guard.Ammo==10,"no guard fire on client or without power");
        for(int n=0;n<4;n++)
        {
            ArcSentry.Tick(.5+n*.21,0);
            Check(h.Health==75-25*n && guard.Ammo==9-n,"guard round "+n);
        }
        Check(AlienTracers.Traces==4 && Shots.Count==0,"one tracer per round, no arc attack");
        var flyer=Spawn(1,7,AlienRules.Flyer);
        int before=flyer.Health;
        ArcSentry.Tick(5.12,0);
        Check(flyer.Health==before && guard.Ammo==6,"no early shot at new flyer target");
        ArcSentry.Tick(5.14,0);
        Check(flyer.Health==before-25 && guard.Ammo==5,"acquire flyer after four seconds");
        guard.Ammo=0;
        ArcSentry.Tick(5.4,0);
        Check(AlienTracers.Traces==5 && flyer.Health==before-25,"no fire on empty");
        Check(off.Health==100 && behind.Health==100 && far.Health==100,"never fired outside arc");
    }
    private static void Elevation(){
        foreach(string gun in new[]{SentryKit.StructureName,SentryKit.GuardName})
        foreach(bool up in new[]{false,true}){
            Clear();
            var turret=Wired();
            turret.PrefabName=gun;
            var pivot=new Vector3(0,9,0);
            turret.ThingTransform.position=pivot-SentryKit.Pivot;
            var h=Spawn(1f,kind:up?AlienRules.Flyer:AlienRules.Stalker);
            h.Feet=new(up?2f:5f,up?16f:1f,1f);
            Check(SentryTarget(pivot,0,out var hit,turret)==h,gun+" acquires high and low contacts");
            var (tip,bore,_)=SentryKit.TestPose(turret,hit);
            var delta=hit-tip;
            Check((delta/delta.magnitude-bore).sqrMagnitude<.000001f,gun+" muzzle faces selected hit");
            Check(up ? bore.y>.90f : bore.y<-.7f,gun+" travel exceeds the old elevation stops");
            var vertical=pivot+Vector3.up*(up?10f:-10f);
            var (_,axis,_)=SentryKit.TestPose(turret,vertical);
            Check(Math.Abs(axis.y-MathF.Sin((up?85f:-60f)/Mathf.Rad2Deg))<.0001f,gun+" elevation stop");
            Panels.Add(new(.5f));
            Check(SentryTarget(pivot,0,out _,turret)==null,gun+" cover still blocks steep aim");
            for(int n=0;n<=20;n++){
                var aim=pivot+new Vector3(.6f,-.5f*n,0);
                var (_,_,bottom)=SentryKit.TestPose(turret,aim);
                Check(bottom.y>turret.ThingTransform.position.y-.795f,gun+" lower barrel clears the base");
            }
        }
    }
    private static void Strip(){
        Clear();
        var strip=new Device{ReferenceId=24,PrefabName=SentryKit.StripName};
        strip.ThingTransform.position=eye;
        Device.AllDevices.Add(strip);
        var runner=Spawn(-1.2f);
        var flight=Spawn(0,0,AlienRules.Flyer);
        var leaping=Spawn(0);leaping.LeapPhase=.7f;
        var hidden=Spawn(0);hidden.Burrow=1;
        var off=Spawn(-1.2f,1.01f);
        var above=Spawn(0); above.Feet=new(0,3,0);
        NetworkManager.IsClient=true;
        var still=Spawn(0);
        ArcSentry.Tick(0,0);
        Check(still.Health==100,"client cannot trigger");
        NetworkManager.IsClient=false;
        ArcSentry.Tick(0,0);
        Check(still.Health==90 && still.ShockUntil==2 && AlienLink.Arcs==1,"touch shocks once");
        runner.Feet=new(0,1,1.2f);
        off.Feet=new(1.01f,1,1.2f);
        ArcSentry.Tick(.21,0);
        Check(runner.Health==90 && runner.ShockUntil==2.21 && AlienLink.Arcs==2,"sprint sweeps plate");
        Check(off.Health==100 && above.Health==100 && leaping.Health==100 &&
              hidden.Health==100 && flight.Health==AlienRules.Health(AlienRules.Flyer),"dry grounded contacts only");
        runner.Feet=new(0,1,-1.2f);
        ArcSentry.Tick(.43,0);
        Check(runner.Health==90,"cannot stack while slowed");
        ArcSentry.Tick(3,0);
        Check(still.Health==90,"no repeat while standing on strip");
        runner.Feet=new(0,1,1.2f);
        ArcSentry.Tick(3.21,0);
        Check(runner.Health==80,"second valid crossing");
        var late=Spawn(0);
        ArcSentry.Tick(3.42,1.1f);
        Check(late.Health==100,"submerged strip");
        strip.OnOff=false;
        ArcSentry.Tick(3.63,0);
        Check(late.Health==100,"disabled strip");
        strip.OnOff=true;
        ArcSentry.Tick(3.84,0);
        Check(late.Health==90,"strip rearmed");

        Clear();
        Device.AllDevices.Add(strip);
        AlienHunter retreat=Spawn(-1), vanished=Spawn(-1,.2f), sprint=Spawn(-1,-.2f);
        ArcSentry.Tick(0,0);
        retreat.Feet=new(0,1,1);
        vanished.Feet=new(.2f,1,1); vanished.Serial+=100;
        Panels.Add(new(.5f));
        ArcSentry.Tick(.21,0);
        Check(retreat.Health==100 && AlienLink.Arcs==0,"shock cannot propagate through cover");
        Panels.Clear();
        vanished.Feet=new(.2f,1,-1); vanished.Serial+=100;
        ArcSentry.Tick(.42,0);
        Check(vanished.Health==100,"slot reuse cannot manufacture a crossing");
        sprint.Feet=new(-.2f,1,1);
        ArcSentry.Tick(2,0);
        Check(sprint.Health==100,"no swept shock after time skip");
        sprint.Feet=new(-.2f,1,-1);
        AlienWaterHit.LiquidZ=.15f;
        retreat.Feet=new(0,1,-1);
        ArcSentry.Tick(2.21,0);
        sprint.Feet=new(-.2f,1,1);
        var dry=Spawn(0);
        ArcSentry.Tick(2.42,0);
        Check(dry.Health==90 && sprint.Health==90,"one shock while dry");
        retreat.Feet=new(0,1,1);
        ArcSentry.Tick(4.5,0);
        retreat.Feet=new(0,1,-1);
        ArcSentry.Tick(5.5,0);
        retreat.Feet=new(0,1,1);
        ArcSentry.Tick(5.71,0);
        Check(retreat.Health==90,"liquid blocks swept discharge");
    }
    private static void Main(){
        for(int n=0;n<=2;n++){
            Research.Ranks[18]=n;
            Check(GuardRange==12+3*n && WiredRange==32+8*n,"wired ranges at rank "+n);
        }
        Research.Ranks[18]=0;
        Eligibility();
        Obstructions();
        Priorities();
        Cooldown();
        Portable();
        Guard();
        Elevation();
        Strip();
        Console.WriteLine($"PASS {checks} sentry checks.");
    }
}
