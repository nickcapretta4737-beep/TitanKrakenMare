using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Serialization;
using Assets.Scripts.Sound;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

// Passive, non-colliding wildlife. Both routes use the world clock. There is
// no AI, damage, loot, packet stream, or scene object until a diver is close.
internal static class AbyssShoal
{
    private const int Rings=36,Sides=24, Count=(Rings+1)*Sides;
    private static readonly Swimmer[] fauna=new Swimmer[6];
    private static readonly Collider[] obstacles=new Collider[24];
    private static readonly float[] cos=new float[Sides],sin=new float[Sides];
    private static GameObject root;
    private static Material skin;
    private static Texture2D pigment,glow;
    private static AudioClip call;
    private static AudioSource voice;
    private static double nextSample,nextVoice;
    private static bool failed;

    // Root follows a broad racetrack around the recording station. Strays
    // weave in and out of a group above the opposing rim of the same basin.
    private static Vector3 Course(int index,float time,float surface)
    {
        bool ray=index==0;
        float a=ray ? time*.094f : -time*.113f+1.4f+index*.055f;
        float y=ray ? 14.25f+Mathf.Sin(.46f*time)*1.36f :
            13.4f+.45f*index+Mathf.Cos(time*.84f+index)*.88f;
        y+=.35f*(Math.Min(surface,40)-20);
        float r=ray ? 17f+3.5f*Mathf.Cos(3*a) : 24f+1.3f*index+1.5f*Mathf.Sin(time+index);
        return new Vector3(Abyss.LabX+1+Mathf.Cos(a)*r,y,Abyss.LabZ+1+Mathf.Sin(a)*r*.82f);
    }

    internal static void Tick(Front f,Vector3 ear,bool hydrophone)
    {
        if(failed)return;
        float dx=ear.x-Abyss.LabX-1,dz=ear.z-Abyss.LabZ-1;
        if(dx*dx+dz*dz>=109*109){Hide();return;}
        try{
            if(!root)Create();
            if(!root)return;
            if(!root.activeSelf)root.SetActive(true);
            double clock=Titan.SurfaceTime;
            if(clock<nextSample && nextSample-clock<1)return;
            nextSample=clock+1d/40;
            float time=(float)clock;
            for(int i=0;i<fauna.Length;i++){
                var p=Course(i,time,f.SeaLevel);
                float distance2=(ear-p).sqrMagnitude;
                var fish=fauna[i];
                if(distance2>(i==0?72*72:46*46)){
                    if(fish!=null)fish.Visible=false;
                    continue;
                }
                fish??=fauna[i]=new Swimmer(i);
                // Check open methane and suppress paths crossing a player's
                // construction. Spread terrain queries across frames.
                if(time>=fish.nextCheck || fish.nextCheck-time>1){
                    fish.nextCheck=time+.29f+.023f*i;
                    fish.free=Sea.Open(p) && Clear(p,i==0?4.4f:1.15f);
                }
                fish.Visible=fish.free;
                if(!fish.free)continue;
                var forward=Course(i,time+.04f,f.SeaLevel)-p;
                fish.Swim(p,forward,time);
                if(i==0)Sing(p,time,hydrophone);
            }
            if(voice && !Settings.SoundOn && voice.isPlaying)voice.Stop();
        }catch(Exception e){
            failed=true;
            Hide();
            Debug.LogWarning("Titan Pelagos wildlife unavailable. "+e.Message);
        }
    }

