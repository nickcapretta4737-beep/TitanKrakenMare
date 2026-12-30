using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace KrakenMare;

internal static partial class AlienArms
{
    private static readonly Sprite[] gunIcons=new Sprite[6];
    private static Material[] weaponFinishes;
    private static Texture2D toolFinish;

    private static Firearm KindOf(string id)=>id switch {
        Smg=>Firearm.SMG,Shotgun=>Firearm.Pump,Sniper=>Firearm.Rifle,
        ArcPistol=>Firearm.Arc,ArcCarbine=>Firearm.Storm,_=>Firearm.Sidearm
    };

    // Keep the same resting envelope on a dedicated server without
    // constructing a single mesh. Include sights, floor plates and muzzle.
    private static Bounds GunBounds(string id)=>KindOf(id) switch {
        Firearm.SMG=>new Bounds(new(-.047f,-.056f,0),new(.590f,.316f,.100f)),
        Firearm.Pump=>new Bounds(new(-.137f,-.063f,0),new(.788f,.264f,.078f)),
        Firearm.Rifle=>new Bounds(new(-.292f,-.024f,.017f),new(1.098f,.339f,.136f)),
        Firearm.Arc=>new Bounds(new(-.046f,-.059f,0),new(.399f,.264f,.080f)),
        Firearm.Storm=>new Bounds(new(-.079f,-.036f,0),new(.656f,.307f,.080f)),
        _=>new Bounds(new(-.008f,-.072f,0),new(.336f,.250f,.062f))
    };

    private static void ReleaseWeapons()
    {
        if(weaponFinishes!=null)foreach(var m in weaponFinishes)if(m)Object.Destroy(m);
        weaponFinishes=null;
        if(toolFinish)Object.Destroy(toolFinish);
        toolFinish=null;
        for(int i=0;i<gunIcons.Length;i++)ReleaseIcon(ref gunIcons[i]);
    }

    private static bool BuildWeapon(string id,out RodVisuals.Model body)
    {
        body=default;
        if(weaponFinishes==null){
            var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
            if(!shader)return false;
            weaponFinishes=new Material[WeaponMetal.Surface.Length];
            toolFinish=BrushedFinish();
            for(int i=0;i<weaponFinishes.Length;i++){
                var finish=WeaponMetal.Surface[i];int rgb=finish.RGB;
                var color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
                var mat=weaponFinishes[i]=RodVisuals.Material(shader,"Blackwater "+(Coating)i,color,finish.Metal,finish.Gloss);
                if(i<=(int)Coating.Copper && mat.HasProperty("_MainTex"))mat.mainTexture=toolFinish;
                if(i==(int)Coating.Diode && mat.HasProperty("_EmissionColor")){
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor",new Color(.06f,.45f,.37f));
                }
            }
        }
        var kind=KindOf(id);
        var model=new WeaponShape(kind);
        bodies[id+SlideName]=UploadWeapon(model.Motion,id+" mechanism");
        bodies[id+InsertName]=UploadWeapon(model.Feed,id+" feed");
        bodies[id]=body=UploadWeapon(model.Body,id+" receiver");
        gunIcons[(int)kind]=WeaponIcon(model,id);
        return true;
    }

    // One shared, mipmapped finish. Fine directional tooling and scattered
    // abrasions disappear at range rather than sparkling on small weapons.
    private static Texture2D BrushedFinish()
    {
        const int size=256;
        var random=new System.Random(411);
        var data=new Color32[size*size];
        for(int y=0;y<size;y++){
            int line=random.Next(9);
            for(int x=0;x<size;x++){
                byte tone=(byte)(227+line+random.Next(20));
                data[x+y*size]=new Color32(tone,tone,tone,255);
            }
        }
        for(int i=0;i<380;i++){
            int x=random.Next(size),y=random.Next(size),length=random.Next(2,19);
            int slope=random.Next(-5,6);
            for(int j=0;j<length;j++){
                int at=((x+j)&255)+size*((y+j*slope/9)&255);
                byte k=(byte)(210+random.Next(17));
                data[at]=new Color32(k,k,k,255);
                data[(at+size)%data.Length]=new Color32(255,255,255,255);
            }
        }
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,true){
            name="Blackwater satin finish",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Repeat
        };
        texture.SetPixels32(data);texture.Apply(true,true);
        return texture;
    }

    private static RodVisuals.Model UploadWeapon(WeaponMetal part,string name)
    {
        var mesh=new Mesh{name=name};
        mesh.SetVertices(part.P);
        mesh.SetNormals(part.N);
        var uv=new Vector2[part.P.Count];
        for(int i=0;i<uv.Length;i++){
            var p=part.P[i];
            uv[i]=new Vector2(p.x+(.37f*p.z),p.y+p.z*.81f)*7f;
        }
        mesh.uv=uv;
        var finishes=new List<Material>(part.I.Length);
        for(int i=0;i<part.I.Length;i++)if(part.I[i].Count>0)finishes.Add(weaponFinishes[i]);
        mesh.subMeshCount=finishes.Count;
        for(int i=0,j=0;i<part.I.Length;i++)
            if(part.I[i].Count>0)mesh.SetTriangles(part.I[i],j++,false);
        mesh.RecalculateBounds();
        return new RodVisuals.Model(mesh,finishes.ToArray());
    }
}
