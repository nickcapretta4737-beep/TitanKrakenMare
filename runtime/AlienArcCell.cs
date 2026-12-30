using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Weapons;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

internal static partial class AlienArms
{
    internal const string ArcCell="ItemKrakenArcCell";
    private const float ArcCapacity=180000f;
    internal const int ArcCellLimit=5;
    private static Sprite arcCellIcon;
    private static Material arcCellShell;

    private static bool IsArcCell(Thing item)=>item && item is BatteryCell && item.PrefabName==ArcCell;

    private static void ConfigureArcCell(BatteryCell cell)
    {
        // Keep the native battery component, charger contacts, state indicator,
        // power ticks and save format. Only the weapon socket is selective.
        cell.SlotType=Slot.Class.Battery;
        cell.PowerMaximum=ArcCapacity;
        cell.DestroyChildrenOnDead=false;
        GearSlots(cell,ArcCellLimit-1,Slot.Class.Battery,ArcCell);
        cell.CreatedReagentMixture=new Reagents.ReagentMixture();
        if(Application.isBatchMode || GameManager.IsBatchMode || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        try{
            if(!arcCellIcon)arcCellIcon=ArcCellIcon();
            cell.Thumbnail=arcCellIcon;
            cell.Thumbnails=Array.Empty<Sprite>();
            if(AccessTools.Field(typeof(BatteryCell),"batteryRenderer")?.GetValue(cell) is not MeshRenderer body || !body)return;
            var materials=body.sharedMaterials;
            // Native BatteryCell changes material 1 as its charge changes.
            if(materials.Length<2 || !materials[0] || !materials[0].HasProperty("_Color"))return;
            if(!arcCellShell)arcCellShell=new Material(materials[0]){
                name="Titan arc cell housing",color=new Color(.62f,.36f,1f)};
            materials[0]=arcCellShell;
            body.sharedMaterials=materials;
        }catch(Exception ex){Debug.LogWarning("Titan Arc Cell appearance unavailable. "+ex.Message);}
    }

    // Store delivery only. Never refill a previously issued cell during
    // insertion, a save restore or a multiplayer join.
    internal static void PrepareArcCell(Thing item)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !IsArcCell(item))return;
        var cell=(BatteryCell)item;
        cell.PowerStored=cell.PowerMaximum;
        cell.UpdateBatteryState();
        cell.CurrentPowerPercentage=100;
    }

    // DynamicThing.MoveToSlot calls CanEnter when reconnecting saved parents.
    // Let an old weapon return its existing battery to the user. The live
    // socket rejects it on reinsertion, and Supply never lets it power a shot.
    private static bool RestoringCell(Thing item,Slot slot,ProjectileLauncher gun)
    {
        if(item is not BatteryCell cell || !cell || !cell.CanPickup || cell.IsBeingDestroyed ||
           cell.ParentSlot!=null || cell.SlotType!=Slot.Class.Battery || !slot.IsEmpty())return false;
        if(GameManager.GameState is GameState.Joining or GameState.Waiting or GameState.Loading)return true;
        return cell.ParentReferenceId==gun.ReferenceId && DynamicThing.AwaitingMoveWhenReady.Contains(cell);
    }

    private static float CellCharge(BatteryCell cell) =>
        GameManager.RunSimulation ? cell.PowerStored : cell.PowerMaximum*(.01f*cell.CurrentPowerPercentage);

    private static BatteryCell SpareArcCell(ProjectileLauncher gun)
    {
        var human=gun.RootParentHuman;
        var pack=Pack(human);
        if(!pack || pack.IsBeingDestroyed)return null;
        var current=gun.Slots[0].Get<BatteryCell>();
        float top=IsArcCell(current) && !current.IsBroken ? CellCharge(current) : 0;
        int cost=Joules(gun.PrefabName);
        BatteryCell best=null;
        foreach(var slot in pack.Slots){
            // Search cargo only. Never remove an installed power source.
            if(slot.Type!=Slot.Class.None || slot.IsLocked || !slot.Get())continue;
            var item=slot.Get();
            if(item.PrefabName==Box){
                if(item.ParentSlot!=slot || item.IsBeingDragged || item.IsBeingDestroyed || item.IsBroken)continue;
                foreach(var inner in item.Slots)Check(inner);
            }else Check(slot);
        }
        return best;

        void Check(Slot slot)
        {
            if(slot.IsLocked || slot.Get() is not BatteryCell root || !IsArcCell(root) ||
               root.IsBeingDestroyed || root.IsBeingDragged || root.ParentSlot!=slot ||
               root.RootParentHuman!=human)return;
            // A legacy regular battery can only be returned to ordinary cargo.
            if(current && !IsArcCell(current) && (slot.Parent!=pack || root.HasOccupiedSlot))return;
            bool canLift=true, carrier=current && !current.IsBroken && !current.HasOccupiedSlot;
            bool canReturn=!current || CanGroup(root);
            foreach(var child in root.Slots){
                if(child.IsEmpty())continue;
                if(child.IsLocked || child.Get() is not BatteryCell cell || !IsArcCell(cell) ||
                   cell.IsBeingDestroyed || cell.IsBeingDragged || cell.ParentSlot!=child || cell.HasOccupiedSlot){
                    canLift=false;
                    continue;
                }
                if(!cell.IsBroken)carrier=true;
                if(canReturn)Consider(cell);
            }
            if(canLift && (carrier || !root.HasOccupiedSlot))Consider(root);
        }
        void Consider(BatteryCell cell)
        {
            if(cell.IsBroken)return;
            float charge=CellCharge(cell);
            if(!float.IsFinite(charge) || charge<cost || charge<top)return;
            if(charge==top && (!best || !best.HasOccupiedSlot || cell.HasOccupiedSlot))return;
            top=charge;
            best=cell;
        }
    }

    private static void ReloadArcCell(ProjectileLauncher gun,long expected,Cycle timer,double now)
    {
        var well=gun.Slots[0];
        var current=well.Get();
        if(well.IsLocked || (current ? current.ReferenceId!=expected || current.IsBeingDestroyed ||
            current.IsBeingDragged : expected!=0 || !well.IsEmpty()))return;
        var spare=SpareArcCell(gun);
        if(!spare || spare.ParentSlot is not {} source)return;
        if(spare.HasOccupiedSlot){
            if(!LiftArcCell(spare,source,well,current))return;
        }else{
            if(!Slot.AllowSwap(source,well))return;
            if(current)OnServer.SwapSlots(source,well);
            else OnServer.MoveToSlot(spare,well);
            if(well.Get()!=spare)return;
        }
        timer.NextShot=timer.NextRequest=timer.ReloadUntil=now+ReloadTime(gun);
    }

    // When the outer cell is the best one, use another real cell to hold the
    // rest. No free cargo slot, charge transfer or item creation is required.
    private static bool LiftArcCell(BatteryCell root,Slot source,Slot well,DynamicThing old)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || (old && !IsArcCell(old)))return false;
        var next=old as BatteryCell;
        if(!next || next.IsBroken){
            next=null;
            foreach(var s in root.Slots)
                if(s.Get() is BatteryCell cell && !cell.IsBroken){next=cell;break;}
        }
        if(!next || next.HasOccupiedSlot || next.Slots.Count!=ArcCellLimit-1)return false;
        var moves=new System.Collections.Generic.List<(DynamicThing item,Slot from,Slot to)>(7);
        try{
            Move(next,null);
            int i=0;
            foreach(var s in root.Slots)
                if(s.Get() is BatteryCell member)Move(member,next.Slots[i++]);
            if(old && next!=old)Move(old,next.Slots[i]);
            Move(root,well);
            Move(next,source);
            return true;
        }catch(Exception ex){
            for(int i=moves.Count-1;i>=0;i--){
                var (item,from,to)=moves[i];
                if(!item || item.ParentSlot!=to || (from!=null && !from.IsEmpty()))continue;
                try{Place(item,from);}catch(Exception e){Debug.LogWarning(e.Message);}
            }
            Debug.LogWarning("Titan Arc Cell reload interrupted. "+ex.Message);
            return false;
        }
        void Move(DynamicThing item,Slot to)
        {
            if(to!=null && !Slot.AllowMove(item,to))throw new InvalidOperationException("Slot refused cell.");
            moves.Add((item,item.ParentSlot,to));
            Place(item,to);
            if(item.ParentSlot!=to || (to!=null && to.Get()!=item))throw new InvalidOperationException("Move refused.");
        }
        static void Place(DynamicThing item,Slot to)
        {
            if(to==null)OnServer.MoveToWorld(item);
            else OnServer.MoveToSlot(item,to);
        }
    }

    private static Sprite ArcCellIcon()
    {
        const int size=64;
        var pixels=new Color32[size*size];
        var dark=new Color32(26,34,48,255);
        var metal=new Color32(106,137,159,255);
        var gold=new Color32(255,177,65,255);
        var cyan=new Color32(76,248,245,255);
        var violet=new Color32(137,70,244,255);
        void Band(Color32 color,int x,int y,int w,int h){
            Vector2Int P(int u,int v)=>new(Mathf.RoundToInt(32+.86f*u+.5f*v),Mathf.RoundToInt(31+.86f*v-.5f*u));
            RodVisuals.FillIconFace(pixels,size,color,P(x,y),P(x+w,y),P(x+w,y+h),P(x,y+h));
        }
        Band(gold,-5,21,10,7);
        Band(dark,-13,-23,26,47);
        Band(metal,-11,-20,22,41);
        Band(violet,-10,-15,20,30);
        Band(dark,6,-15,4,30);
        Band(cyan,-10,15,20,3);
        Band(cyan,-10,-18,20,3);
        Band(gold,-11,21,22,2);
        var white=new Color32(235,255,255,255);
        RodVisuals.FillIconFace(pixels,size,white,new(32,42),new(40,42),new(31,29),new(24,29));
        RodVisuals.FillIconFace(pixels,size,white,new(29,33),new(38,33),new(23,20));
        return RodVisuals.CreateIcon(pixels,size,"Titan Arc Cell");
    }

    private static void ReleaseArcCellArt()
    {
        ReleaseIcon(ref arcCellIcon);
        if(arcCellShell)Object.Destroy(arcCellShell);
        arcCellShell=null;
    }
}
