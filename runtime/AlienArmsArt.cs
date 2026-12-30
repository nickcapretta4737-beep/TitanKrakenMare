using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Weapons;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Builder = KrakenMare.RodVisuals.ModelBuilder<KrakenMare.AlienArms.Finish>;

namespace KrakenMare;

internal static partial class AlienArms
{
    internal enum Finish { Carbon, Alloy, Enamel, Stripe, Sight, Teal, Brass, Violet }
    private static Material[] metals;
    private static Sprite caseIcon;
    private static readonly Vector3 CaseSize=new(.32f,.20f,.18f);
    private static readonly Dictionary<string,RodVisuals.Model> bodies=new();

    private static void ReleaseArt()
    {
        ResetMotion();
        foreach(var body in bodies.Values)if(body.Mesh)Object.Destroy(body.Mesh);
        bodies.Clear();
        if(metals!=null)foreach(var mat in metals)if(mat)Object.Destroy(mat);
        metals=null;
        ReleaseIcon(ref caseIcon);
        ReleaseWeapons();
        for(int i=0;i<ammoIcons.Length;i++)ReleaseIcon(ref ammoIcons[i]);
    }

    private static void ReleaseIcon(ref Sprite icon)
    {
        if(!icon)return;
        var pixels=icon.texture;
        Object.Destroy(icon);
        if(pixels)Object.Destroy(pixels);
        icon=null;
    }

