using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Util;
using HarmonyLib;
using Objects.Electrical;
using UnityEngine;

namespace KrakenMare;

// Read the real structures pool on the local main thread. This includes
// broken and unfinished ruins as well as player-built frames and devices.
// Inventory items and kits are DynamicThings, outside this pool.
[HarmonyPatch]
internal static class ChartBuildings
{
    private const int Batch=256;
    internal const int Spacing=8;
    internal readonly struct Mark
    {
        internal readonly float X,Z;
        internal readonly int Count;
        internal readonly string Label;
        internal Mark(int key,int count,string label)
        {
            X=(key&511)*Spacing-2044;
            Z=(key>>9)*Spacing-2044;
            Count=count;
            Label=label;
        }
    }
    private struct Bin
    {
        internal int Count;
        internal byte Priority;
        internal string Label=>Priority switch {
            6=>"Blackout silo",5=>"Trading pad",4=>"Weather station",
            3=>"Arc sentry",2=>"Guard turret",1=>"Seismic sensor",_=>""
        };
        internal void Add(Structure part)
        {
            Count++;
            int rank=part is LandingPadCenter?5:part.PrefabName switch {
                Blackout.Silo=>6,
                "StructureWeatherStation" or "StructureTidalWeatherStation"=>4,
                SentryKit.StructureName=>3,SentryKit.GuardName=>2,Blackout.Sensor=>1,_=>0
            };
            if(rank>Priority)Priority=(byte)rank;
        }
    }

    // One entry per occupied 8 m square. Two squares along each axis fit
    // exactly within one exploration cell, including at negative coordinates.
    private static Dictionary<int,Bin> cache=new(),pending=new();
    private static Dictionary<int,Bin> shown=new(),visible=new();
    internal static bool At(float x,float z,out Mark result)
    {
        result=default;
        if(!(x>=-2048 && x<2048 && z>=-2048 && z<2048))return false;
        int key=(((int)Math.Floor(z/Spacing)+256)<<9)|((int)Math.Floor(x/Spacing)+256);
        if(!shown.TryGetValue(key,out var bin))return false;
        result=new Mark(key,bin.Count,bin.Label);
        return true;
    }
    internal static readonly List<Mark> Marks=new();
    internal static int Revision {get;private set;}
    // Native Ref stores only an integer pool slot. No world, Thing or
    // enumerator survives a frame boundary, even if the map closes mid-pass.
    private static DensePool<Structure>.Ref[] slots=Array.Empty<DensePool<Structure>.Ref>();
    private static int cursor;
    private static volatile bool watching,dirty;
    private static bool scanning;
    private static float nextCheck,nextAudit;
    private static int count,survey=-1;
    private static bool warned;

    // A rebuild in the same frame as demolition can leave ActiveCount
    // unchanged. Only flag a change here. Never inspect a game object from
    // a registration callback or retain it for the map to process later.
    [HarmonyPostfix,HarmonyPatch(typeof(GridController),nameof(GridController.Register))]
    private static void Registered(){if(watching)dirty=true;}
    [HarmonyPostfix,HarmonyPatch(typeof(GridController),nameof(GridController.Deregister))]
    private static void Removed(){if(watching)dirty=true;}

    private static void Stop()
    {
        watching=scanning=false;
        cursor=0;
    }
    internal static void Reset()
    {
        Stop();
        dirty=warned=false;
        pending.Clear();cache.Clear();visible.Clear();shown.Clear();
        count=0;survey=-1;
        nextCheck=nextAudit=0;
        if(Marks.Count>0){Marks.Clear();Revision++;}
    }

    private static void Include(Structure part)
    {
        if(!part || part.ReferenceId<=0 || part.IsCursor || part.IsBeingDestroyed ||
            part.GridController!=GridController.World)return;
        Vector3 p=part.CenterPosition;
        if(!(p.x>=-2048 && p.x<2048 && p.z>=-2048 && p.z<2048 && p.y>=0 && p.y<1500) ||
            !WorldManager.HasGravityAtHeight(p.y))return;
        // Floor before offsetting. Adding 2048f first can round positions
        // just west of zero into the unexplored cell on the east.
        int x=(int)Math.Floor(p.x/Spacing)+256;
        int z=(int)Math.Floor(p.z/Spacing)+256;
        int key=(z<<9)|x;
        pending.TryGetValue(key,out var bin);
        bin.Add(part);
        pending[key]=bin;
    }

    private static void Publish()
    {
        survey=ChartSurvey.Revision;
        visible.Clear();
        bool changed=false;
        foreach(var entry in cache){
            int key=entry.Key;
            if(!ChartSurvey.Revealed((key&511)>>1,key>>10))continue;
            var bin=entry.Value;
            visible.Add(key,bin);
            if(!changed && (!shown.TryGetValue(key,out var old) ||
                bin.Count!=old.Count || bin.Priority!=old.Priority))changed=true;
        }
        if(!changed && visible.Count==shown.Count)return;
        (shown,visible)=(visible,shown);
        Marks.Clear();
        foreach(var entry in shown)
            Marks.Add(new Mark(entry.Key,entry.Value.Count,entry.Value.Label));
        Revision++;
    }

    internal static void Tick(bool open)
    {
        if(!open){if(watching)Stop();return;}
        if(GridController.World==null || !Titan.IsWorld(WorldManager.CurrentWorldId)){
            if(watching || Marks.Count!=0)Reset();
            return;
        }
        try{
            // Exploration alone requires no native pool traversal. Refilter
            // the last complete set even while the next one is being built.
            if(survey!=ChartSurvey.Revision)Publish();
            float now=Time.unscaledTime;
            if(!watching){
                watching=dirty=true;
                nextCheck=now;
            }
            var pool=GridController.AllStructuresPool;
            if(!scanning){
                if(now<nextCheck && nextCheck-now<=1)return;
                if(!dirty && pool.ActiveCount==count && now<nextAudit && nextAudit-now<=30)return;
                dirty=false;
                pending.Clear();
                int needed=pool.ActiveCount;
                if(slots.Length<needed)slots=new DensePool<Structure>.Ref[Math.Max(needed,slots.Length*2)];
                count=cursor=0;
                pool.Populate(slots,ref count);
                scanning=true;
                nextCheck=now+.25f;
            }
            // Finish the snapshot even if a busy base keeps building.
            // Deregistered slots yield null or their current replacement,
            // and a dirty snapshot schedules a second pass.
            int end=Math.Min(cursor+Batch,count);
            while(cursor<end)Include(slots[cursor++].GetFrom(pool));
            if(cursor<count)return;
            scanning=false;
            (cache,pending)=(pending,cache);
            nextAudit=now+30;
            Publish();
        }catch(Exception ex){
            scanning=false;dirty=true;
            nextCheck=Time.unscaledTime+1;
            if(!warned)Debug.LogWarning("Titan map could not refresh structures. "+ex.Message);
            warned=true;
        }
    }
}
