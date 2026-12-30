using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private static bool nightHunt;
    private static readonly SortedSet<ulong> survivors=new();
    private static double nightNoticeUntil;
    private static int nightResult;
    internal static int NightResult=>previous<nightNoticeUntil ? nightResult : 0;

    // Forecast sampling precedes the director tick. Include this frame's
    // advance here, without advancing the canonical landing clock twice.
    internal static double NightAge(double now)=>
        surfaceAge<0 || previous<0 || world==null || !ReferenceEquals(world,OrbitalSimulation.System)
        ? -1d : Math.Max(0d,surfaceAge+(now-previous));

    private static void ResetWatch(bool sameWorld)
    {
        nightHunt=false;
        nightNoticeUntil=nightResult=0;
        survivors.Clear();
        if(!sameWorld)watch=new();
    }

    private static void Muster(bool opening)
    {
        survivors.Clear();
        foreach(var member in Human.AllHumans){
            if(!member || member.IsDead || member.IsBeingDestroyed || member.IsCursor || member.ReferenceId<=0 ||
               member.State!=EntityState.Alive || member.GridController!=GridController.World ||
               !member.IsLocalPlayer && (member.OrganBrain?.IsOnline!=true || member.OwnerClientId==0) ||
               !WorldManager.HasGravityAtHeight(member.Position.y) || Cell.IsInCrewModule(member.Cell,out _))continue;
            if(opening)watch.Crew.Add(member.ReferenceId);
            else if(watch.Crew.Contains(member.ReferenceId))survivors.Add(member.OwnerClientId);
        }
    }

    private static void TickWatch(double now,int day)
    {
        if(!Titan.Read(out var front))return;
        var night=front.Night;
        nightHunt=night.Active;
        if(night.Active){
            if(watch.Begin(night.Sequence)){
                // A mid-event upgrade, or a time skip directly to the last
                // seconds, cannot retroactively volunteer the crew.
                if(night.Remaining>=day*.73d)Muster(true);
            }
            return;
        }
        if(watch.Active==0 || night.Sequence<=watch.Active)return;
        double end=(Front.LongNight.StartDay(WorldManager.Seed,watch.Active)+.75d)*day;
        bool atDawn=night.Sequence==watch.Active+1 && Math.Abs(surfaceAge-end)<5;
        survivors.Clear();
        if(atDawn)Muster(false);
        bool won=watch.Finish(watch.Active,survivors,raid.Owed);
        if(atDawn){
            nightResult=won ? 2 : 1;
            nightNoticeUntil=now+18;
        }
    }
}
