using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using CharacterCustomisation;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

// The folded suit and the worn suit have quite different proportions.
// Draw one extra mesh in each case. The helmet uses the same outer shell
// in both states, separate from the visor, frost and first-person overlay.
internal static partial class ExpeditionPlates
{
    private static Mesh worn,folded,helmet,nativeSuit;
    private static Sprite suitIcon,helmetIcon;
    private static Material finish;
    private static Texture2D colours,lights;
    private static int jointCount;

    internal static void Fit(Item item,bool head)
    {
        if(GameManager.IsBatchMode || Application.isBatchMode || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        try{
            if(!finish)CreateFinish();
            if(!finish)return;
            var parent=item.transform;
            if(head){
                // Mount to the rigid shell, never to the opening glass.
                var shell=parent.Find("ItemHardSuitHelmet");
                if(shell)parent=shell;
                if(!helmet)helmet=HelmetShell();
                if(!helmetIcon)helmetIcon=Icon(true);
            }else{
                if(!folded)folded=SuitShell();
                if(!suitIcon)suitIcon=Icon(false);
            }
            item.Thumbnail=head?helmetIcon:suitIcon;
            item.Thumbnails=Array.Empty<Sprite>();
            // Added before Thing.Awake so the renderer follows the game's
            // native occlusion, inventory, paint and local camera layers.
            var model=new RodVisuals.Model(head?helmet:folded,new[]{finish});
            RodVisuals.AddRenderer(parent,"Blackwater outer plates",model,true);
            if(!head && !worn)FitRig(item);
        }catch(Exception ex){
            // A cosmetic change must never make a saved wearable unavailable.
            Debug.LogWarning("Titan armour artwork unavailable. "+ex.Message);
        }
    }

    private static void FitRig(Item item)
    {
        // Build against the unposed donor skeleton, never a live player's
        // pose. Its mesh is marked non-readable. No vertex access is needed.
        // ItemHardSuit currently uses AdvancedSuit, whose private kit field
        // belongs to Suit. Also support the separate SuitBase hierarchy.
        var owner=item is Suit ? typeof(Suit) : typeof(SuitBase);
        var asset=AccessTools.Field(owner,"_suitAsset")?.GetValue(item) as KitItem;
        var source=asset?asset.SkinnedMeshRenderer:null;
        if(!source || !source.sharedMesh)throw new InvalidOperationException("Missing hardsuit skin.");
        var bones=source.bones;
        var poses=new Matrix4x4[bones.Length];
        var indices=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int i=0;i<bones.Length;i++){
            indices[bones[i].name]=i;
            poses[i]=bones[i].worldToLocalMatrix*source.transform.localToWorldMatrix;
        }
        worn=SuitShell(indices,poses);
        nativeSuit=source.sharedMesh;
        jointCount=bones.Length;
    }

    internal static void Wear(PlayerCosmeticsBehaviour wearer)
    {
        if(!worn || !finish)return;
        var body=wearer.BodyRenderer;
        var overlay=wearer.ArmorRenderer;
        if(!body || !overlay || overlay==body || overlay.sharedMesh || body.sharedMesh!=nativeSuit)return;
        var bones=body.bones;
        if(bones.Length!=jointCount)return;
        // These are the same transforms the game just mapped to the live
        // avatar. Native skinning handles movement, ragdolls and weapon IK.
        overlay.sharedMesh=worn;
        overlay.bones=bones;
        overlay.sharedMaterial=finish;
    }

    internal static void Dispose()
    {
        if(suitIcon)Object.Destroy(suitIcon.texture);
        if(helmetIcon)Object.Destroy(helmetIcon.texture);
        foreach(var asset in new Object[]{suitIcon,helmetIcon,helmet,folded,worn,finish,colours,lights})
            if(asset)Object.Destroy(asset);
        nativeSuit=null;
    }

    private enum Tone { Seal, Carbon, Graphite, Alloy, Rim, Ceramic, Orange, Mint }

    // A point-filtered swatch per finish keeps all plate faces, fasteners,
    // bevels, hazard stripes and luminous indicators in one draw per shell.
    private static void CreateFinish()
    {
        var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
        if(!shader)return;
        // Keep raised edges legible in Titan's low light. The plate finish
        // is shared by the folded suit, the animated armour and the helmet.
        colours=Swatches("Blackwater plate finishes",new Color32[]{
            new(6,7,9,255),new(14,16,18,255),new(25,28,32,255),new(40,44,48,255),
            new(88,95,101,255),new(161,168,171,255),new(250,105,28,255),new(81,249,217,255)
        });
        finish=RodVisuals.Material(shader,"Blackwater hardplates",Color.white,.30f,.34f);
        finish.mainTexture=colours;
        if(finish.HasProperty("_EmissionMap") && finish.HasProperty("_EmissionColor")){
            var lit=new Color32[8];
            lit[(int)Tone.Mint]=new Color32(30,180,146,255);
            lights=Swatches("Blackwater status lamps",lit);
            finish.SetTexture("_EmissionMap",lights);
            finish.SetColor("_EmissionColor",Color.white);
            finish.EnableKeyword("_EMISSION");
        }
    }

