using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

// The item root is the rigid pack. Keep its harness, collider, canister,
// particle pivots and sound. Never edit the source mesh or its materials.
internal static class AuroraShell
{
    internal const string Jets="Aurora plasma";
    private static Mesh shell,flames;
    private static Sprite icon;
    private static Material exhaust;
    internal static readonly Material[] Finish=new Material[4];
    private static readonly Texture2D[] atlases=new Texture2D[8];

    internal static void Fit(Jetpack pack)
    {
        // Both client and server save CustomColor.Normal even for fixed
        // finishes. Retain a valid swatch on the clone before removing paint.
        try{
            pack.CustomColor??=GameManager.GetColorSwatch(pack.PaintableMaterial) ?? GameManager.GetColorSwatch("ColorWhite");
            if(pack.CustomColor!=null)pack.PaintableMaterial=null;
            if(GameManager.IsBatchMode || Application.isBatchMode || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            var filter=pack.GetComponent<MeshFilter>();
            var renderer=pack.GetComponent<MeshRenderer>();
            if(!filter || !renderer)throw new InvalidOperationException("Missing jetpack renderer.");
            if(!shell)Build();
            if(!shell || !Finish[0])return;
            filter.sharedMesh=shell;
            renderer.sharedMaterials=new[]{Finish[0]};
            pack.Thumbnail=icon;
            pack.Thumbnails=Array.Empty<Sprite>();
            if(exhaust){
                var jets=RodVisuals.AddRenderer(pack.transform,Jets,new RodVisuals.Model(flames,new[]{exhaust}),false);
                jets.transform.localPosition=new Vector3(0,-.228f,0);
                jets.GetComponent<MeshRenderer>().receiveShadows=false;
                jets.SetActive(false);
            }
            pack.gameObject.AddComponent<AuroraGlow>();
        }catch(Exception ex){
            Debug.LogWarning("Titan Aurora jetpack artwork unavailable. "+ex.Message);
        }
    }

    private static void Build()
    {
        var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
        if(!shader)return;
        var body=AuroraMesh.Body();
        icon=RodVisuals.CreateIcon(AuroraIcon.Draw(body),AuroraIcon.Size,"Aurora IV");
        for(int i=0;i<4;i++){
            var colours=AuroraMesh.Palette(i);
            var mat=Finish[i]=RodVisuals.Material(shader,"Aurora IV "+(i+1),Color.white,.33f,.44f);
            mat.mainTexture=Atlas(i,colours);
            if(mat.HasProperty("_EmissionMap") && mat.HasProperty("_EmissionColor")){
                for(int j=0;j<colours.Length;j++)
                    if(j<AuroraMesh.Glow || j>AuroraMesh.Lamp+i)colours[j]=new Color32(0,0,0,255);
                mat.SetTexture("_EmissionMap",Atlas(i+4,colours));
                mat.SetColor("_EmissionColor",Color.white*1.55f);
                mat.EnableKeyword("_EMISSION");
            }
        }
        shell=Bake(body,false);
        var additive=RodVisuals.FindShader("Legacy Shaders/Particles/Additive") ??
                     RodVisuals.FindShader("Particles/Additive");
        var particles=additive ?? RodVisuals.FindShader("Sprites/Default");
        if(!particles)return;
        flames=Bake(AuroraMesh.Flames(),true);
        exhaust=new Material(particles){name="Aurora plasma"};
        if(exhaust.HasProperty("_TintColor"))exhaust.SetColor("_TintColor",new Color(.5f,.5f,.5f,.5f));
    }

    private static Texture2D Atlas(int i,Color32[] pixels)
    {
        var t=atlases[i]=new Texture2D(pixels.Length,1,TextureFormat.RGBA32,false){
            name="Aurora finishes "+i,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp
        };
        t.SetPixels32(pixels);
        t.Apply(false,true);
        return t;
    }

    private static Mesh Bake(AuroraMesh data,bool plume)
    {
        var mesh=new Mesh{name=plume?Jets:"Aurora IV housing"};
        mesh.SetVertices(data.Vertices);
        mesh.SetNormals(data.Normals);
        var colours=AuroraMesh.Palette(3);
        if(plume){
            var tint=new Color32[data.Tones.Count];
            for(int i=0;i<tint.Length;i++){
                var c=colours[data.Tones[i]];
                c.a=data.Vertices[i].y<-.001f?(byte)0:(byte)(c.r>180 ? 215 : 110);
                tint[i]=c;
            }
            mesh.colors32=tint;
        }else{
            var uv=new Vector2[data.Tones.Count];
            for(int i=0;i<uv.Length;i++)uv[i]=new Vector2((data.Tones[i]+.5f)/colours.Length,.5f);
            mesh.uv=uv;
        }
        mesh.SetTriangles(data.Triangles,0);
        mesh.RecalculateBounds();
        return mesh;
    }

    internal static void Dispose()
    {
        if(icon)Object.Destroy(icon.texture);
        foreach(var resource in new Object[]{shell,flames,exhaust,icon})if(resource)Object.Destroy(resource);
        foreach(var material in Finish)if(material)Object.Destroy(material);
        foreach(var t in atlases)if(t)Object.Destroy(t);
    }
}

// Every clone shares its geometry and palette. Only change a material on
// a mode switch. No scene searches, separate lights or particle emitters.
internal sealed class AuroraGlow : MonoBehaviour
{
    private Jetpack pack;
    private MeshRenderer body;
    private Transform jets;
    private int mode=-1;

    private void Awake()
    {
        pack=GetComponent<Jetpack>();
        body=GetComponent<MeshRenderer>();
        jets=transform.Find(AuroraShell.Jets);
    }

    private void LateUpdate()
    {
        if(!pack || !body)return;
        int setting=AuroraDrive.Mode(pack);
        if(mode!=setting){
            mode=setting;
            if(AuroraShell.Finish[mode])body.sharedMaterial=AuroraShell.Finish[mode];
        }
        if(!jets)return;
        int emission=pack.CurrentEmission;
        bool active=(emission&255)!=0 && !pack.IsBroken && pack.ParentHuman && body.enabled;
        if(active!=jets.gameObject.activeSelf)jets.gameObject.SetActive(active);
        if(!active)return;
        float t=Time.time;
        float pulse=1f+.091f*Mathf.Sin(t*34)+.047f*Mathf.Sin(t*57);
        float power=(emission&(int)Jetpack.Emission.Down)!=0?1f:
                    (emission&(int)Jetpack.Emission.DownStabilize)!=0?.28f:.54f;
        jets.localScale=new Vector3(1f,(.56f+.16f*mode)*power*pulse,1f);
    }
}
