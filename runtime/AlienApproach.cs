using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Objects.Structures;
using UnityEngine;
using AccessBridge=Objects.Pipes.AccessBridge;

namespace KrakenMare;

internal static partial class AlienTerrain
{
    // Share only candidate coordinates across a pack's planning burst. Every
    // hunter checks its own bank and the current support before using one.
    private const int StairSlots=5, EntrySlots=12;
    private static readonly Collider[] approaches=new Collider[384];
    private static readonly (Vector3 Center,long Id,float Score)[] entries=new (Vector3,long,float)[StairSlots+EntrySlots];
    private static readonly (Vector3 Fixed,Vector3 Tip,long Id)[] spans=new (Vector3,Vector3,long)[8];
    private static int spanCount;
    private static readonly Vector3[] sides={ Vector3.right,Vector3.left,Vector3.forward,Vector3.back };
    private static Vector3 searchStart,searchTarget;
    private static double searchedAt=double.NegativeInfinity;

    private static bool Incline(string name) =>
        name.StartsWith("StructureStair",StringComparison.Ordinal) ||
        name.StartsWith("StructureRamp",StringComparison.Ordinal) ||
        LightningFrameProtection.AirtightShape(name) is 23 or 33 or 46 or 51 or 52 or 59 or
            >=1 and <=7 or 9 or 10 or 11 or 28 or 30 or 32 or 53 or 60 or 69 or 70;

    // Drop interior bays before ranking nearby decks. A line of handrails
    // can otherwise hide the open end of a long pier from the shortlist.
    private static bool OpenEdge(Vector3 center)
    {
        foreach(var side in sides){
            var adjacent=center+side*2f;
            bool occupied=false;
            for(int i=0;i<2 && !occupied;i++){
                var cell=GridController.World.GetCell(new WorldGrid(adjacent+Vector3.up*(i*1.9f)));
                if(cell==null)continue;
                foreach(var part in cell.AllStructures)
                    if(Sound(part) && (part is Frame or Floor || part.PrefabName=="StructureRailing")){
                        occupied=true;
                        break;
                    }
            }
            if(!occupied)return true;
        }
        return false;
    }

    private static void FindApproaches(Vector3 start,Vector3 target)
    {
        Array.Clear(entries,0,entries.Length);
        spanCount=0;
        int count=Physics.OverlapSphereNonAlloc(start,30f,approaches,
            Physics.DefaultRaycastLayers & ~(1 << (int)Layers.Terrain),QueryTriggerInteraction.Ignore);
        try{
            for(int i=0;i<count;i++){
                var part=approaches[i] ? Part(approaches[i]) : null;
                if(!part || !part.IsStructureCompleted || !Footing(part,approaches[i]))continue;
                if(part is AccessBridge bridge){
                    int index=0;
                    while(index<spanCount && spans[index].Id!=part.ReferenceId)index++;
                    if(index==spanCount && index<spans.Length && Footing(bridge) &&
                       Deck(bridge).Ends(out var fixedEnd,out var movingEnd))
                        spans[spanCount++]=(fixedEnd,movingEnd,part.ReferenceId);
                    continue;
                }
                bool stairs=Incline(part.PrefabName);
                if(!stairs && part is not (Frame or Floor))continue;
                var center=part.CenterPosition;
                if(center.y<start.y-4f || center.y>start.y+7f)continue;
                float score=(center-start).magnitude+.42f*(center-target).magnitude;
                int first=stairs ? 0 : StairSlots,end=stairs ? StairSlots : entries.Length;
                int j=first;
                while(j<end && entries[j].Id!=0 && entries[j].Score<=score && entries[j].Id!=part.ReferenceId)j++;
                if(j==end || entries[j].Id==part.ReferenceId || !stairs && !OpenEdge(center))continue;
                for(int k=end-1;k>j;k--)entries[k]=entries[k-1];
                entries[j]=(center,part.ReferenceId,score);
            }
        }finally{Array.Clear(approaches,0,count);}
        searchStart=start;
        searchTarget=target;
        searchedAt=Titan.SurfaceTime;
    }

