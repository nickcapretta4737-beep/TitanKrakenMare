using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace KrakenMare;

// Persist the opening watch by character, then transfer a single crew award
// to the same per-account balances as base defense. A replacement character
// does not inherit a deceased crew member's place on the watch.
internal sealed class NightWatch
{
    internal const int Reward=5000;
    internal int Resolved, Active;
    internal readonly HashSet<long> Crew=new();

    internal bool Begin(int n)
    {
        if(n<=Resolved || n==Active)return false;
        Active=n;
        Crew.Clear();
        return true;
    }

    internal bool Finish(int n,SortedSet<ulong> survivors,Dictionary<ulong,int> owed)
    {
        if(n!=Active || n<=Resolved)return false;
        Resolved=n;
        Active=0;
        Crew.Clear();
        if(survivors.Count==0)return false;
        int share=Reward/survivors.Count,extra=Reward%survivors.Count;
        foreach(ulong id in survivors){
            owed.TryGetValue(id,out int balance);
            owed[id]=(int)Math.Min(int.MaxValue,(long)balance+share+(extra-- > 0 ? 1 : 0));
        }
        return true;
    }

    internal void Write(BinaryWriter w)
    {
        w.Write(Resolved);
        w.Write(Active);
        w.Write(Crew.Count);
        foreach(long id in Crew)w.Write(id);
    }

    internal static NightWatch Read(BinaryReader r)
    {
        var v=new NightWatch {Resolved=r.ReadInt32(),Active=r.ReadInt32()};
        int count=r.ReadInt32();
        if(v.Resolved<0 || v.Active!=0 && v.Active<=v.Resolved ||
           count is <0 or >4096 || v.Active==0 && count!=0)throw new InvalidDataException();
        for(int i=0;i<count;i++){
            long id=r.ReadInt64();
            if(id<=0 || !v.Crew.Add(id))throw new InvalidDataException();
        }
        return v;
    }
}

// Everything in the record uses elapsed seconds since landing. Neither the
// phase of the sky on world creation nor a wall-clock change advances a raid.
internal sealed class AssaultRecord
{
    internal const int Reward=2000;
    internal const double Warning=45, Limit=300;
    internal const float Radius=100f;
    internal const int Roster=1|2|4|8|32|(1<<AlienRules.FlyerSlot);
    internal enum Stage : byte { Waiting, Incoming, Fighting }
    internal Stage Phase;
    internal Vector3 Site;
    internal int Sequence, Killed;
    internal double Due, End, AbsentSince=-1;
    // Character IDs distinguish a surviving crew member from a respawn.
    internal readonly HashSet<long> Defenders=new();
    // Use account IDs for later card settlement, even on a Free world.
    internal readonly Dictionary<ulong,int> Owed=new();

    internal static int Kind(int slot)=>slot switch {
        0 or 1=>AlienRules.Mantis,2 or 3=>AlienRules.Stalker,
        AlienRules.PackWidth=>AlienRules.Burrower,AlienRules.FlyerSlot=>AlienRules.Flyer,_=>-1
    };
    internal static int Days(int seed,int n)=>5+AlienRules.Roll(seed,n,81531)%4;
    internal void Begin(Vector3 point,double age){
        Site=point;
        Phase=Stage.Incoming;
        End=age+Warning;
        Killed=0;
        AbsentSince=-1;
        Defenders.Clear();
    }
    internal void Fight(double age){
        Phase=Stage.Fighting;
        End=age+Limit;
        AbsentSince=-1;
    }
    internal void Hit(int slot){
        if(Phase==Stage.Fighting && Kind(slot)>=0)Killed|=1<<slot;
    }
    internal bool Complete=>Phase==Stage.Fighting && Killed==Roster;
    internal void Finish(int seed,double age,int day){
        Phase=Stage.Waiting;
        Due=age+day*(double)Days(seed,++Sequence);
        End=Killed=0;
        AbsentSince=-1;
        Defenders.Clear();
    }

    internal void Write(BinaryWriter w)
    {
        w.Write((byte)Phase);w.Write(Sequence);w.Write(Due);w.Write(End);w.Write(Killed);
        w.Write(Site.x);w.Write(Site.y);w.Write(Site.z);w.Write(AbsentSince);
        w.Write(Defenders.Count);
        foreach(long id in Defenders)w.Write(id);
        w.Write(Owed.Count);
        foreach(var entry in Owed){w.Write(entry.Key);w.Write(entry.Value);}
    }

    internal static AssaultRecord Read(BinaryReader r)
    {
        var a=new AssaultRecord{
            Phase=(Stage)r.ReadByte(),Sequence=r.ReadInt32(),Due=r.ReadDouble(),End=r.ReadDouble(),Killed=r.ReadInt32(),
            Site=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),AbsentSince=r.ReadDouble()
        };
        if((byte)a.Phase>2 || a.Sequence<0 || a.Sequence==int.MaxValue || (a.Killed & ~Roster)!=0 ||
           !float.IsFinite(a.Site.sqrMagnitude) || !double.IsFinite(a.Due+a.End+a.AbsentSince) ||
           a.Due<0 || a.End<0 || a.AbsentSince< -1)throw new InvalidDataException();
        int n=r.ReadInt32();
        if(n is <0 or >4096)throw new InvalidDataException();
        for(int i=0;i<n;i++){
            long id=r.ReadInt64();
            if(id<=0 || !a.Defenders.Add(id))throw new InvalidDataException();
        }
        n=r.ReadInt32();
        if(n is <0 or >65536)throw new InvalidDataException();
        for(int i=0;i<n;i++){
            ulong account=r.ReadUInt64();int amount=r.ReadInt32();
            if(amount<=0 || !a.Owed.TryAdd(account,amount))throw new InvalidDataException();
        }
        return a;
    }
}
