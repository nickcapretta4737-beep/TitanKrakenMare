using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

[HarmonyPatch]
internal static class AuroraUniformLook
{
    private static readonly Dictionary<Mesh,(Material cloth,int slot)> prints=new();
    private static readonly List<Object> assets=new();
    private static Sprite icon;
    private static T Own<T>(T asset) where T:Object
    {
        assets.Add(asset);
        return asset;
    }

    internal static void Fit(Item item)
    {
        if(GameManager.IsBatchMode || Application.isBatchMode || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null ||
           item is not Uniform uniform || item.PrefabName!=AuroraUniform.Id)return;
        try{
            var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
            if(!shader)return;
            if(!icon){
                icon=Own(RodVisuals.CreateIcon(AuroraUniformWeave.Icon(),AuroraUniformWeave.IconSize,"Aurora uniform"));
                Own(icon.texture);
            }
            item.Thumbnail=icon;
            item.Thumbnails=Array.Empty<Sprite>();
            var folded=item.GetComponent<MeshFilter>();
            var display=item.GetComponent<MeshRenderer>();
            if(folded && display && folded.sharedMesh && folded.sharedMesh.subMeshCount==1){
                var fabric=Print(shader,folded.sharedMesh,0,true);
                if(fabric)display.sharedMaterial=fabric;
            }
            // Skin and cloth are in opposite orders on the two body rigs.
            foreach(var kit in new[]{uniform._clothingMale,uniform._clothingFemale}){
                if(!kit || !kit.SkinnedMeshRenderer || kit.SkinMaterialIndex is not (0 or 1))continue;
                var mesh=kit.SkinnedMeshRenderer.sharedMesh;
                if(mesh && mesh.subMeshCount==2)Print(shader,mesh,1-kit.SkinMaterialIndex,false);
            }
        }catch(Exception ex){
            Debug.LogWarning("Titan Aurora uniform artwork unavailable. "+ex.Message);
        }
    }

    private static Material Print(Shader shader,Mesh mesh,int slot,bool folded)
    {
        if(prints.TryGetValue(mesh,out var hit))return hit.cloth;
        if(!mesh.isReadable)return null;
        int size=folded?256:512;
        var ink=AuroraUniformPrint.Project(mesh.vertices,mesh.uv,mesh.GetTriangles(slot),size,folded);
        var palette=AuroraMesh.Palette(3);
        var pixels=new Color32[ink.Length];
        Texture2D Sheet(bool luminous)
        {
            for(int i=0;i<ink.Length;i++)
                pixels[i]=luminous && ink[i]<AuroraMesh.Glow ? default : palette[ink[i]];
            var sheet=Own(new Texture2D(size,size,TextureFormat.RGBA32,true){
                name=luminous?"Aurora coolant":"Aurora technical weave",
                filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp
            });
            sheet.SetPixels32(pixels);
            sheet.Apply(true,true);
            return sheet;
        }
        var cloth=Own(RodVisuals.Material(shader,"Aurora uniform",Color.white,.12f,.38f));
        cloth.mainTexture=Sheet(false);
        if(cloth.HasProperty("_EmissionMap") && cloth.HasProperty("_EmissionColor")){
            cloth.SetTexture("_EmissionMap",Sheet(true));
            cloth.SetColor("_EmissionColor",Color.white*1.34f);
            cloth.EnableKeyword("_EMISSION");
        }
        prints.Add(mesh,(cloth,slot));
        return cloth;
    }

    // CopyRenderer has just applied the vanilla rig and skin. Change only
    // this avatar's cloth slot, never the shared kit or a full suit. Native
    // clothing changes clear the material on unequip or a wardrobe refresh.
    [HarmonyPostfix,HarmonyPatch(typeof(PlayerCosmeticsBehaviour),nameof(PlayerCosmeticsBehaviour.ApplyClothing))]
    private static void Wear(PlayerCosmeticsBehaviour __instance,KitItem __0,Human ____human)
    {
        if(!__0 || !____human || ____human.UniformSlot?.Get()?.PrefabName!=AuroraUniform.Id ||
            !____human.ShowUniform || !__0.SkinnedMeshRenderer)return;
        var body=__instance.BodyRenderer;
        if(!body || !body.sharedMesh || body.sharedMesh!=__0.SkinnedMeshRenderer.sharedMesh ||
           !prints.TryGetValue(body.sharedMesh,out var print) || !print.cloth)return;
        var layers=body.sharedMaterials;
        if(layers.Length!=2 || layers[print.slot]==print.cloth)return;
        layers[print.slot]=print.cloth;
        body.sharedMaterials=layers;
    }

    internal static void Dispose()
    {
        prints.Clear();
        foreach(var asset in assets)if(asset)Object.Destroy(asset);
        assets.Clear();
        icon=null;
    }
}
