using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Serialization;
using Assets.Scripts.Sound;
using UnityEngine;
using Object=UnityEngine.Object;

namespace KrakenMare;

// Weather and thunder share the listener's atmosphere. Only the weather
// source below receives the changing front, shelter and distance filters.
internal static class StormSound
{
    private static float lastAir = float.NegativeInfinity;
    private static int sampled=-1;
    private static readonly int WorldMixer=Animator.StringToHash("World");
    private static GameObject emitter;
    private static AudioSource source;
    private static AudioLowPassFilter filter;
    private static AudioClip weather;
    private static StormNoise noise;
    private static bool failed,sheltered,submerged;
    private static float nextRoom;
    internal static float Gain { get; private set; }
    internal static float Cutoff { get; private set; } = 22000f;
    internal static bool Vacuum => Gain <= 0f;

    internal static void Update()
    {
        if(sampled==Time.frameCount)return;
        sampled=Time.frameCount;
        var player = InventoryManager.Parent;
        var air = player ? player.WorldAtmosphere ??
            player.GridController?.AtmosphericsController?.SampleGlobalAtmosphere(player.WorldGrid) : null;
        float pressure = air != null && !air.BeingDestroyed ? air.PressureGasses.ToFloat() : 0f;
        if (CameraController.IsUnderWater)
        {
            Gain = .55f;
            Cutoff = 850f;
            lastAir = float.NegativeInfinity;
            return;
        }
        Cutoff = 22000f;
        if (float.IsFinite(pressure) && pressure > 0f)
        {
            Gain = Mathf.Clamp(pressure / 3f, .2f, 1f);
            lastAir = Time.time;
        }
        else if (Time.time - lastAir >= 1f) Gain = 0f;
    }

    internal static void Tick(Front f,bool paused)
    {
        if(failed || Application.isBatchMode || GameManager.IsBatchMode)return;
        try{
            if(f.Mode==0 && f.Snow<=0f){
                if(!source || !source.isPlaying)return;
                source.volume=paused || !Settings.SoundOn ? 0 : Mathf.MoveTowards(source.volume,0,Time.unscaledDeltaTime);
                if(source.volume<=0f)Stop();
                return;
            }
            var camera=CameraController.CurrentCamera;
            if(paused || !Settings.SoundOn || !camera || !InventoryManager.ParentHuman){Stop();return;}
            Vector3 p=camera.transform.position;
            if(!WorldManager.HasGravityAtHeight(p.y)){Stop();return;}
            if(Time.unscaledTime>=nextRoom || !source || !source.isPlaying){
                nextRoom=Time.unscaledTime+.15f;
                sheltered=RoomController.World!=null && RoomController.IsRoomValid(RoomController.World.GetRoom(p));
                submerged=p.y<f.SeaLevel && Sea.Open(p);
            }
            Update();
            bool underwater=submerged || CameraController.IsUnderWater;
            if(Vacuum && !underwater){Stop();return;}
            if(!source)Create();
            Mix(f,p,camera.transform.right,underwater);
        }catch(Exception ex){
            failed=true;
            DestroyWeather();
            Debug.LogWarning("Titan weather ambience unavailable. "+ex.Message);
        }
    }

    private static void Create()
    {
        emitter=new GameObject("Kraken Mare / storm air"){hideFlags=HideFlags.HideAndDontSave};
        source=emitter.AddComponent<AudioSource>();
        source.playOnAwake=false;
        source.spatialBlend=0f;
        source.loop=true;
        source.priority=168; // leave higher-priority voices for radio and impacts
        source.volume=0f;
        filter=emitter.AddComponent<AudioLowPassFilter>();
        filter.lowpassResonanceQ=1f;
        noise=new StormNoise();
        weather=AudioClip.Create("Blackwater / weather",StormNoise.Rate*4,2,StormNoise.Rate,true,noise.Fill);
        if(!weather)throw new InvalidOperationException("Weather stream could not be created.");
        source.clip=weather;
    }

