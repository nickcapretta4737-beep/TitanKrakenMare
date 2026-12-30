using UnityEngine;

namespace KrakenMare;

internal static partial class Program
{
    private static int checks,failed;
    private static double clock=100;
    private static readonly bool Trace=Environment.GetEnvironmentVariable("TRACE_HUNTER")=="1";

    private static void Check(bool ok,string name)
    {
        checks++;
        if(ok)return;
        Console.WriteLine($"FAIL {name}");
        failed++;
    }

    private static void Tick(AlienHunter h,float dt)
    {
        Titan.SurfaceTime=clock+=dt;
        var hunt=new AlienDirector.Hunt(0,clock);
        var prior=h.Feet;
        int before=AlienTerrain.Probes;
        if(!h.Think(clock,dt,0f,in hunt))throw new Exception($"Hunter despawned near {prior}.");
        if(!AlienTerrain.Dry(h.Feet,0))throw new Exception($"Hunter entered the sea at {h.Feet}.");
        if(Trace && ((prior-h.Feet).sqrMagnitude>.0001f || before+30<AlienTerrain.Probes))
            Console.WriteLine($"{clock:F2} {h.Feet} speed {h.Speed:F1} probes {AlienTerrain.Probes-before} howl {h.Howling}");
    }

    private static void Connected(Access access,float dt,int rank,float offset,int kind=AlienRules.Stalker,bool hint=false)
    {
        AlienTerrain.Reset(access,offset,hint);
        string label=$"{access} dt={dt}, rank={rank}, x={offset}, kind={kind}";
        if(Trace)Console.WriteLine(label);
        var h=AlienDirector.Start(new(0,1,-3.2f),rank,kind);
        bool ascending=false,deck=false,unsupported=false;
        double end=clock+(hint?18:12);
        while(clock<end && AlienDirector.Claws==0)
        {
            Tick(h,dt);
            var p=h.Feet;
            if(p.y>1.05f && p.y<2.95f)ascending=true;
            if(p.y>=2.99f && p.z>=2f)deck=true;
            if(access!=Access.Ledge && p.z>.001f && p.z<1.999f && Math.Abs(p.x-offset)>1.001f)unsupported=true;
        }
        Check(ascending,$"{label} traverses intermediate heights");
        Check(!unsupported,$"{label} stays on supported path");
        Check(deck && AlienDirector.Claws>0,$"{label} reaches deck and attacks player. Last position {h.Feet}");
        if(hint)Check(AlienTerrain.Hints>0,$"{label} considers distant entry");
    }

    private static void Stranded(float dt)
    {
        AlienTerrain.Reset(Access.None,0);
        var h=AlienDirector.Start(new(0,1,-2f),0,AlienRules.Stalker);
        bool howled=false;
        float sideways=0;
        double start=clock;
        while(clock<start+36)
        {
            var prior=h.Feet;
            Tick(h,dt);
            howled|=h.Howling;
            if(clock>=start+4)sideways+=Math.Abs(h.Feet.x-prior.x);
            if(h.Feet.z>.001f)throw new Exception($"Hunter crossed unsupported gap at {h.Feet}");
        }
        Check(howled && AlienDirector.Answered,$"dt={dt} unreachable base still triggers sustained howl");
        Check(sideways<2f,$"dt={dt} hunter settles at shore, lateral travel {sideways:F2} m");
        Check(AlienDirector.Claws==0,$"dt={dt} hunter cannot hit across water");
        // Restore a viable entrance after the call. Failed route caches must expire.
        AlienTerrain.Offset=4;
        AlienTerrain.Entrance=Access.Ramp;
        double end=clock+14;
        while(clock<end && AlienDirector.Claws==0)Tick(h,dt);
        Check(AlienDirector.Claws>0,$"dt={dt} hunter takes newly built ramp after howl");
    }

    private static void RemoveDeck(float dt)
    {
        AlienTerrain.Reset(Access.Ramp,4);
        var h=AlienDirector.Start(new(0,1,-2f),0,AlienRules.Stalker);
        double end=clock+12;
        bool crossed=false;
        while(clock<end)
        {
            Tick(h,dt);
            if(h.Feet.z>1.9f)AlienTerrain.MissingDeck=true;
            if(h.Feet.z>=4f)crossed=true;
        }
        Check(AlienTerrain.MissingDeck,$"dt={dt} reached upper landing before deck removal");
        Check(!crossed && AlienDirector.Claws==0,$"dt={dt} cannot follow stale path across removed floor");
    }

