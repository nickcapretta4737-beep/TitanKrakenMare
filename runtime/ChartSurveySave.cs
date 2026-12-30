using System;
using System.IO;
using System.IO.Compression;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Serialization;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static partial class ChartSurvey
{
    private const string Header="TITAN-CHART-1/";
    private static (OrbitalSimulation System,string Planet,string Record) loading;
    private static bool Carrier(ThingSaveData part)=>part is HumanSaveData or BrainSaveData ||
        part?.PrefabName is "StructureFrame" or "StructureFrameIron" or "LanderCapsuleSmall"
        or "StructureLockerSmall" or "StructureShortLocker" or "Character";

    // Like the wildlife ledger, only write an empty field on a detached,
    // nonprogrammable save record. A different object can carry each save.
    [HarmonyPriority(Priority.Last),HarmonyPostfix,HarmonyPatch(typeof(XmlSaveLoad),nameof(XmlSaveLoad.GetWorldData))]
    private static void Save(XmlSaveLoad.WorldData __result)
    {
        if(!authority || !Host || !Current || population==0 && !DeepUnlocked ||
           __result?.WorldSetting?.Id!=planet || __result.GetThings() is not {} things)return;
        try{
            foreach(var part in things){
                if(!Carrier(part) || part.LogicStack!=null)continue;
                using var bytes=new MemoryStream();
                using(var w=new BinaryWriter(new GZipStream(bytes,System.IO.Compression.CompressionLevel.Fastest,true))){
                    w.Write(seed);
                    w.Write(planet==Titan.Deep);
                    w.Write(DeepUnlocked);
                    foreach(ulong word in explored)w.Write(word);
                }
                part.LogicStack=LightningRodPersistence.Encode(Header+Convert.ToBase64String(bytes.ToArray()));
                if(part.LogicStack!=null)return;
            }
            Debug.LogWarning("Titan could not find an empty save record for the crew chart.");
        }catch(Exception error){Debug.LogWarning("Titan chart save failed. "+error.Message);}
    }

    // The game can reuse its orbital singleton across saves with the same
    // seed. These hooks mark explicit boundaries even on a headless host.
    [HarmonyPostfix,HarmonyPatch(typeof(WorldSetting),nameof(WorldSetting.SpawnOnNewWorld))]
    private static void Fresh()
    {
        loading=default;
        Reset();
    }

    [HarmonyPostfix,HarmonyPatch(typeof(OrbitalSimulation),nameof(OrbitalSimulation.DeserializeSave))]
    private static void Load(XmlSaveLoad.WorldData __0)
    {
        Fresh();
        if(!Host || !Titan.IsWorld(__0?.WorldSetting?.Id) || __0.GetThings() is not {} things)return;
        try{
            foreach(var part in things){
                if(!Carrier(part) || part.LogicStack==null)continue;
                string text=LightningRodPersistence.Decode(part.LogicStack);
                if(text?.StartsWith(Header,StringComparison.Ordinal)!=true)continue;
                loading=(OrbitalSimulation.System,__0.WorldSetting.Id,text.Substring(Header.Length));
                return;
            }
        }catch(Exception error){Warn(error);}
    }

    private static void Restore()
    {
        var saved=loading;
        loading=default;
        if(!authority || !ReferenceEquals(saved.System,world) || saved.Planet!=planet || saved.Record==null)return;
        try{
            using var bytes=new MemoryStream(Convert.FromBase64String(saved.Record));
            using var r=new BinaryReader(new GZipStream(bytes,CompressionMode.Decompress));
            if(r.ReadInt32()!=seed || r.ReadByte()!=(planet==Titan.Deep?1:0))return;
            int deep=r.ReadByte();
            if(deep>1)throw new InvalidDataException("Bad chart upgrade.");
            var data=new ulong[Words];
            for(int i=0;i<Words;i++)data[i]=r.ReadUInt64();
            if(r.BaseStream.ReadByte()!=-1)throw new InvalidDataException("Bad chart length.");
            for(int i=0;i<Words;i++)Add(i,data[i]);
            DeepUnlocked=deep!=0;
            Revision++;
        }catch(Exception error){Warn(error);}
    }
}
