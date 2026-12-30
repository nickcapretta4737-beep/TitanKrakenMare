using System;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

// A portable ground station. Only the azimuth mount moves. The native switch,
// battery slot and pickup colliders stay still throughout a sweep.
[HarmonyPatch]
internal sealed class SurveyDishView : MonoBehaviour
{
    private enum Finish { Carbon, Ceramic, Copper, Cell, Lamp }
    private static readonly Vector3 Panel=new(0,-.055f,.119f);
    private static readonly Quaternion Slope=Quaternion.Euler(-50,0,0);
    private static readonly Vector3 Axis=new Vector3(0,.76f,-.65f).normalized;
    private static readonly Vector3 Hub=Vector3.up*.041f;
    private const float Radius=.096f, Depth=.027f;
    // The original instrument is 0.2657 m high. Deploy at the height of
    // the built sentry (1.1154 m), with the original hand-sized carry pose.
    private const float Scale=4.2f;
    internal const float FootClearance=.139f*Scale;
    // Clear even a corner of the control panel, plus the chip's free space.
    internal const float ChipOffset=.18f*Scale+.24f;
    private static RodVisuals.Model chassis,rotor,bowl;
    private static Material[] palette,litBase,litRotor;
    private static Material scan;
    private static Sprite icon;
    [SerializeField] private MeshRenderer body,head;
    private Beacon owner;
    private bool running;

