using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private static bool answered,atBase;
    private static long baseOwner;
    private static double baseCheck;
    private static Vector3 basePoint;

    internal static bool ObserverNearby(Vector3 feet)
    {
        foreach(var player in Human.AllHumans)
            if(player && !player.IsCursor && !player.IsDead && !player.IsBeingDestroyed &&
               (player.IsLocalPlayer || player.OrganBrain?.IsOnline==true) &&
               (player.CenterPosition-feet).sqrMagnitude<145f*145f)return true;
        return false;
    }

    // Sample the occupied building once per pack. An open deck or an
    // unfinished outpost counts, even if no valid room has formed yet.
    private static bool BaseAt(Human player,double now)
    {
        var p=player.CenterPosition;
        if(baseOwner==player.ReferenceId && now<baseCheck && (basePoint-p).sqrMagnitude<4f)return atBase;
        baseOwner=player.ReferenceId;
        basePoint=p;
        baseCheck=now+.6d;
        var grid=GridController.World;
        if(RoomController.IsRoomValid(grid.RoomController.GetRoom(new WorldGrid(p))))return atBase=true;
        for(int y=-2;y<=0;y++)
        for(int x=-1;x<=1;x++)
        for(int z=-1;z<=1;z++){
            var cell=grid.GetCell(new WorldGrid(p+new Vector3(2*x,2*y,2*z)));
            if(cell==null)continue;
            foreach(var part in cell.AllStructures)
                if(AlienTerrain.Footing(part))return atBase=true;
        }
        return atBase=false;
    }

    internal static bool Answered=>answered;
    internal static bool SkyAnswered {get;private set;}

    // The host remembers confirmed deaths even after a body settles and
    // expires. Empty slots can also mean despawns or absent survey hunters.
    private enum CallState : byte { Silent, Howling, Finished, CallingSky }
    private static CallState packCall;
    private static int packKills;
    private static AlienHunter caller;
    private static int interrupted;
    private static double replaceAt;

    private static void ResetSiege()
    {
        answered=false;
        SkyAnswered=false;
        packCall=CallState.Silent;
        packKills=0;
        caller=null;
        interrupted=0;
        replaceAt=0;
    }

    internal static bool ReserveCall(AlienHunter hunter,double now)
    {
        if(AssaultReserved || Withdrawing || now<replaceAt || interrupted>=2 ||
           hunter.Rank>=AlienRules.PackWidth || animals[hunter.Rank]!=hunter)return false;
        if(caller!=null && caller!=hunter && caller.Health>0 && caller.Howling)return false;
        caller=hunter;
        if(packCall==CallState.Silent)packCall=CallState.Howling;
        return true;
    }

    internal static void InterruptCall(AlienHunter hunter,double now)
    {
        if(hunter!=caller)return;
        caller=null;
        replaceAt=now+AlienRules.ReplacementDelay;
        if(!answered && !SkyAnswered && ++interrupted>=2)OrderRetreat();
    }

    private static void PackDeath(AlienHunter victim,long shooter)
    {
        if(AssaultActive){AssaultDeath(victim);return;}
        if(victim.Howling && victim==caller && !SkyAnswered)InterruptCall(victim,previous);
        // Survey visitors reuse regular ranks. Only count actual pack members.
        int rank=victim.Rank;
        if(victim.Kind==AlienRules.Burrower || rank>=AlienRules.PackWidth ||
           animals[rank]!=victim || victim.Health!=0)return;
        packKills|=1<<rank;
        if(answered || packCall!=CallState.Howling ||
           packKills!=(1<<AlienRules.PackSize(victim.Kind))-1)return;
        packCall=CallState.Finished;
        AlienLink.HowlVictory(victim.Feet,shooter);
    }

    // A single server-side reservation, shared by the entire pack. Never
    // spawn beyond the caller across a defended gap, or in the target room.
    internal static void Answer(AlienHunter caller,Vector3 toward,float sea,double now,int attemptIndex)
    {
        const int slot=AlienRules.PackWidth, kind=AlienRules.Burrower;
        if(answered || animals[slot]!=null || caller.Kind==kind || caller.Health<=0 || !caller.Howling)return;
        // Keep the call active. Surviving callers can draw one Rifthawk
        // after a full minute. The ground reinforcement keeps its own slot.
        packCall=CallState.CallingSky;
        if(LiveRoom()==0)return;
        for(int n=0;n<12;n++){
            int roll=AlienRules.Roll(WorldManager.Seed,caller.Serial,attemptIndex*19+n);
            float distance=5f+roll%14;
            var back=Quaternion.Euler(0f,roll/31%157-78f,0f)*-toward;
            var origin=caller.Feet+back*distance+Vector3.up*6f;
            if(!AlienTerrain.Ground(origin,14f,sea,out var site,out var part) || part ||
               Closest(site,5f) || !AlienTerrain.SpawnSite(site,kind,caller.Feet,sea,false) ||
               AlienTerrain.RetractedBetween(site,caller.Feet))continue;
            bool crowded=false;
            foreach(var h in animals)if(h!=null && (site-h.Feet).sqrMagnitude<4f){crowded=true;break;}
            if(crowded)continue;
            animals[slot]=new AlienHunter(kind,NextSerial(),site,-back,now,slot){AlertUntil=now+12d};
            positions[slot]=site;
            directions[slot]=-back;
            answered=true;
            replication=0d;
            return;
        }
    }

    internal static void AnswerSky(AlienHunter caller,Vector3 toward,double now)
    {
        const int slot=AlienRules.FlyerSlot;
        if(SkyAnswered || animals[slot]!=null || caller.Health<=0 || !caller.Howling ||
           caller.Rank>=AlienRules.PackWidth || animals[caller.Rank]!=caller)return;
        for(int i=0;i<7;i++){
            var dir=Quaternion.Euler(0,i*51f,0)*toward;
            var start=caller.Feet+Vector3.up*12f-dir*21f;
            if(Closest(start,10f) || !AlienTerrain.ClearBody(start,AlienRules.Flyer,null) ||
               AlienTerrain.Blocked(start+Vector3.up*10f,start,out _,out _))continue;
            var bird=new AlienHunter(AlienRules.Flyer,NextSerial(),start,dir,now,slot){
                Burrow=0,AlertUntil=now+12d
            };
            animals[slot]=bird;
            positions[slot]=start;
            directions[slot]=dir;
            SkyAnswered=true;
            packCall=CallState.Finished;
            replication=0;
            return;
        }
    }
}