    private static bool Clear(Vector3 p,float radius)
    {
        int n=Physics.OverlapSphereNonAlloc(p,radius,obstacles,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        bool clear=n<obstacles.Length;
        for(int i=0;i<n;i++){
            var c=obstacles[i];
            obstacles[i]=null;
            if(c && (c.gameObject.layer==(int)Layers.Terrain || Thing.Find(c) is Structure))clear=false;
        }
        return clear;
    }

    private static void Create()
    {
        var shader=RodVisuals.FindShader("Standard")??RodVisuals.FindShader("Legacy Shaders/Diffuse");
        if(!shader){failed=true;return;}
        if(!skin){
            for(int i=0;i<Sides;i++){
                float a=i*Mathf.PI*2/Sides;
                cos[i]=Mathf.Cos(a);
                sin[i]=Mathf.Sin(a);
            }
            skin=RodVisuals.Material(shader,"Pelagic skin",Color.white,.13f,.56f);
            pigment=Atlas(false);
            skin.mainTexture=pigment;
            if(skin.HasProperty("_EmissionMap") && skin.HasProperty("_EmissionColor")){
                glow=Atlas(true);
                skin.SetTexture("_EmissionMap",glow);
                skin.SetColor("_EmissionColor",new Color(1.4f,1.4f,1.4f));
                skin.EnableKeyword("_EMISSION");
            }
        }
        root=new GameObject("Pelagos / migration");
        nextVoice=0;
    }

    // One shared atlas, with dark dorsal countershading, striated flanks,
    // a pale ventral field and two species-specific photophore patterns.
    private static Texture2D Atlas(bool light)
    {
        const int size=256;
        var pixels=new Color32[size*size];
        for(int j=0;j<size;j++)
        for(int i=0;i<size;i++){
            bool ray=j<size/2;
            float t=(j%(size/2))/(size/2f);
            float a=(i+.5f)*Mathf.PI*2/size;
            float y=Mathf.Sin(a);
            float chevron=Mathf.Abs(y)-.13f*Mathf.Sin(t*10);
            float rib=.5f+.5f*Mathf.Cos(t*157-9*chevron);
            bool eye=Mathf.Abs(t-.125f)<.015f && Mathf.Abs(y-.25f)<.11f;
            bool spots=Mathf.Abs(y-.44f)<.067f && rib>.68f && t>.16f && t<.55f;
            bool stripe=Mathf.Abs(y+.17f)<.06f && t>.09f && t<(ray?.58f:.96f);
            Color c=Color.Lerp(new(.25f,.53f,.47f),new(.035f,.105f,.18f),Mathf.SmoothStep(0,1,.5f+.93f*y));
            c*=.73f+.26f*rib;
            if(!ray)c=Color.Lerp(c,new Color(.78f,.27f,.18f),.33f);
            if(light)c*=.16f;
            if(eye || spots || stripe)c=ray?new Color(.04f,.94f,.83f):new Color(1,.49f,.09f);
            c.a=1;
            pixels[j*size+i]=c;
        }
        var t2=new Texture2D(size,size,TextureFormat.RGBA32,true){name="Pelagos pigment",wrapMode=TextureWrapMode.Repeat};
        t2.SetPixels32(pixels);t2.Apply(true,true);return t2;
    }

    private sealed class Swimmer
    {
        private readonly int id;
        private readonly Mesh mesh;
        private readonly Transform transform;
        private readonly Vector3[] points=new Vector3[Count];
        private readonly float[] wide=new float[Rings+1],high=new float[Rings+1];
        internal bool free;
        internal float nextCheck;
        internal bool Visible{set{if(transform.gameObject.activeSelf!=value)transform.gameObject.SetActive(value);}}

        internal Swimmer(int index)
        {
            id=index;
            bool ray=id==0;
            var go=new GameObject(ray?"Choir ray":"Lantern eel");
            transform=go.transform;
            transform.SetParent(root.transform,false);
            mesh=new Mesh{name=go.name};
            mesh.MarkDynamic();
            var uv=new Vector2[Count];
            var faces=new int[Rings*Sides*6];
            int k=0;
            for(int r=0;r<=Rings;r++){
                float t=(float)r/Rings;
                float body=Mathf.Sin(Mathf.PI*Mathf.Pow(t,.64f));
                float wing=Mathf.Pow(Mathf.Sin(Mathf.PI*Mathf.Min(1,t/.67f)),2);
                float tail=Mathf.Pow(Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.77f)/.23f)),2);
                wide[r]=ray?body*(.96f-.88f*t)+3.15f*wing:.154f*body;
                high[r]=ray?body*(.72f-.66f*t)+.14f*tail:.19f*body+.17f*tail;
                for(int i=0;i<Sides;i++){
                    int v=r*Sides+i;
                    uv[v]=new Vector2((float)i/Sides,(ray?.02f:.52f)+.46f*t);
                    if(r==Rings)continue;
                    int n=r*Sides+(i+1)%Sides;
                    faces[k++]=v; faces[k++]=v+Sides; faces[k++]=n;
                    faces[k++]=n; faces[k++]=v+Sides; faces[k++]=n+Sides;
                }
            }
            mesh.vertices=points;
            mesh.uv=uv;
            mesh.triangles=faces;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var mr=go.AddComponent<MeshRenderer>();
            mr.sharedMaterial=skin;
            mr.shadowCastingMode=ShadowCastingMode.Off;
        }

        internal void Swim(Vector3 position,Vector3 forward,float time)
        {
            transform.SetPositionAndRotation(position,Quaternion.LookRotation(forward));
            bool ray=id==0;
            float phase=time*(ray?2.1f:6.2f)+id;
            for(int r=0;r<=Rings;r++){
                float t=(float)r/Rings;
                float bend=(ray?.7f:.32f)*t*t*Mathf.Sin(phase-8*t);
                float beat=Mathf.Sin(phase-4*t);
                for(int i=0;i<Sides;i++){
                    float x=wide[r]*cos[i];
                    float lift=ray?.082f*beat*x*x:.028f*beat;
                    float sweep=ray?-.105f*x*x:0;
                    points[r*Sides+i]=new Vector3(x+bend,high[r]*sin[i]+lift,
                        (ray?9.4f:2f)*(.38f-t)+sweep);
                }
            }
            mesh.vertices=points;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
        internal void Release(){if(mesh)Object.Destroy(mesh);}
    }

    // A low double call with a drifting upper formant. The sub's powered
    // hydrophone brings out the harmonics even at the limit of visibility.
    private static void Sing(Vector3 position,float now,bool hydrophone)
    {
        if(voice)voice.transform.position=position;
        if(!Settings.SoundOn || now<nextVoice)return;
        nextVoice=now+28+6*Mathf.Sin(now);
        if(!call){
            const int rate=16000;
            var samples=new float[rate*4];
            double phase=0;
            for(int i=0;i<samples.Length;i++){
                double t=i/(double)rate;
                phase+=Math.PI*2*(56+24*Math.Sin(t*1.54)+3.6*Math.Sin(t*4.66))/rate;
                double level=Math.Pow(Math.Sin(Math.PI*t/4),2)*(.76+.24*Math.Cos(4.8*t));
                samples[i]=(float)(level*(.39*Math.Sin(phase)+.2*Math.Sin(phase*2.015)+
                    .27*Math.Sin(phase*3+.44*Math.Sin(19*t))+.083*Math.Sin(phase*5.01)));
            }
            call=AudioClip.Create("Choir ray / undercurrent",samples.Length,1,rate,false);
            call.SetData(samples,0);
        }
        if(!voice){
            var go=new GameObject("Pelagos hydrophone");
            go.transform.SetParent(root.transform,false);
            go.transform.position=position;
            voice=go.AddComponent<AudioSource>();
            voice.clip=call;
            voice.playOnAwake=false;
            voice.spatialBlend=1;
            voice.minDistance=8;
            voice.dopplerLevel=.14f;
            voice.rolloffMode=AudioRolloffMode.Linear;
        }
        voice.maxDistance=hydrophone?78:48;
        float v=hydrophone?.62f:.31f;
        if(AudioManager.Instance?.MixerGroups.TryGetValue(Animator.StringToHash("World"),out var mixer)==true)
            voice.outputAudioMixerGroup=mixer;
        else v*=Mathf.Clamp01(Settings.CurrentData.MasterVolume*.01f)*Mathf.Clamp01(Settings.CurrentData.SoundVolume*.01f);
        voice.volume=v;
        voice.Play();
    }

    internal static void Hide(){if(root && root.activeSelf)root.SetActive(false);}
    internal static void Reset()
    {
        for(int i=0;i<fauna.Length;i++){fauna[i]?.Release();fauna[i]=null;}
        if(root)Object.Destroy(root);
        root=null;
        voice=null;
        nextSample=0;
        failed=false;
    }

    internal static void Dispose()
    {
        if(skin)Object.Destroy(skin);
        if(pigment)Object.Destroy(pigment);
        if(glow)Object.Destroy(glow);
        if(call)Object.Destroy(call);
    }
}