    internal static void Configure(Beacon prefab)
    {
        prefab.InventoryScale/=Scale;
        Controls(prefab);
        Fit(prefab);
        var view=prefab.gameObject.AddComponent<SurveyDishView>();
        if(GameManager.IsBatchMode || Application.isBatchMode ||
            SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        if(chassis==null && !Build())return;

        // Keep the donor's animated objects and StateMaterialChanger bindings
        // alive. Only retire their visible geometry on this private clone.
        Rod.ClearRenderers(prefab);
        foreach(var old in prefab.GetComponentsInChildren<MeshRenderer>(true))
            if(!old.CompareTag("UIHelper"))old.forceRenderingOff=true;
        var graphics=new GameObject("Deployed survey beacon").transform;
        graphics.SetParent(prefab.transform,false);
        graphics.localScale=Vector3.one*Scale;
        view.body=RodVisuals.AddRenderer(graphics,"Survey station",chassis,true).GetComponent<MeshRenderer>();
        view.head=RodVisuals.AddRenderer(graphics,"Azimuth drive",rotor,true).GetComponent<MeshRenderer>();
        RodVisuals.AddRenderer(view.head.transform,"Parabolic reflector",bowl,true);
        SurveyPlacement.Configure(prefab,graphics);
        if(!icon)icon=Icon();
        prefab.Thumbnail=icon;
        prefab.Thumbnails=Array.Empty<Sprite>();
    }

    private static void Controls(Beacon prefab)
    {
        // Keep the same interactable, index, animator, key binding and sounds.
        // A dedicated box prevents the donor's animated switch transform from
        // moving the click target away from the new panel.
        var action=prefab.Interactables.Find(i=>i.Action==InteractableType.OnOff);
        var original=action?.Collider;
        if(action!=null)
        {
            var template=original;
            if(!template)
                template=Prefab.Find<Structure>("StructureWallLight")?.Interactables
                    .Find(i=>i.Action==InteractableType.OnOff)?.Collider;
            var button=new GameObject("Survey scan switch"){layer=template ? template.gameObject.layer : prefab.gameObject.layer};
            button.transform.SetParent(prefab.transform,false);
            button.transform.localPosition=Panel*Scale;
            button.transform.localRotation=Slope;
            if(template)button.tag=template.tag;
            var hit=button.AddComponent<BoxCollider>();
            hit.size=new Vector3(.150f,.091f,.034f)*Scale;
            hit.center=Vector3.forward*(.009f*Scale);
            hit.isTrigger=!template || template.isTrigger;
            action.Collider=hit;
            action.FakeCollider=null;
            action.CacheBounds();
        }
        foreach(var c in prefab.GetComponentsInChildren<Collider>(true))
        {
            if(prefab.Interactables.Any(i=>i.Collider==c || i.FakeCollider==c) ||
                prefab.Slots.Any(slot=>slot.Collider==c))continue;
            if(c==original || !c.isTrigger && !c.CompareTag("UIHelper"))Object.DestroyImmediate(c);
        }
        // Leave the sloped panel accessible both from above and straight on.
        var baseHit=prefab.gameObject.AddComponent<BoxCollider>();
        baseHit.center=new Vector3(0,-.092f,0)*Scale;
        baseHit.size=new Vector3(.251f,.094f,.224f)*Scale;
        var dishHit=prefab.gameObject.AddComponent<BoxCollider>();
        dishHit.center=Vector3.up*(.041f*Scale);
        dishHit.size=new Vector3(.196f,.172f,.196f)*Scale;
        prefab.CenterOfMassOffset=Vector3.down*(.054f*Scale);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Thing),nameof(Thing.CachePrefabBounds))]
    private static void Fit(Thing __instance)
    {
        if(__instance.PrefabName!=MissionBoard.SurveyId)return;
        // Identical placement/slot dimensions on clients and headless hosts.
        var size=new Vector3(.256f,.266f,.274f)*Scale;
        __instance.Bounds=new Bounds(new Vector3(0,size.y*.5f-FootClearance,.023f*Scale),size);
        __instance.SurfaceArea=2f*(size.x*size.y+size.x*size.z+size.y*size.z)*__instance.SurfaceAreaScale;
    }

    private void Awake()
    {
        owner=GetComponent<Beacon>();
        if(owner)owner.OnParentChanged+=Moved;
    }

    private void Moved()
    {
        // Some native slots bypass InventoryScale. Never shrink the deployed
        // root, whose bounds also determine the precision placement height.
        if(owner.ParentSlot is { IsHandSlot:true, RealWorldScale:true })
            transform.localScale=Vector3.one/Scale;
        // Stowing or dropping an armed beacon cannot start a fresh survey.
        if(GameManager.RunSimulation && owner.ReferenceId>0 && !owner.IsCursor &&
            !owner.IsBeingDestroyed && owner.InteractOnOff!=null && owner.OnOff)
            OnServer.Interact(owner.InteractOnOff,0);
    }

    private void OnDestroy()
    {
        if(owner)owner.OnParentChanged-=Moved;
    }

    private void LateUpdate()
    {
        if(chassis==null || !owner || !head || !body)return;
        bool active=owner.ReferenceId>0 && !owner.IsCursor && !owner.IsBeingDestroyed &&
            owner.ParentSlot==null && SurveyDish.Running(owner);
        if(active!=running)
        {
            body.sharedMaterials=active ? litBase : chassis.Materials;
            head.sharedMaterials=active ? litRotor : rotor.Materials;
            running=active;
        }
        if(active && !WorldManager.IsGamePaused)
            head.transform.Rotate(0,75f*Time.deltaTime,0,Space.Self);
    }

    private static bool Build()
    {
        var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
        if(!shader)return false;
        palette=new[]{
            RodVisuals.Material(shader,"Survey graphite",new Color32(25,37,47,255),.45f,.37f),
            RodVisuals.Material(shader,"Survey ceramic",new Color32(222,224,204,255),.25f,.46f),
            RodVisuals.Material(shader,"Survey trim",new Color32(241,139,39,255),.55f,.43f),
            RodVisuals.Material(shader,"Survey blue cells",new Color32(24,65,115,255),.50f,.75f),
            RodVisuals.Material(shader,"Survey key",new Color32(126,221,125,255),.12f,.44f)
        };
        scan=RodVisuals.Material(shader,"Survey recording",new Color32(51,245,254,255),.12f,.42f);
        if(scan.HasProperty("_EmissionColor"))
        {
            scan.EnableKeyword("_EMISSION");
            scan.SetColor("_EmissionColor",new Color(.07f,2.2f,2.8f));
        }
        chassis=Chassis();
        rotor=Mount();
        bowl=Reflector();
        Material[] Lit(RodVisuals.Model model)=>model.Materials.Select(
            m=>m==palette[(int)Finish.Lamp] ? scan : m).ToArray();
        litBase=Lit(chassis);
        litRotor=Lit(rotor);
        return true;
    }

    private static RodVisuals.Model Chassis()
    {
        var b=new RodVisuals.ModelBuilder<Finish>(palette);
        b.Box(new(0,-.086f,0),new(.188f,.074f,.202f),Finish.Carbon);
        b.Box(new(0,-.087f,0),new(.195f,.036f,.205f),Finish.Ceramic);
        b.Box(new(0,-.110f,0),new(.196f,.006f,.206f),Finish.Copper);
        for(int side=-1;side<=1;side+=2)
        {
            float x=.103f*side;
            b.Box(new(x,-.118f,0),new(.043f,.018f,.204f),Finish.Ceramic);
            b.Box(new(x,-.062f,0),new(.044f,.027f,.185f),Finish.Carbon);
            for(int j=0;j<6;j++)
                b.Box(new(x,-.047f,(j-2.5f)*.029f),new(.037f,.006f,.026f),Finish.Cell);
            for(int foot=-1;foot<=1;foot+=2)
                b.Box(new(x,-.132f,.093f*foot),new(.045f,.014f,.038f),Finish.Carbon);
            for(int j=0;j<5;j++)
                b.Box(new(side*(.026f+.011f*j),-.087f,-.103f),new(.006f,.023f,.003f),Finish.Carbon);
        }
        b.Tube(Vector3.down*.049f,Vector3.down*.026f,.067f,.054f,20,Finish.Ceramic);
        b.Tube(Vector3.down*.026f,Vector3.down*.021f,.055f,.055f,20,Finish.Lamp);
        Vector3 Key(float x,float y,float z)=>Panel+Slope*new Vector3(x,y,z);
        b.Box(Panel,new(.145f,.081f,.023f),Finish.Copper,Slope);
        b.Box(Key(0,0,.012f),new(.135f,.071f,.006f),Finish.Carbon,Slope);
        b.Tube(Key(0,0,.015f),Key(0,0,.019f),.031f,.031f,20,Finish.Ceramic);
        b.Tube(Key(0,0,.019f),Key(0,0,.023f),.028f,.026f,20,Finish.Lamp);
        // Point the raised play symbol along the panel's positive X axis.
        b.Tube(Key(-.003f,0,.024f),Key(-.003f,0,.023f),.018f,.018f,3,Finish.Carbon);
        for(int side=-1;side<=1;side+=2)
            for(int j=0;j<3;j++)
                b.Box(Key(side*(.040f+.008f*j),0,.016f),new(.004f,.034f-j*.009f,.003f),Finish.Lamp,Slope);
        return b.Build("Titan / survey instrument");
    }

    private static RodVisuals.Model Mount()
    {
        var b=new RodVisuals.ModelBuilder<Finish>(palette);
        b.Tube(Vector3.down*.021f,Vector3.down*.008f,.051f,.039f,20,Finish.Carbon);
        b.Tube(Vector3.down*.008f,Hub,.018f,.012f,12,Finish.Copper);
        b.Tube(Hub-Axis*.029f,Hub,.023f,.033f,16,Finish.Carbon);
        var rim=Hub+Axis*Depth;
        b.Ring(rim-Axis*.004f,rim+Axis*.002f,Radius+.002f,Radius-.003f,32,Finish.Copper);
        Vector3 focus=Hub+Axis*(Radius*Radius/(4f*Depth));
        for(int i=0;i<6;i++)
        {
            Vector3 r=Quaternion.AngleAxis(i*60f,Axis)*Vector3.right;
            b.Beam(Hub-Axis*.006f,rim+r*Radius-Axis*.003f,.003f,Finish.Carbon);
            if(i%2==0)b.Tube(rim+r*(Radius-.002f),focus,.002f,.0014f,6,Finish.Carbon);
        }
        b.Tube(focus-Axis*.010f,focus+Axis*.009f,.013f,.009f,12,Finish.Ceramic);
        b.Tube(focus+Axis*.009f,focus+Axis*.016f,.009f,.007f,12,Finish.Lamp);
        b.Tube(Hub-Axis*.030f,Hub-Axis*.033f,.016f,.016f,12,Finish.Lamp);
        return b.Build("Titan / survey azimuth drive");
    }

    private static RodVisuals.Model Reflector()
    {
        // A double-sided paraboloid with continuous normals and an actual
        // focal point at the feed horn. The copper rim covers the outer seam.
        const int rings=6,sides=32,half=1+rings*sides;
        var points=new Vector3[2*half];
        var normals=new Vector3[points.Length];
        var faces=new int[2*(2*rings-1)*sides*3];
        int next=0;
        for(int side=0;side<2;side++)
        {
            int start=side*half;
            void Face(int a,int b,int c)
            {
                faces[next++]=a;
                faces[next++]=side==0 ? b : c;
                faces[next++]=side==0 ? c : b;
            }
            points[start]=Hub-Axis*(side*.002f);
            normals[start]=side==0 ? Axis : -Axis;
            for(int ring=1;ring<=rings;ring++)
            {
                float t=(float)ring/rings;
                int row=start+1+(ring-1)*sides;
                for(int j=0;j<sides;j++)
                {
                    var radial=Quaternion.AngleAxis(j*360f/sides,Axis)*Vector3.right;
                    int a=row+j,b=row+(j+1)%sides;
                    points[a]=points[start]+radial*(Radius*t)+Axis*(Depth*t*t);
                    normals[a]=(Axis-radial*(2f*t*Depth/Radius)).normalized*(side==0 ? 1 : -1);
                    if(ring==1)Face(start,a,b);
                    else {Face(a-sides,a,b);Face(a-sides,b,b-sides);}
                }
            }
        }
        var mesh=new Mesh{name="Titan / survey parabola",vertices=points,normals=normals,triangles=faces};
        return new RodVisuals.Model(mesh,new[]{palette[(int)Finish.Ceramic]});
    }

    private static Sprite Icon()
    {
        const int size=96;
        var pixels=new Color32[size*size];
        Color32 dark=new(18,31,42,255),white=new(227,228,205,255),gold=new(242,152,54,255),
            teal=new(66,243,249,255),steel=new(128,154,165,255);
        void Face(Color32 colour,params Vector2Int[] points)=>RodVisuals.FillIconFace(pixels,size,colour,points);
        Face(dark,new(9,10),new(86,10),new(78,33),new(20,33));
        Face(white,new(15,15),new(80,15),new(77,23),new(18,23));
        Face(gold,new(30,12),new(62,12),new(62,28),new(30,28));
        Face(dark,new(33,14),new(59,14),new(59,26),new(33,26));
        Face(teal,new(43,15),new(52,20),new(43,25));
        Face(dark,new(36,30),new(60,30),new(53,55),new(40,55));
        Face(gold,new(43,30),new(52,30),new(49,47),new(44,47));
        Face(dark,new(11,80),new(10,59),new(21,41),new(47,32),new(71,35),new(82,44));
        Face(steel,new(13,78),new(14,58),new(23,44),new(48,35),new(69,38),new(78,45));
        Face(white,new(13,80),new(28,59),new(54,46),new(81,44),new(64,62),new(38,76));
        Face(gold,new(13,80),new(30,66),new(56,52),new(81,44),new(79,48),new(55,56),new(30,69),new(17,81));
        Face(dark,new(44,54),new(48,53),new(63,80),new(58,82));
        Face(teal,new(53,78),new(65,72),new(70,82),new(58,88));
        return RodVisuals.CreateIcon(pixels,size,"Titan / survey beacon");
    }

    internal static void Release()
    {
        SurveyPlacement.Release();
        foreach(var model in new[]{chassis,rotor,bowl})if(model!=null && model.Mesh)Object.Destroy(model.Mesh);
        if(palette!=null)foreach(var m in palette)if(m)Object.Destroy(m);
        if(scan)Object.Destroy(scan);
        if(icon){var texture=icon.texture;Object.Destroy(icon);if(texture)Object.Destroy(texture);}
        chassis=rotor=bowl=null;
        palette=litBase=litRotor=null;
        icon=null;scan=null;
    }
}