    private static void Model(Item item,string id)
    {
        bool magazine=IsAmmo(id),caseItem=id==Box;
        if(item is ProjectileLauncher launcher){
            launcher.GripType=HandPosition.PistolGrip;
            FitFiringGrip(launcher);
        }
        FitCollider(item,item.GetComponent<BoxCollider>(),caseItem?new Bounds(Vector3.zero,CaseSize):
            magazine?AmmoBounds:GunBounds(id));
        if(Application.isBatchMode || GameManager.IsBatchMode || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;

        string key=caseItem?"Ammunition case":id;
        if(!bodies.TryGetValue(id,out var body) || !body.Mesh){
            if(!caseItem && !magazine){
                if(!BuildWeapon(id,out body))return;
            }else{
                if(metals==null){
                    var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
                    if(!shader)return;
                    metals=new[]{
                        RodVisuals.Material(shader,"matte grip",new Color(.079f,.097f,.116f),.13f,.22f),
                        RodVisuals.Material(shader,"brushed metal",new Color(.365f,.435f,.476f),.67f,.43f),
                        RodVisuals.Material(shader,"ivory housing",new Color(.798f,.770f,.66f),.31f,.37f),
                        RodVisuals.Material(shader,"safety orange",new Color(.98f,.265f,.049f),.25f,.44f),
                        RodVisuals.Material(shader,"low light sights",new Color(.22f,.95f,.81f),.04f,.48f),
                        RodVisuals.Material(shader,"teal enamel",new Color(.02f,.78f,.72f),.18f,.38f),
                        RodVisuals.Material(shader,"brass",new Color(.93f,.60f,.17f),.66f,.4f),
                        RodVisuals.Material(shader,"ion glass",new Color(.54f,.23f,.96f),.22f,.57f)
                    };
                    if(metals[(int)Finish.Sight].HasProperty("_EmissionColor")){
                        metals[(int)Finish.Sight].EnableKeyword("_EMISSION");
                        metals[(int)Finish.Sight].SetColor("_EmissionColor",new Color(.07f,.46f,.32f));
                        metals[(int)Finish.Violet].EnableKeyword("_EMISSION");
                        metals[(int)Finish.Violet].SetColor("_EmissionColor",new Color(.33f,.07f,.79f));
                    }
                }
                var model=new Builder(metals);
                if(caseItem)CaseArt(model);
                else MagazineArt(model,id);
                bodies[id]=body=model.Build("Blackwater / "+key);
            }
        }
        var icon=caseItem?CaseIcon():magazine?AmmoIcon(id):gunIcons[(int)KindOf(id)];
        if(icon){
            item.Thumbnail=icon;
            item.Thumbnails=Array.Empty<Sprite>();
        }
        var filter=item.GetComponent<MeshFilter>();
        var renderer=item.GetComponent<MeshRenderer>();
        if(item is ProjectileLauncher gun){
            // Build once in the private prefab. Thing.Awake registers the
            // three visual children for both local and remote hand layers.
            var shell=RodVisuals.AddRenderer(gun.transform,ShellName,body,true).transform;
            RodVisuals.AddRenderer(shell,SlideName,bodies[id+SlideName],true);
            RodVisuals.AddRenderer(shell,InsertName,bodies[id+InsertName],true);
            if(gun.MuzzleFlashTransform && gun.MuzzleFlashTransform.parent==gun.transform)
                gun.MuzzleFlashTransform.SetParent(shell,false);
            if(renderer)Object.DestroyImmediate(renderer);
            if(filter)Object.DestroyImmediate(filter);
            return;
        }
        if(caseItem){
            // Keep donor interaction transforms and colliders. Remove only
            // the cardboard shell from this private clone before the game's
            // renderer cache scans inactive children in Thing.Awake.
            if(!filter)filter=item.gameObject.AddComponent<MeshFilter>();
            if(!renderer)renderer=item.gameObject.AddComponent<MeshRenderer>();
            foreach(var old in item.GetComponentsInChildren<MeshRenderer>(true)){
                if(old==renderer || old.CompareTag("UIHelper") || old.CompareTag("ExcludeFromBounds"))continue;
                var mesh=old.GetComponent<MeshFilter>();
                if(!mesh || !mesh.sharedMesh)continue;
                Object.DestroyImmediate(old);
                Object.DestroyImmediate(mesh);
            }
            renderer.enabled=true;
        }
        filter.sharedMesh=body.Mesh;
        renderer.sharedMaterials=body.Materials;
    }

    private static void FitCollider(Item item,BoxCollider solid,Bounds envelope)
    {
        if(!solid || solid.isTrigger){
            solid=Array.Find(item.GetComponentsInChildren<BoxCollider>(true),
                c=>c&&!c.isTrigger&&!c.CompareTag("UIHelper"));
        }
        if(!solid)return;
        // Match the same physical envelope on the headless host, including
        // donors which keep their collision shape under a rotated child.
        var local=solid.transform.worldToLocalMatrix*item.transform.localToWorldMatrix;
        var bounds=new Bounds(local.MultiplyPoint3x4(envelope.center),Vector3.zero);
        for(int i=0;i<8;i++){
            var corner=envelope.center+Vector3.Scale(envelope.size,new Vector3((i&1)==0?-.5f:.5f,
                (i&2)==0?-.5f:.5f,(i&4)==0?-.5f:.5f));
            bounds.Encapsulate(local.MultiplyPoint3x4(corner));
        }
        solid.center=bounds.center;
        solid.size=bounds.size;
    }

    // A gasketed enamel case with a folded bail, steel corner guards and
    // a cartridge stencil on either broad face, independent of the load.
    private static void CaseArt(Builder b)
    {
        b.Box(new(0,-.024f,0),new(.302f,.128f,.16f),Finish.Enamel);
        b.Box(new(0,-.092f,0),new(.316f,.016f,.174f),Finish.Carbon);
        b.Box(new(0,.037f,0),new(.314f,.013f,.17f),Finish.Carbon);
        b.Box(new(0,.049f,0),new(.32f,.014f,.175f),Finish.Stripe);
        b.Box(new(0,.065f,0),new(.316f,.018f,.173f),Finish.Alloy);
        b.Box(new(0,.075f,0),new(.297f,.006f,.15f),Finish.Enamel);
        b.Box(new(0,.089f,.024f),new(.133f,.021f,.025f),Finish.Carbon);
        foreach(int side in new[]{-1,1}){
            b.Box(new(.061f*side,.085f,0),new(.012f,.014f,.054f),Finish.Alloy);
            b.Box(new(.061f*side,.08f,-.023f),new(.026f,.013f,.018f),Finish.Carbon);
            b.Box(new(.154f*side,-.013f,0),new(.009f,.027f,.096f),Finish.Carbon);
            b.Box(new(.158f*side,-.003f,0),new(.004f,.009f,.096f),Finish.Alloy);
            b.Box(new(0,-.027f,.081f*side),new(.122f,.088f,.006f),Finish.Carbon);
            for(int i=-1;i<=1;i++){
                float x=i*.033f,z=.085f*side;
                b.Box(new(x,-.033f,z),new(.019f,.034f,.004f),Finish.Stripe);
                b.Box(new(x,-.055f,z),new(.023f,.006f,.004f),Finish.Stripe);
                b.Tube(new(x,-.016f,z*.96f),new(x,.003f,z*.99f),.009f,.002f,6,Finish.Enamel);
            }
            foreach(int end in new[]{-1,1}){
                b.Box(new(.144f*end,-.029f,.077f*side),new(.025f,.118f,.018f),Finish.Alloy);
                b.Box(new(.099f*end,.021f,.082f*side),new(.035f,.082f,.011f),Finish.Carbon);
                b.Box(new(.099f*end,.015f,.086f*side),new(.024f,.045f,.006f),Finish.Alloy);
                b.Box(new(.099f*end,-.006f,.087f*side),new(.026f,.009f,.006f),Finish.Stripe);
            }
        }
    }

    // Use the same thumbnail rasterizer as the Blackwater lightning rod.
    // Exaggerate the marking so it stays legible in a small inventory slot.
    private static Sprite CaseIcon()
    {
        if(caseIcon)return caseIcon;
        const int size=64;
        var pixels=new Color32[size*size];
        Color32 carbon=new(23,31,38,255), steel=new(99,119,132,255), ivory=new(221,215,189,255),
            shadow=new(121,125,122,255), orange=new(255,104,21,255), bright=new(255,244,208,255);
        void Face(Color32 c,params Vector2Int[] points)=>RodVisuals.FillIconFace(pixels,size,c,points);
        Face(carbon,new(3,15),new(45,8),new(61,18),new(61,45),new(19,52),new(3,42));
        Face(ivory,new(5,18),new(44,11),new(44,31),new(5,38));
        Face(shadow,new(46,11),new(59,19),new(59,39),new(46,31));
        Face(steel,new(4,39),new(45,32),new(60,41),new(60,45),new(19,51),new(4,42));
        Face(bright,new(6,42),new(44,36),new(57,44),new(19,50));
        Face(orange,new(4,34),new(45,27),new(45,31),new(4,38));
        Face(new Color32(193,61,20,255),new(46,27),new(60,36),new(60,40),new(46,31));
        Face(carbon,new(49,25),new(56,29),new(56,32),new(49,28));
        Face(carbon,new(20,44),new(39,41),new(43,44),new(24,47));
        for(int end=0;end<2;end++){
            int x=8+30*end,y=37-5*end;
            Face(carbon,new(x,y),new(x+4,y-1),new(x+4,y-12),new(x,y-11));
            Face(steel,new(x+1,y-2),new(x+3,y-2),new(x+3,y-8),new(x+1,y-8));
        }
        Face(carbon,new(14,18),new(36,14),new(36,27),new(14,31));
        for(int i=0;i<3;i++){
            int x=17+6*i,y=20-i;
            Face(orange,new(x,y),new(x+3,y),new(x+3,y+6),new(x,y+6));
            Face(bright,new(x,y+7),new(x+3,y+7),new(x+1,y+9));
        }
        caseIcon=RodVisuals.CreateIcon(pixels,size,"Blackwater ammunition case");
        return caseIcon;
    }

}
