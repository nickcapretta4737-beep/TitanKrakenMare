using System;
using System.IO;
using Assets.Scripts.Networking;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class MissionState
{
    // This belongs to the world, not to whichever board contract currently has focus.
    internal readonly BlackoutState Blackout=new();
}

internal sealed class BlackoutState
{
    internal const int Locked=0, Listen=1, Hive=2, Confirm=3, Build=4, Charge=5, Hold=6, Fire=7, Inspect=8, Done=9;
    internal const int ScanTime=45, ChargeTime=60, DefenceTime=180, FlightTime=15, Sectors=3;
    internal int Stage,Sector,Seconds,Waves;
    internal long Tower,Scanner;
    internal Vector3 Nest,Base;
    internal double Launch=-1;
    internal bool Collected;
    internal string Info="";
    internal int Cleared=>Sector+(Stage>=Inspect?1:0);
    internal bool Flying=>Stage==Fire && Launch>=0;
    internal bool Recording=>Stage==Hive && Scanner>0;
    internal void Move(int stage,string note)
    {
        Stage=stage;
        Seconds=Waves=0;
        Scanner=0;
        Info=note;
        if(stage<Fire)Launch=-1;
    }

    private static bool Coordinate(Vector3 p)=>float.IsFinite(p.sqrMagnitude) && p.sqrMagnitude<10000f*10000f;
    internal bool ValidSnapshot()=>
        Stage is >=Locked and <=Done && Sector is >=0 and <Sectors && Tower>=0 && Scanner>=0 &&
        (Stage==Hive || Scanner==0) && (Stage is <Charge or >Inspect || Tower>0) &&
        (Stage>=Inspect || !Collected) && (Stage!=Done || Collected) &&
        Coordinate(Nest) && Coordinate(Base) &&
        (Stage<Fire ? Launch==-1 : double.IsFinite(Launch) && (Launch>=0 || Stage==Fire && Launch==-1)) &&
        Waves>=0 && Waves<=(Stage==Hive?2:Stage==Hold?6:0) && Seconds>=0 &&
        Seconds<=(Stage switch {Hive=>ScanTime,Charge=>ChargeTime,Hold=>DefenceTime,_=>0}) &&
        Info is {Length:<=128};

    internal void Save(BinaryWriter w)
    {
        w.Write((byte)1);
        w.Write((byte)Stage); w.Write((byte)Sector);
        w.Write((byte)Seconds); w.Write((byte)Waves);
        w.Write(Tower); w.Write(Scanner); w.Write(Launch); w.Write(Collected);
        w.Write(Nest.x); w.Write(Nest.y); w.Write(Nest.z);
        w.Write(Base.x); w.Write(Base.y); w.Write(Base.z);
    }
    internal void Load(BinaryReader r)
    {
        if(r.BaseStream.Position==r.BaseStream.Length)return;
        if(r.ReadByte()!=1)throw new InvalidDataException("Unknown Blackout record.");
        var b=new BlackoutState {
            Stage=r.ReadByte(),Sector=r.ReadByte(),Seconds=r.ReadByte(),Waves=r.ReadByte(),
            Tower=r.ReadInt64(),Scanner=r.ReadInt64(),Launch=r.ReadDouble(),Collected=r.ReadBoolean(),
            Nest=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),Base=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle())
        };
        if(!b.ValidSnapshot())throw new InvalidDataException("Invalid Blackout record.");
        Stage=b.Stage; Sector=b.Sector; Seconds=b.Seconds; Waves=b.Waves;
        Tower=b.Tower; Scanner=b.Scanner; Launch=b.Launch; Collected=b.Collected;
        Nest=b.Nest; Base=b.Base;
    }
    internal void Write(RocketBinaryWriter w)
    {
        w.WriteInt32(Stage); w.WriteInt32(Sector); w.WriteInt32(Seconds); w.WriteInt32(Waves);
        w.WriteInt64(Tower); w.WriteInt64(Scanner); w.WriteInt64(BitConverter.DoubleToInt64Bits(Launch));
        w.WriteBoolean(Collected); w.WriteVector3(Nest); w.WriteVector3(Base); w.WriteString(Info);
    }
    internal void Read(RocketBinaryReader r)
    {
        Stage=r.ReadInt32(); Sector=r.ReadInt32(); Seconds=r.ReadInt32(); Waves=r.ReadInt32();
        Tower=r.ReadInt64(); Scanner=r.ReadInt64(); Launch=BitConverter.Int64BitsToDouble(r.ReadInt64());
        Collected=r.ReadBoolean(); Nest=r.ReadVector3(); Base=r.ReadVector3(); Info=r.ReadString();
    }
}