    private static void Bridge(float dt)
    {
        AlienTerrain.Reset(Access.Bridge,0);
        var h=AlienDirector.Start(new(0,3,-2f),0,AlienRules.Stalker);
        double end=clock+5;
        while(clock<end && h.Feet.z<.2f)Tick(h,dt);
        Check(h.Feet.z is >0 and <2,$"dt={dt} uses extended bridge");
        AlienTerrain.Fold=true;
        bool stranded=false;
        end=clock+7;
        while(clock<end)
        {
            Tick(h,dt);
            if(h.Feet.z>=0)stranded=true;
        }
        Check(!stranded && AlienDirector.Claws==0,$"dt={dt} retraction returns hunter to near bank");
        AlienTerrain.Fold=false;
        end=clock+12;
        while(clock<end && AlienDirector.Claws==0)Tick(h,dt);
        Check(AlienDirector.Claws>0,$"dt={dt} pursues after re-extension");
    }

    private static void Span(float dt,bool reverse,int kind)
    {
        AlienTerrain.Reset(Access.LongBridge,18.35f,true);
        var start=new Vector3(0,3,reverse?10:-2);
        var h=AlienDirector.Start(start,0,kind);
        var target=AlienDirector.Player.CenterPosition=new(0,3.9f,reverse?-3:11);
        var label=$"dt={dt} kind={kind} reverse={reverse}";
        Check(AlienTerrain.BridgeHint(start,target,0,null,out var a,out var b)!=0 &&
            (a.z>b.z)==reverse,label+" routes toward the correct side");
        AlienTerrain.Fold=true;
        Check(AlienTerrain.BridgeHint(start,target,0,null,out _,out _)==0,label+" folded span invalidates cached hint");
        AlienTerrain.Fold=false;
        bool crossed=false;
        double end=clock+18;
        while(clock<end && AlienDirector.Claws==0){
            Tick(h,dt);
            if(h.Feet.z is >3f and <5f && Math.Abs(h.Feet.x-AlienTerrain.Offset)<1f)crossed=true;
        }
        Check(crossed && AlienDirector.Claws>0,label+" reaches target over an offset eight metre bridge. Final "+h.Feet);
    }

    private static void MovingTarget(float dt)
    {
        AlienTerrain.Reset(Access.LongBridge,-17.65f,true);
        var h=AlienDirector.Start(new(0,3,-1),0,AlienRules.Stalker);
        double start=clock;
        while(clock<start+14 && h.Feet.z<8f){
            AlienDirector.Player.CenterPosition=new(5*MathF.Sin((float)(clock-start)*1.6f),3.9f,11f);
            Tick(h,dt);
        }
        Check(h.Feet.z>=8f,$"dt={dt} far bank strafing preserves a committed crossing. Final {h.Feet}");
    }

    private static void NoBase(float dt)
    {
        AlienTerrain.Reset(Access.None,0);
        var h=AlienDirector.Start(new(0,1,-2f),1,AlienRules.Stalker);
        AlienDirector.AtBase=false;
        float sideways=0;
        double start=clock;
        while(clock<start+12)
        {
            var prior=h.Feet;
            Tick(h,dt);
            if(clock>=start+4)sideways+=Math.Abs(h.Feet.x-prior.x);
        }
        Check(sideways<2f,$"dt={dt} no accessible route and no base, lateral travel {sideways:F2} m");
    }

    private static void ImpassableWall(float dt)
    {
        AlienTerrain.Reset(Access.Wall,0);
        var h=AlienDirector.Start(new(0,1,-1.3f),0,AlienRules.Stalker);
        bool passed=false;
        double end=clock+40;
        while(clock<end)
        {
            Tick(h,dt);
            if(h.Feet.z>=0)passed=true;
        }
        Check(!passed && AlienDirector.Claws==0,$"dt={dt} solid wall blocks pursuit");
        Check(AlienDirector.Answered && AlienTerrain.FrameDamage>0,$"dt={dt} siege howl and wall damage remain");
    }

