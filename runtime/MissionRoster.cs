using System;
using System.IO;
using Assets.Scripts;
using Assets.Scripts.Networking;
using UnityEngine;

namespace KrakenMare;

// The existing manifest describes the one assignment on the terminal / HUD.
// Inactive views retain their own objective and physical chip identities.
// Only one rocket can use the approach at once. A switch never moves cargo.
internal sealed partial class MissionState
{
    internal int Rotation,Claimed;
    internal bool EarlierHarvest;
    internal int ReserveAt=MissionControl.FirstReserveSlot;
    private bool hasReserveOrder;
    private bool hasHabOrder;
    // Host-only count for this particular contract, independent of tracking,
    // scanner swaps and replacement recordings.
    internal int Waves;
    internal double WaveNoticeUntil;
    internal readonly int[] Extras={-1,-1,-1};
    // Index 0 is reserved for story or extraction. The tracked job always
    // lives in this object and has a null entry in the parked list.
    internal readonly MissionState[] Parked=new MissionState[4];
    internal int StoryJob=>Parked[0]?.Job ?? Job;
    internal int StoryStage=>Parked[0]?.Stage ?? Stage;
    private int Focus=>Job<MissionControl.AssignmentCount?0:Array.IndexOf(Extras,Job)+1;

    internal void RestoreRoster()
    {
        Seed=WorldManager.Seed;
        // Before 0.5.20, jobs 1 and 2 ran in the opposite order. A crew
        // still growing grass can continue growing it during Weather watch.
        // Only the story slot changes, even if a different flight is active.
        if(!hasHabOrder){
            hasHabOrder=true;
            var story=Parked[0] ?? this;
            EarlierHarvest=story.Job==2;
            if(story.Job==1){
                story.Job=2;
                story.Note="Check the weather station first. Keep your hay and charcoal for the final habitat check.";
                Serial++;
            }
        }
        // Preserve the active story task even if a side contract is tracked.
        if(!hasReserveOrder){
            ReserveAt=MissionControl.ResumeReserve(this);
            hasReserveOrder=true;
        }
        var storySlot=Parked[0] ?? this;
        if(storySlot.Job==2 && (storySlot.Note?.Contains("Large cell ")==true || storySlot.Note?.Contains("Station Battery")==true))
            storySlot.Note="Check the outdoor station and aim a powered dish at the Wayfarer.";
        if(storySlot.Job==13 && storySlot.Note?.StartsWith("Start a Deep Miner on Titan.")==true ||
           storySlot.Job==MissionControl.ReserveJob && storySlot.Note?.Contains("Wind turbines on load")==true)
            storySlot.Note="Mission active.";
        // Pre-roster open jobs could only be taken after the final chapter.
        if(Job>=MissionControl.AssignmentCount && Parked[0]==null){
            Parked[0]=new MissionState {Job=MissionControl.LastWatch};
            Extras[0]=Job;
        }
        // A pre-roster shipment could be paused at the terminal. Extras
        // now always park as active work, even when tracking the story.
        if(Job>=MissionControl.AssignmentCount && Stage==0)Stage=1;
        MissionControl.MarkHeldOffers(this);
    }

    internal bool Scanning(long id)
    {
        if(Stage==1 && Recording && Chip==0 && Scanner==id)return true;
        foreach(var other in Parked)
            if(other is {Stage:1,Recording:true,Chip:0} && other.Scanner==id)return true;
        return false;
    }

    private void CopyTask(MissionState from)
    {
        Job=from.Job;Stage=from.Stage;Start=from.Start;Note=from.Note;
        Scanner=from.Scanner;Scanned=from.Scanned;Anchor=from.Anchor;Recording=from.Recording;Waves=from.Waves;
        WaveNoticeUntil=from.WaveNoticeUntil;
        Chip=from.Chip;Supplied=from.Supplied;
    }

    internal void Track(int index)
    {
        var incoming=Parked[index];
        if(incoming==null)return;
        var outgoing=new MissionState();
        outgoing.CopyTask(this);
        Parked[Focus]=outgoing;
        Parked[index]=null;
        CopyTask(incoming);
        Point=default;Surface="";
        CargoPadId=WelcomeParcel=Crate=Capsule=Rider=0;
        CountA=CountB=Debrief=0;
        ManifestReady=false;
        Serial++;
    }

