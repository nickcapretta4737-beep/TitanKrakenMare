using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private static AssaultRecord raid=new();
    private static double checkBaseAt,nextWarning,settleAt,peaceUntil;
    private static bool ambientAlive;
    private static readonly SortedDictionary<ulong,Human> defenders=new();
    internal static bool AssaultActive=>raid.Phase==AssaultRecord.Stage.Fighting;
    private static bool AssaultReserved=>raid.Phase!=AssaultRecord.Stage.Waiting;
    internal static Vector3 AssaultPoint=>raid.Site;
    internal static Human AssaultTarget()=>Closest(raid.Site,AssaultRecord.Radius);

    private static void ResetAssault(bool sameWorld=false)
    {
        if(sameWorld){
            // Resetting combat after a clock rewind must never erase a
            // defender's uncollected payout or replay a completed assault.
            if(AssaultReserved){
                raid.Phase=AssaultRecord.Stage.Waiting;
                raid.Due=surfaceAge+AlienRules.Recovery;
                raid.Killed=0;
                raid.End=0;
                raid.AbsentSince=-1;
                raid.Defenders.Clear();
            }
        }else{
            raid=new();
            peaceUntil=0;
        }
        defenders.Clear();
        checkBaseAt=nextWarning=settleAt=0;
        ambientAlive=false;
    }

    private static bool LivingPack()
    {
        for(int i=0;i<Width;i++)if(animals[i] is {Health:>0})return true;
        return animals[AlienRules.FlyerSlot] is {Health:>0};
    }

    // An isolated ladder, survey kit or a loose crate shouldn't draw a raid.
    // Count distinct occupied grid cells so a large stack in one cell won't
    // qualify. A sealed habitat also qualifies on its own.
    private static bool Outpost(Human h)
    {
        var grid=GridController.World;
        var p=h.CenterPosition;
        if(RoomController.IsRoomValid(grid.RoomController.GetRoom(new WorldGrid(p))))return true;
        int cells=0;
        for(int y=-1;y<=0;y++)
        for(int x=-2;x<=2;x++)
        for(int z=-2;z<=2;z++){
            var cell=grid.GetCell(new WorldGrid(p+new Vector3(x,y,z)*2f));
            if(cell==null)continue;
            foreach(var part in cell.AllStructures){
                if(!part || !part.IsStructureCompleted || !AlienTerrain.Footing(part))continue;
                if(++cells>=6)return true;
                break;
            }
        }
        return false;
    }

    private static void AssaultDeath(AlienHunter victim)
    {
        for(int slot=0;slot<Count;slot++)
            if(animals[slot]==victim && victim.Kind==AssaultRecord.Kind(slot)){
                raid.Hit(slot);
                return;
            }
    }

    private static void SettleDefense(double now)
    {
        if(raid.Owed.Count==0 || now<settleAt)return;
        settleAt=now+2d;
        foreach(var player in Human.AllHumans){
            if(!player || player.IsCursor || player.IsDead || player.IsBeingDestroyed ||
                !player.IsLocalPlayer && (player.OrganBrain?.IsOnline!=true || player.OwnerClientId==0))continue;
            ulong id=player.OwnerClientId;
            if(!raid.Owed.TryGetValue(id,out int owed))continue;
            var card=MissionLedger.PaymentCard(player);
            if(!card || card.IsBeingDestroyed || !float.IsFinite(card.Currency) || card.Currency<0)continue;
            int amount=Math.Min(owed,Mathf.FloorToInt(CreditCard.MAX_CURRENCY-card.Currency));
            if(amount<=0)continue;
            card.Currency+=amount;
            if(owed==amount)raid.Owed.Remove(id);
            else raid.Owed[id]=owed-amount;
        }
    }

    private static void CountDefenders(bool enlist)
    {
        defenders.Clear();
        foreach(var h in Human.AllHumans){
            if(!h || h.IsDead || h.IsBeingDestroyed || h.IsCursor || h.ReferenceId<=0 ||
               !h.IsLocalPlayer && (h.OrganBrain?.IsOnline!=true || h.OwnerClientId==0) ||
               h.GridController!=GridController.World ||
               (h.CenterPosition-raid.Site).sqrMagnitude>AssaultRecord.Radius*AssaultRecord.Radius)continue;
            if(enlist)raid.Defenders.Add(h.ReferenceId);
            if(raid.Defenders.Contains(h.ReferenceId) && h.State==EntityState.Alive)
                defenders[h.OwnerClientId]=h;
        }
    }

    private static void EndRaid(double now,int day,bool won)
    {
        if(won){
            // Split exactly once on the host. The same record that owns the
            // kill mask owns the unpaid balances in Story and Free worlds.
            int share=AssaultRecord.Reward/defenders.Count;
            int extra=AssaultRecord.Reward%defenders.Count;
            foreach(ulong id in defenders.Keys){
                raid.Owed.TryGetValue(id,out int balance);
                raid.Owed[id]=balance+share+(extra-- > 0 ? 1 : 0);
            }
        }
        raid.Finish(WorldManager.Seed,surfaceAge,day);
        peaceUntil=surfaceAge+(won ? day : AlienRules.Recovery);
        nextHunt=Math.Max(nextHunt,now+AlienRules.Recovery);
        if(!won)OrderRetreat();
        AlienLink.Advise(won ? HuntNotice.AssaultWon : HuntNotice.AssaultLost,raid.Site);
    }

    // Validate the complete formation before occupying any slots. The two
    // flankers use the same shore as the heavy. The rear two Stalkers and
    // the airborne hunter approach on separate lines. No bypass of terrain
    // checks, even for a player on the far side of a withdrawn bridge.
    private static bool Deploy(double now,float sea)
    {
        var site=raid.Site;
        for(int i=0;i<20;i++){
            int roll=AlienRules.Roll(WorldManager.Seed,raid.Sequence,1729+i);
            var away=Quaternion.Euler(0,47*i+roll%31,0)*Vector3.forward;
            var from=site+away*(48+roll%28)+Vector3.up*34f;
            if(!AlienTerrain.Ground(from,79f,sea,out var feet,out var part) || part ||
               Mathf.Abs(feet.y-site.y)>23 || Closest(feet,25f) ||
               !AlienTerrain.SpawnSite(feet,AlienRules.Burrower,site,sea,true))continue;
            sites[5]=feet;
            var lateral=new Vector3(away.z,0,-away.x);
            bool clear=true;
            for(int n=0;n<4;n++){
                var p=feet+lateral*((n%2==0 ? 1 : -1)*(n<2 ? 5f : 2.8f))+away*(n<2 ? -3f : 5f);
                if(!AlienTerrain.Ground(p+Vector3.up*4.5f,9f,sea,out var ground,out var floor) || floor ||
                   Closest(ground,25f) || !AlienTerrain.SpawnSite(ground,AssaultRecord.Kind(n),feet,sea,false)){
                    clear=false;break;
                }
                sites[n]=ground;
            }
            if(!clear)continue;
            var sky=feet+Vector3.up*15f+lateral*9f;
            if(Closest(sky,20f) || !AlienTerrain.ClearBody(sky,AlienRules.Flyer,null) ||
               AlienTerrain.Blocked(sky+Vector3.up*12f,sky,out _,out _))continue;
            ResetTracking();
            ResetSiege();
            answered=SkyAnswered=true;
            for(int n=0;n<Count;n++){
                int kind=AssaultRecord.Kind(n);
                if(kind<0)continue;
                var start=n==AlienRules.FlyerSlot ? sky : sites[n];
                animals[n]=new AlienHunter(kind,NextSerial(),start,-away,now,AlienRules.Rank(n)){
                    Burrow=kind==AlienRules.Flyer ? 0f : 1f,AlertUntil=now+12d
                };
                positions[n]=start;
                directions[n]=-away;
            }
            replication=0;
            return true;
        }
        return false;
    }

    // Run only in the authoritative simulation, after arrival grace. The
    // warning reserves a clear battlefield. Delayed raids never stack up.
    private static bool TickAssault(double now,int day,float sea,bool busy)
    {
        SettleDefense(now);
        if(raid.Due==0)raid.Due=day*(double)AssaultRecord.Days(WorldManager.Seed,raid.Sequence);
        if(!AssaultReserved){
            if(surfaceAge<peaceUntil)return true;
            if(busy || surfaceAge<raid.Due || now<checkBaseAt)return false;
            checkBaseAt=now+8d;
            if(SurveyActive())return true;
            GatherListeners(sea);
            foreach(var h in listeners){
                if(!Outpost(h))continue;
                raid.Begin(h.CenterPosition,surfaceAge);
                nextWarning=0;
                break;
            }
            if(!AssaultReserved)return false;
        }
        if(raid.Phase==AssaultRecord.Stage.Incoming){
            if(surfaceAge<raid.End){
                if(now>=nextWarning){
                    nextWarning=now+5d;
                    AlienLink.Advise(HuntNotice.AssaultWarning,raid.Site,raid.End-surfaceAge);
                }
                return true;
            }
            GatherListeners(sea);
            CountDefenders(true);
            if(!busy && defenders.Count>0 && AssaultTarget() && Deploy(now,sea)){
                raid.Fight(surfaceAge);
                AlienLink.Advise(HuntNotice.AssaultStarted,raid.Site);
            }else{
                // A flooded shore or an empty server cannot grant a win.
                raid.Phase=AssaultRecord.Stage.Waiting;
                raid.Due=surfaceAge+day*.5d;
                if(defenders.Count==0)AlienLink.Advise(HuntNotice.AssaultLost,raid.Site);
            }
            return true;
        }
        if(now<waitForCrew && !CrewLanded())return true;
        CountDefenders(false);
        if(defenders.Count>0)raid.AbsentSince=-1;
        else if(raid.AbsentSince<0)raid.AbsentSince=surfaceAge;
        bool lost=surfaceAge>=raid.End || (raid.AbsentSince>=0 && surfaceAge-raid.AbsentSince>=65d);
        for(int i=0;i<Count && !lost;i++){
            if(AssaultRecord.Kind(i)<0 || (raid.Killed&(1<<i))!=0)continue;
            if(animals[i] is not {Health:>0})lost=true;
        }
        if(lost || raid.Complete && defenders.Count>0)
            EndRaid(now,day,!lost);
        return true;
    }
}
