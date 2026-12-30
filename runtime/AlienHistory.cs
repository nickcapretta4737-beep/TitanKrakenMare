using System;
using System.IO;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Serialization;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// Follow the mission/rod convention for the detached save copy. Only use an
// empty field on a nonprogrammable part. Never touch a live logic stack.
[HarmonyPatch]
internal static partial class AlienDirector
{
    private const string Header="TITAN-FAUNA-13/", AssaultVersion="TITAN-FAUNA-12/", WingVersion="TITAN-FAUNA-11/", HarvestVersion="TITAN-FAUNA-10/", HowlCredit="TITAN-FAUNA-9/", SurveySlots="TITAN-FAUNA-8/",
        Siege="TITAN-FAUNA-7/", Arrival="TITAN-FAUNA-6/",
        Prior="TITAN-FAUNA-5/", LongCooldown="TITAN-FAUNA-4/", Packs="TITAN-FAUNA-3/",
        Singles="TITAN-FAUNA-2/", Legacy="TITAN-FAUNA-1/";
    private const int SoloSlots=3;
    private static NightWatch watch=new();
    private static (OrbitalSimulation System,string Data,int Version,double? Accumulated,double? Orbit,uint DaysPast) loaded;
    private static bool Carrier(ThingSaveData item) =>
        item is HumanSaveData || item?.PrefabName is "StructureFrame" or "StructureFrameIron" or "LanderCapsuleSmall" or
            "ItemKrakenHandgun" or "ItemKrakenSMG" or "ItemKrakenShotgun" or "Character";

    // Stationeers can reuse both the orbital singleton and its accumulated
    // seconds across worlds in one process. Treat world creation and save
    // loading as explicit session boundaries, even with the same map/seed.
    [HarmonyPostfix,HarmonyPatch(typeof(WorldSetting),nameof(WorldSetting.SpawnOnNewWorld))]
    private static void FreshWildlife(WorldSetting __instance)
    {
        if(!Titan.IsWorld(__instance.Id))return;
        loaded=default;
        world=null;
    }

    [HarmonyPriority(Priority.Last),HarmonyPostfix,HarmonyPatch(typeof(XmlSaveLoad),nameof(XmlSaveLoad.GetWorldData))]
    private static void Capture(XmlSaveLoad.WorldData __result)
    {
        if(!GameManager.RunSimulation || world==null || !ReferenceEquals(world,OrbitalSimulation.System) ||
           !Titan.IsWorld(WorldManager.CurrentWorldId) || __result?.WorldSetting?.Id!=WorldManager.CurrentWorldId ||
           __result.GetThings() is not { } things)return;
        try{
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write(WorldManager.Seed);
            // Include day one and pre-arrival saves, even with no pack yet.
            w.Write(surfaceAge);
            watch.Write(w);
            w.Write(lastWindow);
            w.Write(Math.Max(0d,nextHunt-previous));
            // Slot position identifies the pack and the hunter's place in it.
            // Empty slots preserve any losses without refilling the pack.
            w.Write(animals.Length);
            w.Write(answered);
            w.Write(SkyAnswered);
            w.Write((byte)packCall);
            w.Write((byte)packKills);
            raid.Write(w);
            w.Write(peaceUntil);
            w.Write(ambientAlive);
            w.Write((byte)interrupted);
            w.Write(Math.Max(0d,replaceAt-previous));
            SaveTracking(w,previous);
            foreach(var h in animals){
                bool keep=h!=null && (h.Health>0 || previous-h.Died<AlienRules.BodyLifetime);
                w.Write(keep);
                if(!keep)continue;
                w.Write(h.Kind);w.Write(h.Health);
                w.Write(h.Roaming);
                var feet=h.SavePoint;
                w.Write(feet.x);w.Write(feet.y);w.Write(feet.z);
                w.Write(h.Forward.x);w.Write(h.Forward.z);
                w.Write(h.Burrow);
                // Harvested bodies keep their original slot until the normal
                // expiry. Loading must never award material or restart the timer.
                w.Write(Math.Max(0d,previous-(h.Health>0?h.Born:h.Died)));
                w.Write(Math.Max(0d,Math.Min(12d,h.AlertUntil-previous)));
                w.Write(h.CorpseState);
            }
            if(packCall is CallState.Howling or CallState.CallingSky)
                for(int i=0;i<AlienRules.PackWidth;i++){
                    var h=animals[i];
                    bool calling=h is {Health:>0,Howling:true};
                    w.Write(calling);
                    if(calling)h.WriteCall(w,previous);
                }
            ThingSaveData slot=null;
            foreach(var item in things){
                if(item==null)continue;
                if(slot==null && item.LogicStack==null && Carrier(item))slot=item;
                if(!hitsTaken.TryGetValue(item.ReferenceId,out int strikes))continue;
                w.Write(item.ReferenceId);w.Write((byte)strikes);
            }
            w.Flush();
            if(slot!=null)slot.LogicStack=LightningRodPersistence.Encode(Header+Convert.ToBase64String(bytes.ToArray()));
        }catch(Exception ex){Warn(ex);}
    }

