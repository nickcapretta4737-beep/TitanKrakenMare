using Assets.Scripts.Sound;
using UnityEngine;

namespace Assets.Scripts
{
    static class GameManager { public static bool IsBatchMode; }
}
namespace Assets.Scripts.Objects
{
    class Interactable { public List<GameAudioEvent> AssociatedAudioEvents=new(); }
}
namespace Assets.Scripts.Objects.Weapons
{
    class ProjectileLauncher
    {
        public List<GameAudioEvent> AudioEvents=new();
        public List<GameAudioSource> AudioSources=new();
        public GameAudioEvent GetAudioEvent(int hash)=>AudioEvents.Find(e=>e.NameHash==hash);
        public GameAudioEvent Last;
        public void PlaySound(int hash)=>Last=GetAudioEvent(hash);
    }
}
namespace Assets.Scripts.Sound
{
    class GameAudioEvent
    {
        public string Name;
        public int Channel,NameHash;
        public bool StopIfInvalid;
        public object Parent;
        public GameAudioClipsData ClipsData;
    }
    class GameAudioClipsData
    {
        public string Name;
        public int NameHash;
        public bool RandomStartTime,RandomPitch,FadeIn,FadeOut,FadePitch,FadeDown,Looping,LoopingOneShots;
        public float Delay;
        public List<AudioClip> Clips;
    }
    class GameAudioSource(AudioSource source)
    {
        public string Name;
        public object SpatialCurve,ReverbCurve,OcclusionType;
        public int LocalMixerGroupHash,ExternalMixerGroupHash,VacuumMixerGroupHash,OccludedMixerGroupHash;
        public float SourceVolume=source.volume;
        public AudioSource AudioSource=source;
    }
}
namespace UnityEngine
{
    static class Animator { public static int StringToHash(string name)=>name.GetHashCode(); }
    static class Debug { public static void LogWarning(string msg)=>throw new Exception(msg); }
    static class Application { public static bool isBatchMode=>false; }
    class Object
    {
        public static implicit operator bool(Object o)=>o!=null && !o.destroyed;
        public bool destroyed;
        public static void Destroy(Object o)=>o.destroyed=true;
    }
    enum AudioSourceCurveType { CustomRolloff }
    enum AudioRolloffMode { Custom }
    class AudioSource : Object
    {
        public AudioSource gameObject=>this;
        public T AddComponent<T>() where T:new()=>new();
        public object outputAudioMixerGroup;
        public float volume=1f,pitch,priority,spatialBlend,minDistance,maxDistance,dopplerLevel;
        public bool playOnAwake;
        public AudioRolloffMode rolloffMode;
        public object GetCustomCurve(AudioSourceCurveType kind)=>null;
        public void SetCustomCurve(AudioSourceCurveType kind,object curve){}
    }
    class AudioClip : Object
    {
        public string name;
        public float[] pcm;
        public static int created;
        public static AudioClip Create(string name,int samples,int channels,int rate,bool stream)
        {
            if(channels!=1 || rate!=48000 || stream)throw new Exception("Incorrect spatial clip format");
            created++;
            return new AudioClip{name=name,pcm=new float[samples]};
        }
        public bool SetData(float[] v,int offset){v.CopyTo(pcm,offset);return true;}
    }
}
