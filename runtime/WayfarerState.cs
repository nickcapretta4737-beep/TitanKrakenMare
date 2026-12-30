using System;
using System.IO;
using Assets.Scripts.Networking;

namespace KrakenMare;

// The shared transfer belongs to the world, independently of the tracked job.
// Persist delivered joules, never an elapsed clock or an estimated finish time.
internal sealed class WayfarerState
{
    internal const int H=120, V=40, Tolerance=2, Range=100;
    internal const int Connect=29, Disconnect=30, Reward=20000;
    internal const double Target=37.5;
    private const double JoulesPerKWh=3600000d, Capacity=Target*JoulesPerKWh;
    private const byte Version=1;
    private double joules;
    internal double KWh=>joules/JoulesPerKWh;
    internal bool Complete=>joules>=Capacity;
    internal bool Paid {get; private set;}
    internal long DishId {get; private set;}
    internal bool Armed=>DishId>0;
    internal float Horizontal, Vertical, Watts;
    internal string Status="Link a dish when your grid has power to spare.";

    internal static bool Aligned(double horizontal,double vertical) =>
        Math.Abs(horizontal-H)<=Tolerance && Math.Abs(vertical-V)<=Tolerance;

    internal void Bind(long id)
    {
        if(Complete || id<=0 || Armed)return;
        DishId=id;
        Status="Checking dish power and alignment.";
    }

    internal void Pause()
    {
        DishId=0;
        Watts=Horizontal=Vertical=0;
        Status=Complete?"Transfer complete.":"Link paused. The Wayfarer has kept your charge.";
    }

    internal float Request(int setting,double seconds)
    {
        if(!Armed || setting is <=0 or >50000 || !double.IsFinite(seconds) || seconds<=0)return 0;
        return (float)Math.Min(setting,(Capacity-joules)/seconds);
    }

    internal void Delivered(float watts,double seconds)
    {
        if(!Armed || !float.IsFinite(watts) || watts is <=0 or >50000 ||
            !double.IsFinite(seconds) || seconds<=0)return;
        joules=Math.Min(Capacity,joules+watts*seconds);
        // The final fractional watt passes through the game's single-precision solver.
        if(Capacity-joules<.005) { joules=Capacity; Pause(); }
        else Watts=watts;
    }

    internal bool Pay()
    {
        if(!Complete || Paid || MissionLedger.Award(Reward,MissionControl.AssignmentCount)==0)return false;
        Paid=true;
        return true;
    }

    private static bool Valid(double energy,long id,bool paid) =>
        double.IsFinite(energy) && energy>=0 && energy<=Capacity && id>=0 &&
        (energy==Capacity ? id==0 : !paid);

    internal void Save(BinaryWriter w)
    {
        lock(this){
            w.Write(Version);
            w.Write(joules);
            w.Write(DishId);
            w.Write(Paid);
        }
    }

    internal void Load(BinaryReader r)
    {
        if(r.BaseStream.Position==r.BaseStream.Length)return;
        if(r.ReadByte()!=Version)throw new InvalidDataException("Unknown Wayfarer record.");
        double energy=r.ReadDouble();
        long id=r.ReadInt64();
        byte paid=r.ReadByte();
        if(paid>1 || !Valid(energy,id,paid==1))throw new InvalidDataException("Invalid Wayfarer record.");
        joules=energy;
        DishId=id;
        Paid=paid==1;
        if(Armed)Status="Reconnecting to the linked dish.";
    }

    internal void Write(RocketBinaryWriter w)
    {
        lock(this){
            w.WriteInt64(BitConverter.DoubleToInt64Bits(joules));
            w.WriteInt64(DishId);
            w.WriteBoolean(Paid);
            w.WriteInt32(BitConverter.SingleToInt32Bits(Horizontal));
            w.WriteInt32(BitConverter.SingleToInt32Bits(Vertical));
            w.WriteInt32(BitConverter.SingleToInt32Bits(Watts));
            w.WriteString(Status);
        }
    }

    internal void Read(RocketBinaryReader r)
    {
        joules=BitConverter.Int64BitsToDouble(r.ReadInt64());
        DishId=r.ReadInt64();
        Paid=r.ReadBoolean();
        Horizontal=BitConverter.Int32BitsToSingle(r.ReadInt32());
        Vertical=BitConverter.Int32BitsToSingle(r.ReadInt32());
        Watts=BitConverter.Int32BitsToSingle(r.ReadInt32());
        Status=r.ReadString();
    }

    internal bool ValidSnapshot()=>Valid(joules,DishId,Paid) && Horizontal is >=0 and <=360 &&
        Vertical is >=0 and <=90 && Watts is >=0 and <=50000 && (Armed || Watts==0) &&
        Status is {Length:<=100};
}