    [HarmonyPostfix,HarmonyPatch(typeof(OrbitalSimulation),nameof(OrbitalSimulation.DeserializeSave))]
    private static void LoadWildlife(XmlSaveLoad.WorldData __0)
    {
        loaded=default;
        if(!GameManager.RunSimulation || !Titan.IsWorld(__0?.WorldSetting?.Id))return;
        world=null;
        loaded=(OrbitalSimulation.System,null,0,__0.CelestialData?.AccumulatedTime?.Value,
            __0.CelestialData?.SimulationTime?.Value,__0.DaysPast);
        if(__0.GetThings() is not { } things)return;
        try{
            foreach(var item in things){
                if(!Carrier(item) || item.LogicStack==null)continue;
                var data=LightningRodPersistence.Decode(item.LogicStack);
                if(data==null)continue;
                int version=data.StartsWith(Header,StringComparison.Ordinal)?13:
                    data.StartsWith(AssaultVersion,StringComparison.Ordinal)?12:
                    data.StartsWith(WingVersion,StringComparison.Ordinal)?11:
                    data.StartsWith(HarvestVersion,StringComparison.Ordinal)?10:
                    data.StartsWith(HowlCredit,StringComparison.Ordinal)?9:
                    data.StartsWith(SurveySlots,StringComparison.Ordinal)?8:
                    data.StartsWith(Siege,StringComparison.Ordinal)?7:
                    data.StartsWith(Arrival,StringComparison.Ordinal)?6:
                    data.StartsWith(Prior,StringComparison.Ordinal)?5:
                    data.StartsWith(LongCooldown,StringComparison.Ordinal)?4:
                    data.StartsWith(Packs,StringComparison.Ordinal)?3:
                    data.StartsWith(Singles,StringComparison.Ordinal)?2:
                    data.StartsWith(Legacy,StringComparison.Ordinal)?1:0;
                if(version==0)continue;
                // Older versions have a single-digit revision.
                loaded.Data=data.Substring(data.IndexOf('/')+1);
                loaded.Version=version;
                return;
            }
        }catch(Exception ex){Warn(ex);}
    }

