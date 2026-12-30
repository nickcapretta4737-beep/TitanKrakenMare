using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private const int Count=AlienRules.SnapshotSlots;
    private static readonly AlienHunter[] animals=new AlienHunter[Count];
    private static readonly AlienVisuals[] models=new AlienVisuals[Count];
    private static readonly int[] seenWound=new int[Count];
    private static readonly double[] received=new double[Count];
    private static readonly Vector3[] positions=new Vector3[Count],directions=new Vector3[Count];
    private static readonly List<Human> listeners=new();
    private static readonly LightningPlayerProtection cabins=new();
    private static OrbitalSimulation world;
    private static int lastWindow=-1, activeWindow=-1, attempt;
    private static double surfaceAge=AlienRules.WaitingForCrew;
    private static double previous=-1, simulation=-1, replication, survey, waitForCrew, nextHunt;
    private static bool warned;
    internal static bool Nearby {get;private set;}
    internal static bool HowlingNearby {get;private set;}

    internal static bool TakeHowlVictory(Human listener) =>
        listener && AlienLink.TakeHowlVictory(listener.ReferenceId,listener.CenterPosition);

    internal static void Warn(Exception error)
    {
        if(warned)return;
        warned=true;
        Debug.LogWarning("Titan wildlife update skipped. "+error);
    }

    private static void Clear(int i)
    {
        animals[i]=null;
        ClearView(i);
    }

    private static void ClearView(int i)
    {
        AlienCalls.Clear(i);
        seenWound[i]=0;
        playback[i]=default;
        received[i]=0;
        var visual=models[i];
        models[i]=null;
        visual?.Dispose();
    }

    internal static void Reset()
    {
        ClearHunt();
        surfaceAge=AlienRules.WaitingForCrew;
        previous=-1;
        world=null;
    }

    private static void ClearHunt(bool notify=false,bool sameWorld=false)
    {
        Summons=default;
        paintedSpit=0;
        for(int i=0;i<Count;i++){
            if(notify && animals[i]!=null)AlienLink.Send(i,null);
            Clear(i);
        }
        AlienLink.Reset();
        AlienGrinder.Reset();
        HunterSnare.Reset();
        listeners.Clear();
        Array.Clear(recent,0,recent.Length);
        cabins.Reset();
        hitsTaken.Clear();
        lastWindow=activeWindow=-1;
        attempt=0;
        simulation=-1;
        nextHunt=0;
        replication=survey=waitForCrew=0;
        HowlingNearby=Nearby=warned=false;
        ResetSiege();
        ResetTracking();
        ResetAssault(sameWorld);
        ResetWatch(sameWorld);
        baseCheck=0;
        baseOwner=0;
    }

    // Arrival is distinct from target eligibility. Opening the first pod
    // counts even if the pilot remains seated. Direct spawns count on the
    // surface too, including inside a shelter or in the sea.
    private static bool CrewLanded()
    {
        foreach(var h in Human.AllHumans){
            if(!h || h.ReferenceId<=0 || h.IsDead || h.IsBeingDestroyed || h.IsCursor ||
               (!h.IsLocalPlayer && h.OrganBrain?.IsOnline!=true))continue;
            if(h.ParentSlot?.Parent is LanderCapsule capsule){
                if(capsule.IsOpen && !capsule.IsDescending)return true;
                continue;
            }
            if(h.ParentSlot==null && h.GridController==GridController.World &&
               WorldManager.HasGravityAtHeight(h.Position.y) && !Cell.IsInCrewModule(h.Cell,out _))return true;
        }
        return false;
    }

    internal static bool Available(Human h,float sea) =>
        h && h.ReferenceId>0 && !h.IsDead && !h.IsBeingDestroyed && !h.IsCursor &&
        h.State==EntityState.Alive && !h.IsSleeping && h.ParentSlot==null && h.GridController==GridController.World &&
        (h.IsLocalPlayer || h.OrganBrain?.IsOnline==true) && !cabins.Protected(h) &&
        h.CenterPosition.y>sea && h.CenterPosition.y<sea+450f && WorldManager.HasGravityAtHeight(h.CenterPosition.y) &&
        AlienTerrain.Dry(h.CenterPosition,sea);

    internal static Human Closest(Vector3 point,float distance)
    {
        Human best=null;
        float square=distance*distance;
        foreach(var h in listeners){
            if(!h || h.IsDead || h.IsBeingDestroyed)continue;
            float d=(h.CenterPosition-point).sqrMagnitude;
            if(d>=square)continue;
            square=d;best=h;
        }
        return best;
    }

    private static bool SpawnPack(Human player,int slot,int window,int kind,double now,float sea,bool roaming)
    {
        Vector3 basePoint=player.CenterPosition;
        Vector3 gaze=player.CharacterRotationY ? player.CharacterRotationY.forward : player.Forward;
        gaze.y=0;
        gaze=gaze.sqrMagnitude>.1f ? gaze.normalized : Vector3.forward;
        // Give the first encounter and most later hunts a chance to be seen
        // emerging. Some still stalk from behind. Search all headings again
        // at shorter and longer ranges for headlands and built-up shelters.
        bool flying=!player.Grounded;
        bool inView=flying || roaming || lastWindow<0 || AlienRules.Roll(WorldManager.Seed,window,377)%3!=0;
        float clearance=roaming ? AlienRules.PatrolClearance : AlienRules.HuntClearance;
        int stream=roaming?1731+(int)(now/7d):47;
        for(int n=0;n<(roaming?18:24);n++){
            int value=AlienRules.Roll(WorldManager.Seed,window,stream+attempt*83+slot*24+n);
            int arc=roaming ? (n+2)%8 : n%8;
            float turn=(inView ? 0f : 180f)+((arc&1)==0 ? -arc/2 : (arc+1)/2)*45f+value%35-17f;
            if(roaming && (n<6 || n>=14))turn=(value%73)-36;
            Vector3 direction=Quaternion.Euler(0f,turn,0f)*gaze;
            int sample=value/193;
            // Look for a visible patrol just outside detection range, then a
            // nearby bank. Offshore observers can still see distant land.
            int range=roaming
                ? n<6 ? 87+sample%26 : n<14 ? 55+sample%31 : 130+sample%141
                : n<8 ? 55+sample%21 : n<16 ? 35+sample%16 : 76+sample%15;
            Vector3 from=basePoint+direction*range;
            from.y=Mathf.Min(VoxelConstants.Size-1f,basePoint.y+38f);
            float reach=roaming ? 318f : flying ? 138f : 85f;
            if(!AlienTerrain.Ground(from,reach,sea,out var feet,out var part) || part ||
                (!roaming && Mathf.Abs(feet.y-basePoint.y)>(flying?100f:24f)) ||
                (roaming && (feet-basePoint).sqrMagnitude>280f*280f) ||
                Closest(feet,clearance) ||
                !AlienTerrain.SpawnSite(feet,kind,basePoint,sea,roaming))continue;
            // A patrol across the water must have an actual line of sight.
            // Allow a connected hunt to approach an enclosed base instead.
            if((roaming || inView && n<8) && AlienTerrain.Blocked(basePoint+Vector3.up*.55f,
                feet+Vector3.up*(AlienRules.Height(kind)*.78f),out _,out _))continue;
            Vector3 facing=roaming ? Quaternion.Euler(0,(value&1)==0?72:-72,0)*-direction : -direction;
            if(PlacePack(slot,kind,feet,facing,now,sea,roaming,clearance))return true;
        }
        return false;
    }

    private static void Survey(int window,double now,float sea)
    {
        int seed=WorldManager.Seed;
        survey=now+(listeners.Count==0 ? 1.5d : 6d);
        if(listeners.Count==0)return;
        int first=(AlienRules.Roll(seed,window,1)%listeners.Count+attempt%listeners.Count)%listeners.Count;
        // Try both modes before giving up on this listener. An inlet can
        // block a dry approach, and an exposed ridge can hide all patrols.
        // Only a fully placed pack consumes the shared encounter.
        int kind=AlienRules.Species(AlienRules.Roll(seed,window,5)%100);
        bool roaming=!nightHunt && AlienRules.Roll(seed,window,371)%2==0;
        bool placed=SpawnPack(listeners[first],0,window,kind,now,sea,roaming) ||
            SpawnPack(listeners[first],0,window,kind,now,sea,!roaming);
        attempt++;
        if(!placed)return;
        ResetTracking();
        ambientAlive=true;
        lastWindow=window;
        nextHunt=now+AlienRules.Interval(seed,window);
    }

    private static void GatherListeners(float sea)
    {
        listeners.Clear();
        foreach(var h in Human.AllHumans)if(Available(h,sea))listeners.Add(h);
    }

    private static void Simulate(int window,double now,float sea,int day)
    {
        double elapsed=now-simulation;
        if(simulation>=0 && elapsed<.05)return;
        float dt=simulation<0 ? .05f : Mathf.Min(.1f,(float)elapsed);
        simulation=now;
        TickWatch(now,day);
        bool busy=false, live=false;
        foreach(var h in animals)if(h!=null){busy=true;if(h.Health>0){live=true;break;}}
        bool reserved=TickAssault(now,day,sea,busy);
        // More pursuit packs at night, still limited by body slots, surveys,
        // the six-minute recovery and the full day of peace after a defense.
        double due=nightHunt ? nextHunt-210d : nextHunt;
        bool search=!reserved && now>=survey && AlienRules.Due(window,lastWindow,now,due,busy)
            && !SurveyActive();
        if(!busy && !search)return;
        if(live || search || animals[AlienRules.FlyerSlot] is {AcidId:>0})GatherListeners(sea);
        else listeners.Clear();
        if(live && listeners.Count==0 && now<waitForCrew)return;
        waitForCrew=0;
        bool send=now>=replication;
        if(send)replication=now+.095;
        if(search)Survey(window,now,sea);
        var hunt=new Hunt(0,now);
        for(int i=0;i<Count;i++){
            var h=animals[i];
            if(h==null)continue;
            // Harvesting clears the mesh immediately without opening a new
            // spawn slot. Older saves paid out while the hunter was dying.
            if(h.Health<=0 && h.CorpseState!=1){
                if(now-h.Died>=AlienRules.BodyLifetime)Clear(i);
                continue;
            }
            // Keep the short collapse at normal frame rate. A settled body
            // needs only a slow heartbeat for late joins and the 3 s timeout.
            bool settled=h.Health<=0 && h.Death>=1f && h.AcidId<=0;
            if(settled && now<h.NextBodyUpdate && now-h.Died<AlienRules.BodyLifetime)continue;
            bool keep=false;
            var start=h.Feet;
            try{
                // Different survey sites can be kilometres apart.
                var pursuit=i<Width || h.Health<=0 ? hunt : new Hunt(i,now);
                keep=h.Kind==AlienRules.Flyer ? h.Flight(now,dt,sea,pursuit.Target) : h.Think(now,dt,sea,in pursuit);
            }catch(Exception ex){Warn(ex);}
            if(!keep){Clear(i);AlienLink.Send(i,null);}
            else{
                if(h.Speed>0 && h.LeapPhase==0)h.Gait=(h.Gait+(h.Feet-start).magnitude/AlienVisuals.StrideLength(h.Kind,h.Speed))%4096f;
                Record(i,h,now);
                if(!GameManager.IsBatchMode)playback[i].Update(h,now);
                if(send || settled)AlienLink.Send(i,h);
                if(h.Health<=0 && now>=h.NextBodyUpdate)h.NextBodyUpdate=now+1d;
            }
        }
        HunterSnare.Hunt(now,animals,listeners);
        if(ambientAlive && !LivingPack()){
            ambientAlive=false;
            peaceUntil=Math.Max(peaceUntil,surfaceAge+AlienRules.Recovery);
            nextHunt=Math.Max(nextHunt,now+AlienRules.Recovery);
        }
    }

    private static void Follow(double now)
    {
        AlienLink.Listen();
        for(int i=0;i<Count;i++){
            var a=AlienLink.Take(i);
            if(a==null){
                if(animals[i]!=null && now-received[i]>3d)Clear(i);
                continue;
            }
            if(a.Serial==0){Clear(i);continue;}
            if(animals[i]?.Serial!=a.Serial || animals[i].Kind!=a.Kind){
                Clear(i);
                animals[i]=new AlienHunter(a.Kind,a.Serial,a.Feet,a.Forward,now,AlienRules.Rank(i));
                positions[i]=a.Feet; directions[i]=a.Forward;
                seenWound[i]=a.Wounds;
            }
            received[i]=now;
            var h=animals[i];
            h.Feet=a.Feet;h.Forward=a.Forward;h.Speed=a.Speed;h.Gait=a.Gait;
            h.Attack=a.Attack;h.Burrow=a.Burrow;h.Death=a.Death;
            h.Howling=a.Howling;h.LeapPhase=a.LeapPhase;
            if(h.Kind==AlienRules.Flyer){
                h.Held=a.Held;
                h.AcidId=a.AcidId;
                h.AcidPoint=a.AcidPoint;
                h.AcidVelocity=a.AcidVelocity;
            }
            h.Blood=a.Blood;h.Normal=a.Normal;h.Wounds=a.Wounds;
            if(a.Death>0){h.Health=0;h.CorpseState=1;}
            playback[i].Update(h,now);
        }
    }

    private static void Draw(double now,float sea,bool hold)
    {
        if(Application.isBatchMode || GameManager.IsBatchMode)return;
        var local=InventoryManager.ParentHuman;
        if(!local)return;
        AlienLink.CallInDistance(now,hold);
        bool checkedLocal=false;
        for(int i=0;i<Count;i++){
            var h=animals[i];
            if(h==null || h.Health<=0 && h.CorpseState!=1)continue;
            float d=(local.CenterPosition-h.Feet).sqrMagnitude;
            if(!checkedLocal && h.Health>0 && h.Burrow<.95f && d<88f*88f){
                checkedLocal=true;
                Nearby=Available(local,sea);
            }
            if(!hold && i<AlienRules.PackWidth && h.Health>0 && h.Howling && !answered &&
               animals[AlienRules.PackWidth]==null && d<AlienRules.HowlRange*AlienRules.HowlRange)
                HowlingNearby=true;
            if(d>300f*300f && !AlienArms.Scoped){
                AlienCalls.Clear(i);
                models[i]?.Dispose();models[i]=null;seenWound[i]=h.Wounds;
                continue;
            }
            if(models[i]==null){
                positions[i]=h.Feet;directions[i]=h.Forward;
                models[i]=new AlienVisuals(h.Kind);
            }
            var pose=playback[i].Sample(h,now);
            positions[i]=pose.Position;
            directions[i]=pose.Facing;
            AlienCalls.Tick(i,h,pose.Position,d,now,hold);
            if(h.Kind==AlienRules.Flyer && h.AcidId!=0 && !hold){
                if(h.AcidId>0){
                    paintedSpit=h.AcidId;
                    float ahead=(float)Math.Min(.1d,Math.Max(0d,now-(NetworkManager.IsClient?received[i]:simulation)));
                    models[i].DrawAcid(h.AcidPoint+h.AcidVelocity*ahead,h.AcidVelocity,false,now);
                }else if(paintedSpit==-h.AcidId){
                    paintedSpit=0;
                    models[i].DrawAcid(h.AcidPoint,Vector3.zero,true,now);
                }
            }
            models[i].Draw(pose.Position,pose.Facing,pose.Speed,pose.Burrow,pose.Attack,pose.Death,now,
                Mathf.Repeat(pose.Gait,1f),pose.Howling,pose.LeapPhase,h.Serial);
            models[i].Soil(pose.Position,pose.Facing,pose.Burrow,pose.Death,now,d);
            if(h.Wounds>seenWound[i]){
                seenWound[i]=h.Wounds;
                models[i].Bleed(h.Blood,h.Normal,h.Health<=0);
            }
        }
    }

    internal static void Tick(double now,int day,float sea,bool hold)
    {
        activeWindow=-1;
        HowlingNearby=Nearby=false;
        if(hold){
            if(previous>=0 && ReferenceEquals(world,OrbitalSimulation.System))Draw(previous,sea,true);
            return;
        }
        bool joining=!ReferenceEquals(world,OrbitalSimulation.System);
        if(joining){
            Reset();
            world=OrbitalSimulation.System;
            waitForCrew=now+25d;
        }else if(now<previous-.5){
            // A time rewind invalidates movement and cooldown snapshots,
            // but it is still the same crew and the same landing.
            ClearHunt(GameManager.RunSimulation && !NetworkManager.IsClient,sameWorld:true);
        }
        double elapsed=previous<0 ? 0 : now-previous;
        previous=now;
        bool ready=GridController.World?.RoomController!=null && VoxelTerrain.ReadOnlyOctree!=null;
        if(GameManager.RunSimulation && !NetworkManager.IsClient){
            if(joining)Restore(now,day);
            surfaceAge=AlienRules.AdvanceAge(surfaceAge,elapsed,surfaceAge<0 && ready && CrewLanded());
            int window=AlienRules.Window(surfaceAge,day);
            if(window<0){
                if(lastWindow>=0)ClearHunt(true,sameWorld:true);
                return;
            }
            if(!ready)return;
            activeWindow=window;
            Simulate(window,now,sea,day);
        }else if(NetworkManager.IsClient){
            // Only the host decides eligibility. Its orbital clock can be
            // far ahead of a joining client's local accumulated seconds.
            Follow(now);
            if(!ready)return;
        }
        Summons.Update(animals,now);
        Draw(now,sea,false);
    }
}