internal sealed partial class AlienHunter
{
    internal bool Howling;
    private double beganCall,progress,nextAnswer;
    private double savedCallAge=-1d;
    private float bestRange;
    private long quarry;
    private int summonTries;
    private Vector3 callingToward;

    private void StopCall()
    {
        Howling=false;
        savedCallAge=-1d;
        beganCall=nextAnswer=0;
        summonTries=0;
    }

    // Only call after route checks. A short clear stride toward a dead end
    // no longer interrupts the howl. Pursue keeps looking for a reopened path.
    private bool Perimeter(Human target,float range,Vector3 direction,bool wall,bool siege,float sea,double now,float dt)
    {
        // The host may wait for a player to reconnect after loading. Resume
        // at the first actual pursuit tick, with all normal interrupt checks.
        if(savedCallAge>=0d){
            beganCall=now-savedCallAge;
            progress=now;
            savedCallAge=-1d;
        }
        if(quarry!=target.ReferenceId || progress==0 || range<bestRange-1f || range>bestRange+5f){
            StopCall();
            quarry=target.ReferenceId;
            progress=now;
            bestRange=range;
        }
        if(!siege || range>90f || Kind>=AlienRules.Burrower || AlienDirector.SkyAnswered ||
           (!wall && !Howling && now-progress<3d && (blockedSince==0 || now-blockedSince<.75d))){
            StopCall();
            return false;
        }
        if(!AlienDirector.ReserveCall(this,now)){
            StopCall();
            return false;
        }
        if(!Howling || Vector3.Dot(callingToward,direction)<.55f){
            beganCall=now;
            callingToward=direction;
            summonTries=0;
            Howling=true;
        }
        Speed=0;
        Face(direction,dt);
        if(now-beganCall>=AlienRules.FlyerHowlSeconds && now>=nextAnswer){
            nextAnswer=now+1d;
            AlienDirector.AnswerSky(this,direction,now);
            if(AlienDirector.SkyAnswered)StopCall();
            else if(now-beganCall>=AlienRules.FlyerHowlSeconds+3d){
                AlienDirector.InterruptCall(this,now);
                StopCall();
            }
        }else if(!AlienDirector.Answered && summonTries<3 && now-beganCall>=AlienRules.HowlSeconds && now>=nextAnswer){
            nextAnswer=now+1d;
            AlienDirector.Answer(this,direction,sea,now,summonTries++);
        }
        // A blocked hunter can keep clawing a reachable wall between calls.
        return !wall || !AlienDirector.Answered && summonTries<3;
    }
}
