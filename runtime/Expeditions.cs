using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static class Expeditions
{
    internal static readonly string[] Chips={"ItemKrakenRelayLog","ItemKrakenCrewLog","ItemKrakenSecurityLog"};
    internal static readonly string[] Titles={"Relay echo","Ward seven","Camera 04","Pelagos"};
    internal const string Lamp="ItemKrakenBioLight";
    private static readonly double[] delay=new double[4];
    private static readonly long[] issued=new long[4];
    internal static bool Knows(int study)=>MissionControl.State?.Expedition.Knows(study)==true;

    // A newly split light also gets the longer burn. Native DeserializeSave
    // runs later and restores the time left on an already active stick.
    [HarmonyPostfix,HarmonyPatch(typeof(StackableLight),nameof(StackableLight.Awake))]
    private static void LightTime(StackableLight __instance)
    {
        if(__instance.PrefabName==Lamp)__instance.ActualLifetime=900f;
    }

    internal static void Reset()
    {
        Array.Clear(delay,0,4);Array.Clear(issued,0,4);
        nextPing=0; contact=null;
        MissionBoard.ResetArchive();
    }
    private static bool Able(Human h)=>h && h.ReferenceId>0 && !h.IsCursor && !h.IsBeingDestroyed &&
        h.State==EntityState.Alive && !h.IsSleeping && h.OrganBrain && (h.IsLocalPlayer || h.OrganBrain.IsOnline);
    private static Item Held(Slot slot)=>slot is {IsLocked:false} && slot.Get() is Item item && item &&
        !item.IsBeingDragged && !item.IsBeingDestroyed && !item.IsCursor && item.ParentSlot==slot?item:null;
    private static bool Holding(Human h,string name)=>Held(h.LeftHandSlot)?.PrefabName==name || Held(h.RightHandSlot)?.PrefabName==name;

    internal static bool Poll(MissionState s)
    {
        var e=s.Expedition;
        if(e.CaseSolved || !e.Search || NetworkManager.IsClient)return false;
        bool changed=false;
        foreach(var h in Human.AllHumans){
            if(!Able(h))continue;
            bool underwater=!e.ReadFile(3) && Abyss.AtLab(h);
            if(underwater && !e.LabVisited){
                e.LabVisited=true;changed=true;
                delay[3]=Titan.SurfaceTime+90;
            }
            if(!Holding(h,"ItemTablet"))continue;
            var hand=h.LeftHandSlot is {IsLocked:false} left && left.IsEmpty()?left:
                     h.RightHandSlot is {IsLocked:false} right && right.IsEmpty()?right:null;
            if(hand==null)continue;
            for(int i=0;i<4;i++){
                if(e.ReadFile(i) || delay[i]>Titan.SurfaceTime)continue;
                if(i<3){
                    var site=SitesPlan.Locations[i];
                    Vector3 delta=h.CenterPosition-new Vector3(site.X,site.Deck+Titan.Rise+1,site.Z);
                    if(delta.sqrMagnitude>14*14)continue;
                }else{
                    // A salvage crew may already have emptied or destroyed
                    // the locker. Recover a backup only at the recorder site.
                    if(!underwater || Abyss.HasEvidence(h))continue;
                }
                if(issued[i]>0 && Thing.TryFind<Item>(issued[i],out var copy) && copy && !copy.IsBeingDestroyed &&
                    Able(copy.RootParentHuman))continue;
                var disk=Prefab.Find<Item>(i==3?Abyss.Core:Chips[i]);
                if(!disk || !Slot.AllowMove(disk,hand))continue;
                var chip=OnServer.Create<Item>(disk,hand);
                if(!chip)continue;
                if(chip.ParentSlot!=hand || hand.Get()!=chip){
                    if(!chip.IsBeingDestroyed)OnServer.Destroy(chip);
                    continue;
                }
                issued[i]=chip.ReferenceId; delay[i]=Titan.SurfaceTime+90;
                e.Notice=Titles[i]+" recovered. Bring the chip to Special / Archive.";
                changed=true;
                break;
            }
        }
        return changed;
    }

    private static string Upload(ExpeditionState e,Human h)
    {
        if(e.CaseSolved)return "All four records are in the crew archive.";
        if(!e.Search){e.Search=true;return "Recovery enabled. Hold a tablet and keep the other hand free at each land site.";}
        for(int i=0;i<4;i++){
            if(e.ReadFile(i) || (i==3?!Abyss.HasEvidence(h):!Holding(h,Chips[i])))continue;
            e.Files|=1<<i;
            return e.CaseSolved?"Mercer  /  That pulse is a reply. We need to locate the source. See Blackout.":
                Titles[i]+" uploaded. Select the file to review it.";
        }
        return "Hold an unread land chip or carry the Pelagos Recorder, then upload.";
    }

    internal static void Act(MissionState s,Human h,Vector3 origin,int action)
    {
        if(!Able(h) || !GameManager.RunSimulation || NetworkManager.IsClient || s.StoryJob==0)return;
        var e=s.Expedition;
        if(action==160){e.Notice=Upload(e,h);return;}
        int study=action switch {>=161 and <=166=>action-161,>=200 and <=223=>action-194,_=>-1};
        bool produce=action==167;
        if(produce?!e.Knows(ExpeditionState.Light):!e.CanStudy(study,Holding(h,Blackout.Heart))){
            e.Notice=study==ExpeditionState.Queen?"Solve the case and hold a Hive Heart from Ground Zero in the other hand.":
                "Check the prerequisite or choose a new study.";
            return;
        }
        var plan=ExpeditionState.Studies[produce?ExpeditionState.Light:study];
        int cost=produce?1:plan.Cost;
        Stackable Material(Slot slot)=>Held(slot) is Stackable stack && stack.PrefabName==plan.Item &&
            stack.Quantity>=cost && (stack is not Plant plant || (!plant.IsPlanted && !plant.IsDead &&
            plant.StackedGeneCollections!=null)) ? stack:null;
        var sample=Material(h.LeftHandSlot)??Material(h.RightHandSlot);
        if(!sample){e.Notice=$"Hold {cost} × {plan.Material} in one hand.";return;}
        if(!LabBench.IsReady(origin,100f)){e.Notice="Power a Blackwater Research Lab within 100 m. Switch it on.";return;}
        Item light=null;
        if(produce){
            var hand=sample.ParentSlot==h.LeftHandSlot?h.RightHandSlot:h.LeftHandSlot;
            if(hand==null || hand.IsLocked || !hand.IsEmpty()){e.Notice="Keep your other hand free for the light.";return;}
            var source=Prefab.Find<Item>(Lamp);
            if(!source || !(light=OnServer.Create<Item>(source,hand))){e.Notice="Light unavailable. Sample retained.";return;}
            if(light.ParentSlot!=hand || hand.Get()!=light || !sample || sample.IsBeingDestroyed ||
               !Holding(h,AlienRules.Organics) || sample.Quantity<cost){
                if(!light.IsBeingDestroyed)OnServer.Destroy(light);
                e.Notice="Hand changed. Check your materials and try again.";
                return;
            }
        }
        int count=sample.Quantity;
        var crop=sample as Plant;
        var genes=crop?.StackedGeneCollections;
        bool Paid()=>count==cost ? !sample || sample.IsBeingDestroyed :
            sample && !sample.IsBeingDestroyed && sample.Quantity==count-cost;
        try{
            if(count==cost)OnServer.Destroy(sample);
            else {
                // Like cargo splits, preserve the bottom of a harvested stack.
                if(genes!=null)crop.StackedGeneCollections=genes.GetRange(0,Math.Min(count-cost,genes.Count));
                sample.SetQuantity(count-cost);
            }
            if(!Paid())throw new InvalidOperationException("Sample debit failed.");
        }catch{
            // A native callback may throw after the item was debited. Commit only
            // if the exact quantity was taken. Undo partial writes where possible.
            if(!Paid()){
                if(light)OnServer.Destroy(light);
                if(sample && !sample.IsBeingDestroyed){
                    if(genes!=null)crop.StackedGeneCollections=genes;
                    if(sample.Quantity!=count)sample.SetQuantity(count);
                }
                throw;
            }
        }
        if(!produce)e.Research|=1<<study;
        e.Notice=produce?"Biolight ready. Use it like a chemical light.":"Study complete. The upgrade is active for the crew.";
    }

    private static double nextPing;
    private static string contact;
    internal static void Show()
    {
        if(Event.current.type!=EventType.Repaint || !Knows(ExpeditionState.Sense) || Cursor.visible ||
           !InventoryManager.ShowUi || CameraController.CinematicMode || AlienArms.Scoped)return;
        var human=InventoryManager.ParentHuman;
        if(!human || human.IsDead || !human.HelmetSlot.Get())return;
        double now=Titan.SurfaceTime;
        if(now>=nextPing || nextPing>now+1){
            nextPing=now+.4;
            contact=AlienDirector.Pulse(human.CenterPosition);
        }
        if(contact!=null)GUI.Box(new Rect(Screen.width*.5f-125,Screen.height*.29f,250,27),contact);
    }
}

internal static partial class AlienDirector
{
    // The simulation and multiplayer client already maintain a small, bounded
    // array of hunters. No raycasts or scene enumerations in the HUD.
    internal static string Pulse(Vector3 origin)
    {
        float best=85*85;
        Vector3 nearest=default;
        int count=0;
        foreach(var a in animals){
            if(a==null || a.Health<=0)continue;
            var v=a.Feet-origin;
            float d=v.sqrMagnitude;
            if(d>85*85)continue;
            count++;
            if(d<=best){nearest=v;best=d;}
        }
        if(count==0)return null;
        int azimuth=Mathf.RoundToInt(Mathf.Atan2(nearest.x,nearest.z)*Mathf.Rad2Deg+360)%360;
        return $"HUNTERS   {count}     /     {Mathf.Sqrt(best):0} m     /     {azimuth:000}°";
    }
}
