using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

// A single rolled dressing, independent of stack count. The grip axis and
// origin match the game's small cylindrical items in either hand.
internal static class BandageVisuals
{
    private const string Label="Titan / Silicone Bandage";
    private const int Width=384,Height=128,IconSize=128;
    private static readonly Vector3 Size=new(.112f,.132f,.112f);
    private static Mesh roll;
    private static Texture2D cloth;
    private static Material finish;
    private static Sprite icon;

    // Reapply after native prefab registration. A headless server measures
    // the original electronic parts renderer when caching bounds.
    internal static void Fit(Thing item)
    {
        item.Bounds=new Bounds(Vector3.zero,Size);
        item.SurfaceArea=2f*Mathf.PI*.056f*(.132f+.056f)*item.SurfaceAreaScale;
    }

    internal static void Apply(Item item)
    {
        var box=item.GetComponent<BoxCollider>();
        if(box){box.center=Vector3.zero;box.size=Size;}
        Fit(item);
        if(GameManager.IsBatchMode || Application.isBatchMode || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        try{
            if(!icon)icon=RodVisuals.CreateIcon(Thumbnail(),IconSize,Label);
            item.Thumbnail=icon;
            item.Thumbnails=Array.Empty<Sprite>();
            var filter=item.GetComponent<MeshFilter>();
            var renderer=item.GetComponent<MeshRenderer>();
            if(!filter || !renderer)return;
            if(!finish){
                var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
                if(!shader)return;
                var pixels=new Color32[Width*Height];
                for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)pixels[y*Width+x]=Dye(x,y);
                cloth=new Texture2D(Width,Height,TextureFormat.RGBA32,true){
                    name=Label,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear
                };
                cloth.SetPixels32(pixels);
                cloth.Apply(true,true);
                finish=RodVisuals.Material(shader,"Woven silicone",Color.white,0,.21f);
                finish.mainTexture=cloth;
            }
            if(!roll){
                Geometry(out var p,out var n,out var uv,out var indices);
                roll=new Mesh{name=Label,vertices=p,normals=n,uv=uv,triangles=indices};
            }
            filter.sharedMesh=roll;
            renderer.sharedMaterials=new[]{finish};
        }catch(Exception ex){Debug.LogWarning("Titan bandage artwork unavailable. "+ex.Message);}
    }

    // Revolve the profile of the dressing, including the raised tear band,
    // rounded cloth shoulders and open core. Both ends share one UV strip.
    internal static void Geometry(out Vector3[] p,out Vector3[] n,out Vector2[] uv,out int[] indices)
    {
        const int sides=40;
        (int radius,int height,int row)[] shape={
            (56,0,0),(56,37,37),(55,39,39),(54,39,40),(54,61,61),(53,64,64),
            (50,66,67),(19,66,110),(16,65,114),(15,63,116),(15,58,120),(15,0,127)
        };
        int rings=shape.Length;
        p=new Vector3[2*rings*(sides+1)];
        n=new Vector3[p.Length];
        uv=new Vector2[p.Length];
        indices=new int[12*(rings-1)*sides];
        int at=0,f=0;
        for(int half=-1;half<=1;half+=2)for(int row=0;row<rings;row++){
            var (radius,height,v)=shape[row];
            var before=shape[Math.Max(0,row-1)];
            var after=shape[Math.Min(rings-1,row+1)];
            for(int i=0;i<=sides;i++){
                float u=i/(float)sides,angle=(u-.5f)*2f*Mathf.PI;
                var radial=new Vector3(Mathf.Sin(angle),0,-Mathf.Cos(angle));
                p[at]=(radial*radius+Vector3.up*(half*height))*.001f;
                n[at]=(radial*(after.height-before.height)+Vector3.up*(half*(before.radius-after.radius))).normalized;
                uv[at]=new Vector2(u,(v+.5f)/Height);
                if(row>0 && i>0){
                    int a=at-sides-2,b=half>0?at-1:a+1,c=half>0?a+1:at-1;
                    indices[f++]=a;indices[f++]=b;indices[f++]=at;
                    indices[f++]=a;indices[f++]=at;indices[f++]=c;
                }
                at++;
            }
        }
    }

    private static Color32 Dye(int x,int y,float shade=1f)
    {
        // Repeat the large medical mark around the wrap. Its edge carries
        // a narrow pull tab, a running stitch and a fine selvedge stripe.
        int dx=(x&127)-64,d=Math.Abs(dx);
        int weave=((x^y)&1)*8+((x+y*3)&3)*2;
        int rgb=0xeeeadd;
        if(y<39){
            rgb=0x007565;
            if(d<=9 && y<=26 || d<=28 && y<=8)rgb=0xf8fff8;
            if(y==33 && (x&7)<5)rgb=0x87d3be;
            if(d>=49 && d<60){
                rgb=0x094b49;
                if(y<=16 && d>=51 && d<58)rgb=0xfda13e;
            }
            if(y>=37)rgb=0x064c49;
        }else if(y<=42)rgb=0xb4b7ac;
        else if(y is 48 or 49)rgb=0x4b9e8b;
        else if(y>=118)rgb=0x13383c;
        else if(y>=111)rgb=0x408c80;
        else if(y>=67 && y%5==0)rgb=0xbebbac;
        byte Channel(int c)=>(byte)Math.Clamp(((c&255)-weave)*shade,0,255);
        return new Color32(Channel(rgb>>16),Channel(rgb>>8),Channel(rgb),255);
    }

    // Orthographic cylinder projection using the same weave and label.
    // The tilted view keeps the hollow roll visible at inventory size.
    private static Color32 Sample(float a,float b)
    {
        const float tilt=.5f,cos=.8660254f;
        float x=.94f*a-.342f*b,y=.342f*a+.94f*b;
        if(Math.Abs(x)>=56)return default;
        float front=Mathf.Sqrt(56*56-x*x),h=(y+tilt*front)/cos;
        if(Math.Abs(h)>39){
            if(Math.Abs(x)>=54)return default;
            front=Mathf.Sqrt(54*54-x*x);
            h=(y+tilt*front)/cos;
        }
        if(h< -66)return default;
        int u=(int)(Width*(.5f+Mathf.Atan2(x,front)/(2f*Mathf.PI)));
        if(h<=66)return Dye(u,(int)Math.Abs(h),.63f+front*.0069f-x*.0064f+h*.001f);
        float z=(y-66*cos)/tilt;
        float r=Mathf.Sqrt(x*x+z*z);
        if(r>54)return default;
        int row=(int)(67+(50-r)*43/31);
        return Dye(u,row,1.06f-.0015f*x);
    }

    internal static Color32[] Thumbnail()
    {
        var pixels=new Color32[IconSize*IconSize];
        for(int j=0;j<IconSize;j++)for(int i=0;i<IconSize;i++){
            int r=0,g=0,b=0,count=0;
            for(int y=0;y<2;y++)for(int x=0;x<2;x++){
                var c=Sample((i*2+x-127.5f)*.74f,(j*2+y-127.5f)*.74f);
                if(c.a==0)continue;
                r+=c.r;g+=c.g;b+=c.b;count++;
            }
            if(count>0)pixels[i+j*IconSize]=new Color32((byte)(r/count),(byte)(g/count),(byte)(b/count),(byte)(count*255/4));
        }
        return pixels;
    }

    internal static void Dispose()
    {
        if(icon)Object.Destroy(icon.texture);
        foreach(var asset in new Object[]{roll,finish,cloth,icon})if(asset)Object.Destroy(asset);
    }
}