    private static float Ramp(float a,float b,float x)=>Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,x));

    private static void Mix(Front f,Vector3 p,Vector3 right,bool underwater)
    {
        // Follow the shared forecast even when a client joins halfway in.
        // Native snowfall can also be forced between scheduled storms.
        bool active=f.Mode==2;
        bool localSnow=!active && f.Snow>0f;
        int kind=localSnow?5:f.Kind;
        float age=(float)f.StormAge;
        float approach=Ramp(-300,-190,age)*.10f+Ramp(-180,-45,age)*.15f+Ramp(-45,0,age)*.24f;
        float hit=active && kind!=8?1f-Ramp(1,9,age):0f;
        float level=localSnow?.95f:active?
            (.64f+.36f*Ramp(0,16,age)+.36f*hit)*Ramp(0,12,(float)f.Remaining):approach;
        var wind=f.WindAt(p.x,p.z);
        float force=active?Mathf.Clamp01(wind.Speed/21f):0f;
        float rain=active?f.RainAt(p.x,p.z):0f;
        float dust=active?f.Dust:0f;
        float bearing=f.FromX*right.x+f.FromZ*right.z;
        float near=0f;
        if(kind==11){
            Vector3 eye=new(f.EyeX-p.x,0,f.EyeZ-p.z);
            float distance=eye.magnitude;
            near=active?Ramp(1200,100,distance):0f;
            bearing=Vector3.Dot(eye,right)/Mathf.Max(1f,distance);
        }
        // A warning carries the front's distant signature. Local impacts
        // start only when rain, ice or blowing grains reach the listener.
        float surge=.5f+.5f*(float)Math.Sin(f.Seconds*.47+(f.StormSeed&255));
        float low=.36f+.51f*force+.32f*hit;
        float rush=.35f+.66f*force;
        float howl=.23f+.35f*force, pitch=385f;
        float frost=f.Snow,staticAir=0f,cracks=0f;
        switch(kind){
            case 1: // A dry outflow gives way to the monsoon.
                rush+=.17f; rain*=1.12f; dust*=.72f; pitch=305f;
                break;
            case 2: // A pressure drone and distant ice fractures in still air.
                low=.98f+.36f*surge; rush=.14f; howl=.26f; pitch=230f;
                cracks=active?1f:.35f;
                break;
            case 3: // Let the double squall's eye fall quiet between blows.
                if(active)level*=.22f+.78f*Mathf.Clamp01(force*1.7f+hit);
                pitch=470f; howl+=.24f*force;
                break;
            case 4: // Leave plenty of headroom for the actual thunder.
                staticAir=.50f+.26f*f.Electric; low*=.73f; pitch=345f;
                break;
            case 5:
                pitch=805f; howl=.85f+.35f*surge; cracks=.54f*frost; rush+=.13f;
                break;
            case 6:
                pitch=530f; rush+=.26f; dust*=1.22f; howl=.42f;
                break;
            case 9:
                pitch=260f; rain*=1.33f; low+=.30f+.27f*f.Flood; rush+=.22f;
                break;
            case 10:
                pitch=435f+170f*f.Downburst; rush+=.8f*f.Downburst;
                howl=.62f+.5f*f.Downburst; low+=.67f*f.Downburst;
                break;
            case 11:
                pitch=205f+112f*near; low=.86f+near*.89f; rush+=.66f*near;
                howl=.57f+.44f*near; level*=.49f+.51f*near;
                break;
        }
        if(kind==7){
            noise.SetSuperstorm(force,hit,surge);
        }else if(kind==8){
            float coverage=Mathf.Clamp01(rain/Front.ShowerPeak);
            noise.SetShower(surge,coverage);
            // Match the warning's distant breeze at the edge of the cell.
            if(active)level*=.75f+.25f*coverage;
        }else noise.Set(low+.38f*hit,rush+.56f*hit,howl,pitch,rain,dust,frost,staticAir,cracks);
        if(!source.outputAudioMixerGroup && AudioManager.Instance?.MixerGroups.TryGetValue(WorldMixer,out var mixer)==true)
            source.outputAudioMixerGroup=mixer;
        if(!source.outputAudioMixerGroup){
            var settings=Settings.CurrentData;
            level*=Mathf.Clamp01(settings.MasterVolume*.01f)*Mathf.Clamp01(settings.SoundVolume*.01f)*
                Mathf.Clamp01(ListenerEffectManager.WorldVolumeMultiplier);
        }
        float air=underwater?.55f:Gain;
        float target=level*air*(sheltered?.44f:1f);
        float cutoff=underwater?830f:sheltered?1460f:active || localSnow?13800f:Mathf.Lerp(1650f,8200f,approach*2f);
        if(kind==7)cutoff=Mathf.Min(cutoff,3400f);
        else if(kind==8)cutoff=Mathf.Min(cutoff,4600f);
        float dt=Mathf.Min(Time.unscaledDeltaTime,.12f);
        source.volume=Mathf.MoveTowards(source.volume,Mathf.Clamp01(target),dt*1.8f);
        source.panStereo=Mathf.MoveTowards(source.panStereo,Mathf.Clamp(bearing,-1f,1f)*(kind==11?.48f:.23f),dt*1.7f);
        filter.cutoffFrequency=source.isPlaying?Mathf.Lerp(filter.cutoffFrequency,cutoff,dt*8f):cutoff;
        if(!source.isPlaying)source.Play();
    }

    private static void Stop()
    {
        if(!source)return;
        if(source.isPlaying)source.Stop();
        source.volume=0f;
    }

    private static void DestroyWeather()
    {
        Stop();
        if(emitter)Object.Destroy(emitter);
        if(weather)Object.Destroy(weather);
        emitter=null;
        source=null;
        filter=null;
        weather=null;
        noise=null;
    }

    internal static void Reset()
    {
        DestroyWeather();
        failed=false;
        nextRoom=0f;
        sampled=-1;
        lastAir = float.NegativeInfinity;
        Gain = 0f;
        Cutoff = 22000f;
    }
}

