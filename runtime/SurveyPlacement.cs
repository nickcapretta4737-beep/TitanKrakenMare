using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

[HarmonyPatch]
internal static class SurveyPlacement
{
    private static GameObject blueprint,lateCursor;
    private static Mesh silhouette;
    private static Material tint;
    private static long pressedDish;

    internal static void Configure(Beacon prefab,Transform graphicsRoot)
    {
        // Native item cursors expect a single renderer at the root and tint
        // its shared material. Keep both the geometry and tint private.
        var donor=prefab.Blueprint ? prefab.Blueprint.GetComponent<MeshRenderer>() : null;
        var original=donor ? donor.sharedMaterial : null;
        var shader=original ? original.shader : RodVisuals.FindShader("Sprites/Default");
        if(!shader)return;

        var parts=new List<CombineInstance>();
        var toItem=prefab.transform.worldToLocalMatrix;
        foreach(var filter in graphicsRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh=filter.sharedMesh;
            if(!mesh)continue;
            var pose=toItem*filter.transform.localToWorldMatrix;
            for(int i=0;i<mesh.subMeshCount;i++)
                parts.Add(new CombineInstance{mesh=mesh,subMeshIndex=i,transform=pose});
        }
        if(parts.Count==0)return;
        silhouette=new Mesh{name="Titan / deployed survey dish"};
        silhouette.CombineMeshes(parts.ToArray(),true,true);
        tint=original ? new Material(original) : new Material(shader);
        tint.name="Titan / survey placement";
        tint.color=new Color(0,1,0,.2f);
        blueprint=new GameObject(MissionBoard.SurveyId+"Blueprint");
        blueprint.transform.SetParent(Prefab.PrefabsGameObject.transform,false);
        if(donor)blueprint.layer=donor.gameObject.layer;
        blueprint.AddComponent<MeshFilter>().sharedMesh=silhouette;
        var renderer=blueprint.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=tint;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        prefab.Blueprint=blueprint;
    }

    // A late prefab registration can miss the inventory's initial cursor pass.
    [HarmonyPostfix,HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.UpdatePrecisionPlacement))]
    private static void EnsureCursor(DynamicThing __0)
    {
        if(InventoryManager.PrecisionPlaceCursor || !blueprint || !__0 || __0.PrefabName!=MissionBoard.SurveyId)return;
        if(!lateCursor)
        {
            lateCursor=Object.Instantiate(blueprint,InventoryManager.Instance.DynamicCursorParentTransform);
            lateCursor.tag="Cursor";
        }
        lateCursor.transform.rotation=Quaternion.identity;
        lateCursor.SetActive(true);
        InventoryManager.PrecisionPlaceCursor=lateCursor;
    }

    // Native precision placement commits on primary release. Enter after the
    // opening click has finished, leaving the next click to confirm placement.
    [HarmonyPostfix,HarmonyPatch(typeof(InventoryManager),"NormalMode")]
    private static void BeginPlacement(InventoryManager __instance)
    {
        if(!blueprint || InventoryManager.ActiveHandSlot?.Get() is not Beacon dish ||
            dish.PrefabName!=MissionBoard.SurveyId || dish.ReferenceId<=0)return;
        bool pressed=KeyManager.GetMouseDown("Primary");
        if(!pressed && !KeyManager.GetMouseUp("Primary"))return;
        long previous=pressedDish;
        pressedDish=0;
        if(InventoryManager.CurrentMode!=InventoryManager.Mode.Normal || KeyManager.InputState!=KeyInputState.Game ||
            __instance.ActionCoroutine!=null || __instance.InGameMenuOpen || MyGraphicsRaycaster.ShouldCast ||
            CursorManager.Instance.BlockCursorRaycast || CursorManager.CursorThing)return;
        var hit=CursorManager.CursorHit.collider;
        if(hit && hit.gameObject.layer!=(int)Layers.Terrain && !CursorManager.CursorTerrain.IsValid)return;
        if(pressed)
        {
            pressedDish=dish.ReferenceId;
            return;
        }
        if(previous!=dish.ReferenceId)return;
        InventoryManager.CurrentMode=InventoryManager.Mode.PrecisionPlacement;
        CursorManager.SetSelectionVisibility(false);
        CursorManager.ClearLastSelectionId();
        InventoryManager.UpdatePrecisionPlacement(dish);
    }

    internal static void Release()
    {
        if(lateCursor)Object.Destroy(lateCursor);
        if(blueprint)Object.Destroy(blueprint);
        if(silhouette)Object.Destroy(silhouette);
        if(tint)Object.Destroy(tint);
        blueprint=lateCursor=null;
        silhouette=null;
        tint=null;
        pressedDish=0;
    }
}