    private static void Restore(double now,int day)
    {
        var state=loaded;
        loaded=default;
        if(!GameManager.RunSimulation || !ReferenceEquals(state.System,world))return;
        if(state.Version<6){
            double offset=WorldSetting.Current?.CelestialConstants?.TimeOffset?.GetTotalSeconds() ?? 0d;
            surfaceAge=AlienRules.LegacyAge(state.Accumulated,state.DaysPast,day,state.Orbit,
                OrbitalSimulation.CalculateTimeScale(world),offset);
        }
        if(state.Data==null)return;
        try{
            using var bytes=new MemoryStream(Convert.FromBase64String(state.Data));
            using var r=new BinaryReader(bytes);
            if(r.ReadInt32()!=WorldManager.Seed)return;
            if(state.Version>=6){
                double age=r.ReadDouble();
                if(!double.IsFinite(age) || (age<0 && age!=AlienRules.WaitingForCrew))return;
                surfaceAge=age;
            }
            if(state.Version>=13)watch=NightWatch.Read(r);
            // Suppress premature packs from older builds before creating any
            // hunters, restoring hit streaks, or publishing a network frame.
            int window=AlienRules.Window(surfaceAge,day);
            if(window<0)return;
            int saved=r.ReadInt32();
            if(saved< -1)return;
            double until=state.Version>=2 ? r.ReadDouble() : -1d;
            // Read every legacy slot to reach the per-character hit counts.
            // Keep only the first occupied group. Retiring excess groups on
            // upgrade is not a kill and must never spawn loot.
            bool packs=state.Version>=3;
            int slots=packs ? r.ReadInt32() : SoloSlots;
            bool siege=state.Version>=7;
            int width=state.Version>=11 ? Count : state.Version>=8 ? AlienRules.FlyerSlot : siege ? AlienRules.Capacity : AlienRules.PackWidth;
            int limit=state.Version==3 ? 3*width : width;
            if(slots<=0 || slots>limit || (packs && slots%width!=0))return;
            bool called=siege && r.ReadBoolean();
            bool sky=state.Version>=11 && r.ReadBoolean();
            var call=state.Version>=9 ? (CallState)r.ReadByte() : CallState.Silent;
            int kills=state.Version>=9 ? r.ReadByte() : 0;
            if((byte)call>(byte)(state.Version>=11?CallState.CallingSky:CallState.Finished) || kills>=(1<<AlienRules.PackWidth))return;
            var savedRaid=new AssaultRecord();
            double peace=0,replacement=0;
            int silenced=0;
            bool hasPack=false;
            if(state.Version>=12){
                savedRaid=AssaultRecord.Read(r);
                peace=r.ReadDouble();
                hasPack=r.ReadBoolean();
                silenced=r.ReadByte();
                replacement=r.ReadDouble();
                if(!double.IsFinite(peace) || peace<0 || silenced>2 ||
                   !(replacement is >=0 and <=AlienRules.ReplacementDelay))return;
                ReadTracking(r,now);
            }
            var survivors=new AlienHunter[Count];
            int groupKind=-1,selected=-1,living=0;
            for(int index=0;index<slots;index++){
                int group=packs ? index/width : index;
                int member=packs ? index%width : 0;
                if(!r.ReadBoolean())continue;
                int kind=r.ReadInt32(), health=r.ReadInt32();
                bool roaming=state.Version>=2 && r.ReadBoolean();
                Vector3 feet=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                Vector3 dir=new(r.ReadSingle(),0,r.ReadSingle());
                float buried=r.ReadSingle();
                double elapsed=r.ReadDouble();
                double alert=packs ? r.ReadDouble() : 0d;
                // All pre-v10 bodies already paid out at the time of death.
                byte corpse=state.Version>=10 ? r.ReadByte() : (byte)0;
                if(corpse>2 || (corpse!=0 && health!=0))return;
                if(selected>=0 && selected!=group)continue;
                bool dead=state.Version>=4 && health==0;
                bool reinforcement=member==AlienRules.PackWidth;
                bool regular=member<AlienRules.PackWidth;
                if((uint)kind>=AlienRules.KindCount || !AlienRules.FitsSlot(kind,member) ||
                   (regular && groupKind>=0 && groupKind!=kind && state.Version<12) ||
                   !float.IsFinite(feet.sqrMagnitude) || !(dir.sqrMagnitude is >.9f and <1.1f) ||
                   !(buried is >=0f and <=1f) || !(elapsed>=0 && double.IsFinite(elapsed)) ||
                   (dead && elapsed>=AlienRules.BodyLifetime))continue;
                int scale=packs ? 1 : AlienRules.Strength(kind);
                if(!dead && (health<1 || health>AlienRules.Health(kind)/scale ||
                    living>=AlienRules.Capacity && kind!=AlienRules.Flyer))continue;
                if(kind==AlienRules.Flyer)sky=true;
                else if(!dead)living++;
                if(reinforcement)called=true;
                else if(regular){
                    groupKind=kind;
                    // Legacy saves can prove a death only while its body
                    // remains. An absent slot alone never qualifies.
                    if(dead)kills|=1<<member;
                    else kills&=~(1<<member);
                }
                selected=group;
                survivors[member]=new AlienHunter(kind,NextSerial(),feet,dir,now-elapsed,AlienRules.Rank(member)){
                    Health=health*scale, Burrow=dead?0f:buried, Roaming=regular && roaming,
                    Death=dead?(kind==AlienRules.Flyer?.86f:1f):0f, Died=dead?now-elapsed:0d, CorpseState=corpse,
                    AlertUntil=alert is >0 and <=12 ? now+alert : 0d
                };
            }
            if(call is CallState.Howling or CallState.CallingSky)
                for(int i=0;i<AlienRules.PackWidth;i++)
                    if(r.ReadBoolean())AlienHunter.ReadCall(r,survivors[i]);
            // A malformed slot count or truncated record must not partially
            // overwrite the live roster or shift the trailing hit records.
            if((bytes.Length-bytes.Position)%(sizeof(long)+sizeof(byte))!=0)return;
            raid=savedRaid;
            peaceUntil=peace;
            interrupted=silenced;
            replaceAt=replacement>0 ? now+replacement : 0;
            caller=null;
            for(int i=0;i<AlienRules.PackWidth;i++){
                if(survivors[i] is not {Howling:true} candidate)continue;
                if(caller==null)caller=candidate;
                else candidate.CancelSavedCall();
            }
            answered=called;
            SkyAnswered=sky;
            packCall=sky ? CallState.Finished : call;
            packKills=kills;
            if(state.Version>=4){
                // Version 4 windows spanned twice as long. Map each to its
                // first half and retain the independently saved countdown.
                long previousWindow=state.Version==4 && saved>=0 ? saved*2L : saved;
                lastWindow=(int)Math.Min(previousWindow,window);
                nextHunt=now+AlienRules.Remaining(until,state.Version);
            }else if(saved>=0 || selected>=0){
                // Old roam timers were much shorter than the new quiet period.
                lastWindow=window;
                nextHunt=now+AlienRules.Interval(WorldManager.Seed,window);
            }
            for(int i=0;i<survivors.Length;i++){
                var h=survivors[i];
                if(h==null)continue;
                animals[i]=h;
                positions[i]=h.Feet;directions[i]=h.Forward;
                if((i<AlienRules.Capacity || i==AlienRules.FlyerSlot) && h.Health>0 && !AssaultActive)hasPack=true;
            }
            ambientAlive=hasPack;
            while(bytes.Position<bytes.Length){
                long id=r.ReadInt64();
                byte count=r.ReadByte();
                if(id>0 && count is >=1 and <=4)hitsTaken[id]=count;
            }
        }catch(Exception ex){Warn(ex);}
    }
}

internal sealed partial class AlienHunter
{
    internal void CancelSavedCall()=>StopCall();
    internal void WriteCall(BinaryWriter w,double now)
    {
        w.Write(quarry);
        w.Write(savedCallAge>=0d ? savedCallAge : Math.Max(0d,now-beganCall));
        w.Write(bestRange);
        w.Write(callingToward.x);w.Write(callingToward.z);
    }

    internal static void ReadCall(BinaryReader r,AlienHunter h)
    {
        long target=r.ReadInt64();
        double age=r.ReadDouble();
        float range=r.ReadSingle();
        Vector3 direction=new(r.ReadSingle(),0f,r.ReadSingle());
        if(h==null || h.Health<=0 || h.Kind==AlienRules.Burrower || target<=0 ||
           !(age is >=0d and <=AlienRules.FlyerHowlSeconds) || !(range is >=0f and <=91f) ||
           !(direction.sqrMagnitude is >.9f and <1.1f))return;
        h.quarry=target;
        h.savedCallAge=age;
        h.bestRange=range;
        h.callingToward=direction;
        h.Howling=true;
    }
}
