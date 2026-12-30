using System;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

internal static partial class Sea
{
    // A missing sample is transient. Keep it distinct from solid ground so a
    // channel can be checked again without admitting water on this pass.
    internal static bool? AirAt(Vector3 p)
    {
        var tree=VoxelTerrain.Octree;
        var original=VoxelTerrain.ReadOnlyOctree;
        if(tree?.Root==null || original==null || !ReferenceEquals(tree.MasterTree,original))return null;
        var pos=p-VoxelConstants.TerrainMeshOffset;
        var sample=new Vector3Int(Mathf.FloorToInt(p.x),Mathf.FloorToInt(pos.y),Mathf.FloorToInt(p.z));
        var lower=sample+VoxelConstants.OriginOffsetInt;
        var upper=lower+Vector3Int.up;
        if(tree.OutsideBounds(lower) || tree.OutsideBounds(upper))return false;
        try{
            if(!Density(lower,out float a) || !Density(upper,out float b))return null;
            return Mathf.Lerp(a,b,pos.y-sample.y)<.5f;
        }catch(NullReferenceException){
            // CollapseUp can detach the child array inside the native walk.
            return null;
        }

        bool Density(Vector3Int point,out float density)
        {
            density=0;
            // Subdivide publishes the array before all eight children exist.
            // The native GetDensityWorldSpace dereferences a missing child.
            var info=tree.Get(point,out var node,out var local);
            if(node==null || !node.IsLeaf)return false;
            if(!node.IsModified){
                var partner=node.PartnerNode;
                if(!partner.IsValid || partner.OctTreeIndex>=original.Octrees.Length ||
                   original.Octrees[partner.OctTreeIndex]==null)return false;
                info=original.Get(partner,local,(sbyte)tree.MaxDepth);
            }
            if(info.Depth<0)return false;
            density=VoxelTerrain.DensityToFloat(info.Density);
            return true;
        }
    }
}