    internal bool ValidRoster()
    {
        if(ReserveAt is <MissionControl.FirstReserveSlot or >MissionControl.ReserveJob ||
           Rotation<0 || (Claimed&~4095)!=0 || !MissionControl.ValidPhase(StoryJob,StoryStage) ||
           StoryJob>=MissionControl.AssignmentCount ||
           (Parked[0]!=null && Parked[0].Stage is not (0 or 1 or 5)) ||
           (Job>=MissionControl.AssignmentCount)!=(Parked[0]!=null))return false;
        bool found=Job==StoryJob;
        for(int i=0;i<Extras.Length;i++){
            int id=Extras[i];
            var other=Parked[i+1];
            if(id==-1){if(other!=null)return false;continue;}
            if(id<MissionControl.AssignmentCount || id>=MissionControl.Jobs.Length ||
               Array.IndexOf(Extras,id)!=i || StoryJob==0)return false;
            if(id==Job){if(other!=null)return false;found=true;}
            else if(other==null || other.Job!=id || other.Stage!=1)return false;
        }
        return found && MissionControl.SlotCount(this)<=3;
    }

    private void WriteRoster(RocketBinaryWriter w)
    {
        w.WriteInt32(Rotation);w.WriteInt32(Claimed);
        foreach(int id in Extras)w.WriteInt32(id);
        foreach(var other in Parked){
            w.WriteBoolean(other!=null);
            if(other==null)continue;
            w.WriteInt32(other.Job);w.WriteInt32(other.Stage);
            w.WriteInt64(other.Scanner);w.WriteBoolean(other.Recording);
            w.WriteInt32(other.Scanned);w.WriteInt64(other.Chip);
        }
    }

    private void ReadRoster(RocketBinaryReader r)
    {
        Rotation=r.ReadInt32();Claimed=r.ReadInt32();
        for(int i=0;i<Extras.Length;i++)Extras[i]=r.ReadInt32();
        for(int i=0;i<Parked.Length;i++){
            if(!r.ReadBoolean())continue;
            Parked[i]=new MissionState {Job=r.ReadInt32(),Stage=r.ReadInt32(),
                Scanner=r.ReadInt64(),Recording=r.ReadBoolean(),Scanned=r.ReadInt32(),Chip=r.ReadInt64()};
        }
    }

    internal void SaveRoster(BinaryWriter w)
    {
        w.Write((byte)2);
        w.Write((byte)ReserveAt);
        w.Write(CargoPadId);w.Write(WelcomeParcel);
        w.Write(Rotation);w.Write(Claimed);
        foreach(int id in Extras)w.Write(id);
        foreach(var other in Parked){
            w.Write(other!=null);
            if(other==null)continue;
            w.Write(other.Job);w.Write(other.Stage);w.Write(other.Start);
            w.Write(other.Note ?? "");w.Write(other.Supplied);
            w.Write(other.Chip);w.Write(other.Scanner);w.Write(other.Scanned);
            w.Write(other.Anchor.x);w.Write(other.Anchor.y);w.Write(other.Anchor.z);
        }
        // Optional trailer. Earlier contract ledgers end before these bytes.
        w.Write((byte)Waves);
        foreach(var other in Parked)w.Write((byte)(other?.Waves ?? 0));
        w.Write(EarlierHarvest);
    }

    internal void LoadRoster(BinaryReader r)
    {
        byte version=r.ReadByte();
        if(version is not (1 or 2))throw new InvalidDataException("Unknown contract ledger.");
        if(version==2)ReserveAt=r.ReadByte();
        CargoPadId=r.ReadInt64();WelcomeParcel=r.ReadInt64();
        Rotation=r.ReadInt32();Claimed=r.ReadInt32();
        for(int i=0;i<Extras.Length;i++)Extras[i]=r.ReadInt32();
        for(int i=0;i<Parked.Length;i++){
            if(!r.ReadBoolean())continue;
            var other=new MissionState {Job=r.ReadInt32(),Stage=r.ReadInt32(),Start=r.ReadDouble(),
                Note=r.ReadString(),Supplied=r.ReadBoolean(),Chip=r.ReadInt64(),Scanner=r.ReadInt64(),Scanned=r.ReadInt32(),
                Anchor=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle())};
            if(!double.IsFinite(other.Start) || !float.IsFinite(other.Anchor.sqrMagnitude) ||
               other.Note.Length>200 || !MissionControl.ValidPhase(other.Job,other.Stage) ||
               other.Scanned<0 || other.Scanned>(MissionControl.Jobs[other.Job].Site?.Duration ?? 0))
                throw new InvalidDataException("Invalid contract record.");
            Parked[i]=other;
        }
        if(!ValidRoster())throw new InvalidDataException("Invalid contract roster.");
        if(r.BaseStream.Length-r.BaseStream.Position>=1+Parked.Length)
        {
            Waves=Math.Min(2,(int)r.ReadByte());
            foreach(var other in Parked)
            {
                int count=r.ReadByte();
                if(other!=null)other.Waves=Math.Min(2,count);
            }
            if(r.BaseStream.Position<r.BaseStream.Length){
                EarlierHarvest=r.ReadBoolean();
                hasHabOrder=true;
            }
        }
        hasReserveOrder=version==2;
    }
}