    private static void Elbow(float dt)
    {
        AlienTerrain.Reset(Access.Elbow,4,true);
        var h=AlienDirector.Start(new(0,1,-3f),0,AlienRules.Stalker);
        AlienDirector.Player.CenterPosition=new(20,5.9f,16);
        bool corner=false, upper=false;
        double end=clock+25;
        while(clock<end && AlienDirector.Claws==0)
        {
            Tick(h,dt);
            var p=h.Feet;
            corner|=p.z>14.5f && p.x<5.5f;
            upper|=p.x>16 && p.y>3.3f;
        }
        Check(corner && upper && AlienDirector.Claws>0,$"dt={dt} follows two-metre wide elbow between two flights. Last {h.Feet}");
    }

    private static void Pack(float dt)
    {
        AlienTerrain.Reset(Access.Steps,4,true);
        var pack=new AlienHunter[5];
        pack[0]=AlienDirector.Start(new(0,1,-3),0,AlienRules.Stalker);
        for(int i=1;i<pack.Length;i++)
            pack[i]=AlienDirector.Add(new(AlienRules.Lane(i)*1.75f,1,-4),i,AlienRules.Stalker);
        double end=clock+18;
        while(clock<end)
        {
            Titan.SurfaceTime=clock+=dt;
            var hunt=new AlienDirector.Hunt(0,clock);
            foreach(var h in pack)
                if(!h.Think(clock,dt,0,in hunt))throw new Exception("Lost pack member on supported stairs");
        }
        Check(AlienDirector.Claws>0 && pack.All(h=>h.Feet.z>2f && h.Feet.y>2.95f),
            $"dt={dt} five pack members take one staircase. Final {string.Join(", ",pack.Select(h=>h.Feet.ToString()))}");
    }

    private static void NewGoal(float dt)
    {
        AlienTerrain.Reset(Access.Ramp,18,true);
        var h=AlienDirector.Start(new(0,1,-3f),0,AlienRules.Stalker);
        double end=clock+8;
        while(clock<end && AlienTerrain.Hints==0)Tick(h,dt);
        Check(AlienTerrain.Hints>0,"Planned a route before goal change");
        AlienDirector.Player.CenterPosition=new(-6,1.9f,-1);
        end=clock+4;
        while(clock<end && AlienDirector.Claws==0)Tick(h,dt);
        Check(AlienDirector.Claws>0 && h.Feet.x<-4f,$"dt={dt} retargets moving player instead of pursuing abandoned hint");
    }

    private static void HintLifetime()
    {
        AlienTerrain.Reset(Access.Ramp,18,true);
        var start=new Vector3(0f,1f,-.28f);
        var target=new Vector3(0f,3.9f,8f);
        Check(AlienTerrain.ApproachHint(start,target,0,out var hint) && Math.Abs(hint.x-18f)<.01f,
            "A dry route to the stair foot survives water along the direct line to its centre");
        int scans=AlienTerrain.Hints;
        AlienTerrain.Entrance=Access.None;
        Check(!AlienTerrain.ApproachHint(start,target,0,out _) && AlienTerrain.Hints==scans,
            "A cached stair centre cannot guide the pack onto a missing staircase");
    }

    private static int Main()
    {
        BehaviorChecks();
        HintLifetime();
        foreach(float dt in new[]{.05f,.1f})
        {
            Connected(Access.Ramp,dt,0,4);
            Connected(Access.Steps,dt,1,-4);
            Connected(Access.Ramp,dt,2,4,AlienRules.Mantis);
            Connected(Access.Ledge,dt,0,0);
            Connected(Access.Ramp,dt,0,18,hint:true);
            Connected(Access.Steps,dt,0,4,AlienRules.Burrower,hint:true);
            Stranded(dt);
            RemoveDeck(dt);
            Bridge(dt);
            MovingTarget(dt);
            foreach(bool reverse in new[]{false,true})
                foreach(int kind in new[]{AlienRules.Stalker,AlienRules.Mantis,AlienRules.Burrower})
                    Span(dt,reverse,kind);
            NoBase(dt);
            ImpassableWall(dt);
            Pack(dt);
            Elbow(dt);
            NewGoal(dt);
            FlightChecks(dt);
        }
        Console.WriteLine($"Hunter routing checks: {checks-failed}/{checks} passed.");
        return failed==0 ? 0 : 1;
    }
}