    private static void RefreshApproaches(Vector3 start,Vector3 target)
    {
        double age=Titan.SurfaceTime-searchedAt;
        if(age<0 || age>.4d || (start-searchStart).sqrMagnitude>49f || (target-searchTarget).sqrMagnitude>16f)
            FindApproaches(start,target);
    }

    // Bias the bounded search toward the end on the hunter's bank. Do not
    // require a straight, dry line to the entrance: a turn on a pier or ramp
    // is often what makes the bridge reachable in the first place.
    internal static long BridgeHint(Vector3 start,Vector3 target,float sea,Structure floor,
        out Vector3 entry,out Vector3 exit)
    {
        RefreshApproaches(start,target);
        entry=exit=default;
        long id=0;
        float best=float.PositiveInfinity;
        for(int i=0;i<spanCount;i++){
            var (a,b,reference)=spans[i];
            if(floor is AccessBridge && floor.ReferenceId!=reference)continue;
            var span=b-a;
            if(Vector3.Dot(target-start,span)<0){(a,b)=(b,a);span=-span;}
            // Skip spans parallel to the bank or wholly behind the quarry.
            // A hunter already on the bridge may resume partway across.
            if(Vector3.Dot(target-b,span)<-6f ||
               floor is not AccessBridge && Vector3.Dot(start-a,span)>6f)continue;
            float score=(a-start).magnitude+(b-target).magnitude;
            if(score>=best || !Ground(a+Vector3.up*.55f,1f,sea,out var first,out var from,true) ||
               from is not AccessBridge || from.ReferenceId!=reference || !Footing(from) ||
               !Ground(b+Vector3.up*.55f,1f,sea,out var last,out var to,true) || to!=from)continue;
            entry=first;
            exit=last;
            best=score;
            id=reference;
        }
        return id;
    }

    // Coarse guidance only. The planner and actual strides still check body
    // clearance, continuity, folded spans and climbing faces independently.
    internal static bool ApproachHint(Vector3 start,Vector3 target,float sea,out Vector3 hint)
    {
        hint=default;
        RefreshApproaches(start,target);
        int probes=88;
        for(int i=0;i<entries.Length && probes>0;i++){
            var (center,id,_)=entries[i];
            if(id==0)continue;
            var offset=center-start;
            offset.y=0;
            if(offset.sqrMagnitude<2.25f || offset.sqrMagnitude>900f)continue;
            probes--;
            if(!Ground(center+Vector3.up*1.45f,3f,sea,out var top,out var floor,true) ||
               floor.ReferenceId!=id || !floor.IsStructureCompleted)continue;
            if(i<StairSlots && SameBank(start,top,sea,ref probes)){
                hint=top;
                return true;
            }
            foreach(var side in sides){
                if(--probes<0)return false;
                var outside=top+side*1.45f;
                if(!Ground(outside+Vector3.up*.55f,2.95f,sea,out var soil,out var part) || part ||
                   Blocked(top+Vector3.up*.52f,outside+Vector3.up*.52f,out _,out _) ||
                   !SameBank(start,soil,sea,ref probes))continue;
                // The straight line to the middle of a stair over water
                // can be wet even when the low end is on this very beach.
                hint=i<StairSlots || (soil-start).sqrMagnitude<2f ? top : soil;
                return true;
            }
        }
        return false;
    }

    private static bool SameBank(Vector3 start,Vector3 end,float sea,ref int probes)
    {
        int count=Mathf.CeilToInt((end-start).magnitude/1.3f);
        float y=start.y;
        for(int i=1;i<count;i++){
            if(--probes<0)return false;
            var at=Vector3.Lerp(start,end,(float)i/count);
            at.y=y+2.3f;
            if(!Ground(at,4.6f,sea,out var p,out _))return false;
            y=p.y;
        }
        return Mathf.Abs(y-end.y)<=2.3f;
    }
}