    private static Texture2D Swatches(string name,Color32[] tones)
    {
        var tex=new Texture2D(tones.Length,1,TextureFormat.RGBA32,false){
            name=name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp
        };
        tex.SetPixels32(tones);
        tex.Apply(false,true);
        return tex;
    }

    // Dimensions and face offsets in millimetres in the native rest pose.
    // The local Z axis points outwards. The origin is the finished surface.
    private readonly struct Face
    {
        private readonly Vector3 centre;
        private readonly Quaternion basis;
        private Face(Vector3 point,Quaternion rotation){centre=point;basis=rotation;}
        internal Face(float x,float y,float z,float pitch=0,float yaw=0,float roll=0)
            : this(new Vector3(x,y,z),Quaternion.Euler(pitch,yaw,roll)){}
        internal static Face Limb(Vector3 point,Vector3 outside,Vector3 axis)=>
            new(point,Quaternion.LookRotation(Vector3.ProjectOnPlane(outside,axis),axis));
        internal Face Offset(float x,float y,float z,float roll=0)=>
            new(centre+basis*new Vector3(x,y,z),basis*Quaternion.Euler(0,0,roll));
        internal Vector3 Point(float x,float y,float z)=>(centre+basis*new Vector3(x,y,z))*.001f;
    }

    private sealed class Skin
    {
        private readonly List<Vector3> vertices=new();
        private readonly List<Vector2> uv=new();
        private readonly List<int> faces=new();
        private readonly List<BoneWeight> weights=new();
        private readonly Dictionary<string,int> joints;
        private readonly Vector3[] outer=new Vector3[8],inner=new Vector3[8],back=new Vector3[8];
        private int joint;
        internal Skin(Dictionary<string,int> bones=null)=>joints=bones;
        internal void Joint(string name){if(joints!=null)joint=joints[name];}

        private void Vertex(Vector3 p,Tone colour)
        {
            vertices.Add(p);
            uv.Add(new Vector2(((int)colour+.5f)/8f,.5f));
            if(joints!=null)weights.Add(new BoneWeight{boneIndex0=joint,weight0=1});
        }
        private void Tri(int a,int b,int c){faces.Add(a);faces.Add(b);faces.Add(c);}
        private void Cap(Vector3[] ring,Tone tone,bool reverse=false)
        {
            int start=vertices.Count;
            for(int i=0;i<8;i++)Vertex(ring[reverse?7-i:i],tone);
            for(int i=1;i<7;i++)Tri(start,start+i,start+i+1);
        }
        private void Band(Vector3[] low,Vector3[] high,Tone tone)
        {
            for(int i=0;i<8;i++){
                int j=(i+1)%8,k=vertices.Count;
                Vertex(low[i],tone);Vertex(low[j],tone);Vertex(high[j],tone);Vertex(high[i],tone);
                Tri(k,k+1,k+2);Tri(k,k+2,k+3);
            }
        }
        private static void Ring(Vector3[] loop,Face f,float w,float h,float z,float cut,float taper)
        {
            float top=w*.5f,bottom=top-taper,y=h*.5f;
            cut=Mathf.Min(cut,Mathf.Min(bottom,y)*.83f);
            loop[0]=f.Point(-bottom+cut,-y,z);loop[1]=f.Point(bottom-cut,-y,z);
            loop[2]=f.Point(bottom,-y+cut,z);loop[3]=f.Point(top,y-cut,z);
            loop[4]=f.Point(top-cut,y,z);loop[5]=f.Point(-top+cut,y,z);
            loop[6]=f.Point(-top,y-cut,z);loop[7]=f.Point(-bottom,-y+cut,z);
        }
        internal void Plate(Face f,float w,float h,float depth,float cut,Tone tone,float taper=0,Tone edge=Tone.Alloy)
        {
            float bevel=Mathf.Min(depth*.36f,Mathf.Min(w,h)*.073f);
            Ring(back,f,w,h,-depth,cut,taper);
            Ring(outer,f,w,h,-bevel,cut,taper);
            Ring(inner,f,w-2*bevel,h-2*bevel,0,cut*.72f,taper);
            Cap(back,Tone.Carbon,true);
            Band(back,outer,Tone.Carbon);
            Band(outer,inner,edge);
            Cap(inner,tone);
        }
        internal void Mark(Face surface,float x,float y,float w,float h,Tone tone,float roll=0)
        {
            Ring(inner,surface.Offset(x,y,.75f,roll),w,h,0,Mathf.Min(w,h)*.19f,0);
            Cap(inner,tone);
        }
        internal Mesh Build(string name,Matrix4x4[] poses=null)
        {
            var mesh=new Mesh{name=name};
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals();
            if(poses!=null){
                mesh.bindposes=poses;
                mesh.boneWeights=weights.ToArray();
            }
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
