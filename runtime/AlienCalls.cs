using System;
using System.Threading.Tasks;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Serialization;
using Assets.Scripts.Sound;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KrakenMare;

// Each viewer follows the replicated hunter pose. Only close hunters own a
// directional emitter. The shared clip cache outlives individual encounters.
internal static class AlienCalls
{
    private const float Range=88f, Approach=62f, HowlRange=AlienRules.HowlRange;
    private static readonly int WorldMixer=Animator.StringToHash("World");
    private static readonly string[] Near={"StalkerNear","MantisNear","BurrowerNear","MantisNear"};
    private static readonly string[] Attack={"StalkerAttack","MantisAttack","BurrowerAttack","StalkerAttack"};
    private static readonly Voice[] voices=new Voice[AlienRules.SnapshotSlots];
    private static readonly bool[] failed=new bool[AlienRules.SnapshotSlots];
    private const int Rate=24000;
    private static Task<float[]> recording;
    private static AudioClip howl;
    private static bool missing;
    private static Voice warning;

    // Two low, widely spaced calls from opposite sides of the defended
    // perimeter. They stay in the world mix even on a storms-only receiver.
    internal static bool Warning(int call,Vector3 site,bool hold)
    {
        if(hold){warning?.Pause();return false;}
        if(warning==null && call==0)return false;
        try{
            if(!Settings.SoundOn){EndWarning();return true;}
            if(call==0){
                if(!warning.ContinueWarning())EndWarning();
                return false;
            }
            var ear=InventoryManager.ParentHuman;
            if(!ear || ear.IsDead || (ear.CenterPosition-site).sqrMagnitude>185f*185f)return false;
            var clip=Howl(AlienRules.Stalker);
            if(!clip)return false; // waiting on the background synthesis
            warning??=new Voice(-1,0);
            var side=call==1 ? new Vector3(-57,6,48) : new Vector3(68,5,-37);
            warning.StartWarning(clip,site+side,call);
            return true;
        }catch(Exception ex){
            EndWarning();
            Debug.LogWarning("Kraken Mare distant call unavailable. "+ex.Message);
            return true;
        }
    }

    internal static void EndWarning()
    {
        var old=warning;
        warning=null;
        if(old==null || !old.Source)return;
        old.Stop();
        Object.Destroy(old.Source.gameObject);
    }

    // The mouth and the source follow the same pack clock, including
    // for someone who walks into range during a call.
    internal static float CryTime(float time,int kind,int serial)
    {
        return AlienDirector.Summons.Phase(time,serial,Pitch(kind,serial));
    }

    private static float Pitch(int kind,int serial)=>
        (kind==1 ? 1.055f : kind==2 ? .872f : .939f)+(serial*7&7)*.012f;

    // Build a dry mono call once. Only the sample math runs on the worker.
    // Two rough vocal folds drift apart, break into a shriek and fall back
    // into pulsed throat noise. The moving resonances follow the open jaw.
    private static float[] Synthesize()
    {
        const double tau=2*Math.PI;
        var pcm=new float[Rate*334/100];
        var noise=new System.Random(9157);
        double p=0,q=0,flutter=0,rasp=0,low=0,high=0,sub=0,shriek=0;
        static double Ramp(double x)
        {
            x=Math.Max(0,Math.Min(1,x));
            return x*x*(3-2*x);
        }
        for(int i=0;i<pcm.Length;i++)
        {
            double t=(double)i/Rate;
            double rise=Ramp((t-.14)/.67),drop=Ramp((t-1.87)/1.18);
            double strain=rise*(1-drop),crack=Ramp((t-1.22)/.084)*(1-Ramp((t-1.37)/.18));
            double breath=2*noise.NextDouble()-1;
            flutter+=.006*(breath-flutter);
            rasp+=.29*(breath-rasp);
            double f=65+114*strain+24*rise-28*drop+11*Math.Sin(4.8*t)+
                7*strain*Math.Sin(32*t+Math.Sin(t*8))+68*flutter-33*crack;
            p+=tau*f/Rate;
            q+=tau*(f*(1.47+.17*Math.Sin(3.7*t))-19+39*strain)/Rate;
            double growl=.76+.19*Math.Sin(p*.5)+.05*Math.Sin(p*.213);
            double mouth=(Math.Sin(p+.62*Math.Sin(p))+.42*Math.Sin(q+.81*Math.Sin(q)))*growl;
            double pressure=mouth*(.59-.37*crack)+rasp*(.22+.22*crack)+.07*breath;
            // Two damped state variable bandpasses, from throat to nasal cavity.
            double a=2*Math.Sin(Math.PI*(320+360*strain+59*Math.Sin(t*7))/Rate);
            double b=2*Math.Sin(Math.PI*(1270+920*strain-406*crack+93*Math.Sin(t*11))/Rate);
            low+=a*high; high+=a*(pressure-low-.17*high);
            sub+=b*shriek; shriek+=b*(pressure-sub-.097*shriek);
            double voice=.26*mouth+.46*high+(.13+.32*strain)*shriek+
                .078*Math.Sin(.5*p)+.089*rasp;
            double envelope=Ramp(t/.066)*Ramp((3.34-t)/.48)*(.51+.43*strain-.19*crack);
            double sample=.56*envelope*Math.Tanh(voice);
            if(i>=3777)sample+=pcm[i-3777]*.128*Ramp((3.34-t)/.24);
            pcm[i]=(float)sample;
        }
        return pcm;
    }

    private static AudioClip Howl(int kind)
    {
        if(howl)return howl;
        if(missing)return FieldAudio.Get(Near[kind]);
        recording??=Task.Run(Synthesize);
        if(!recording.IsCompleted)return null;
        try{
            var samples=recording.GetAwaiter().GetResult();
            howl=AudioClip.Create("Titan / pack summons",samples.Length,1,Rate,false);
            if(howl && howl.SetData(samples,0))return howl;
        }catch(Exception ex){Debug.LogWarning("Titan howl unavailable. "+ex.Message);}
        finally{recording=null;}
        if(howl)Object.Destroy(howl);
        howl=null;
        missing=true;
        return FieldAudio.Get(Near[kind]);
    }

    internal static void Tick(int i,AlienHunter hunter,Vector3 feet,float distanceSquared,double now,bool paused)
    {
        if(failed[i] || Application.isBatchMode || GameManager.IsBatchMode)return;
        try{
            var voice=voices[i];
            float limit=hunter?.Howling==true ? HowlRange : Range;
            if(hunter==null || hunter.Health<=0 || hunter.Death>0f || !(distanceSquared<limit*limit) ||
               !float.IsFinite(feet.sqrMagnitude) || !Settings.SoundOn){
                voice?.Stop();
                return;
            }
            if(paused){voice?.Pause();return;}
            if(voice==null || !voice.Source || voice.Serial!=hunter.Serial){
                Clear(i);
                voices[i]=voice=new Voice(hunter.Serial,hunter.Rank);
            }
            voice.Update(hunter,feet,distanceSquared,now);
        }catch(Exception ex){
            // A missing audio device must not interrupt combat or rendering.
            Clear(i);
            failed[i]=true;
            Debug.LogWarning("Kraken Mare wildlife sound unavailable. "+ex.Message);
        }
    }

    internal static void Clear(int i)
    {
        var voice=voices[i];
        voices[i]=null;
        failed[i]=false;
        if(voice==null || !voice.Source)return;
        voice.Stop();
        Object.Destroy(voice.Source.gameObject);
    }

    internal static void Dispose()
    {
        EndWarning();
        for(int i=0;i<voices.Length;i++)Clear(i);
        if(howl)Object.Destroy(howl);
        howl=null;recording=null;missing=false;
    }

    private sealed class Voice
    {
        internal readonly int Serial;
        internal readonly AudioSource Source;
        internal bool Calling {get;private set;}
        private readonly AudioLowPassFilter filter;
        private readonly int rank;
        private double firstApproach=-1;
        private double nextNear,nextAttack,nextCheck,retry,attackAt=-1;
        private double fadeOut=-1,started;
        private float previousSwing,previousRange=float.PositiveInfinity,gain,air=1f,occlusion;
        private bool paused,wall,underwater;
        private uint variation;

        internal Voice(int serial,int position)
        {
            Serial=serial;
            rank=position;
            variation=unchecked((uint)AlienRules.Roll(WorldManager.Seed,serial,73))|1u;
            var emitter=new GameObject("Kraken Mare hunter call"){hideFlags=HideFlags.HideAndDontSave};
            try{
                Source=emitter.AddComponent<AudioSource>();
                Source.playOnAwake=false;
                Source.loop=false;
                Source.spatialBlend=1f;
                Source.spread=8f;
                Source.dopplerLevel=0f;
                Source.rolloffMode=AudioRolloffMode.Linear;
                Source.minDistance=4.5f;
                Source.maxDistance=Range;
                filter=emitter.AddComponent<AudioLowPassFilter>();
                filter.lowpassResonanceQ=1f;
            }catch{
                Object.Destroy(emitter);
                throw;
            }
        }

        private float Vary()
        {
            variation^=variation<<13;variation^=variation>>17;variation^=variation<<5;
            return (variation&65535u)/65536f;
        }

        internal void StartWarning(AudioClip clip,Vector3 origin,int call)
        {
            Source.transform.position=origin;
            Source.maxDistance=255f;
            Source.pitch=call==1 ? .78f : .88f;
            Source.clip=clip;
            gain=.47f;
            SamplePath(origin);
            occlusion=wall ? 1f : 0f;
            Mix(.16f,1f);
            Source.Play();
        }

        internal bool ContinueWarning()
        {
            if(!Source)return false;
            if(paused){Source.UnPause();paused=false;}
            if(!Source.isPlaying)return false;
            Mix(.16f,1f);
            return true;
        }

        internal void Pause()
        {
            if(paused || !Source || !Source.isPlaying)return;
            Source.Pause();
            paused=true;
        }

        internal void Stop()
        {
            if(Source && (paused || Source.isPlaying))Source.Stop();
            paused=false;
            Calling=false;
            fadeOut=-1;
            attackAt=-1;
            firstApproach=-1;
            nextNear=0;
            previousSwing=0f;
            previousRange=float.PositiveInfinity;
        }

        internal void Update(AlienHunter h,Vector3 feet,float rangeSquared,double now)
        {
            if(paused){Source.UnPause();paused=false;}
            bool swing=h.Attack>0f;
            bool onset=swing && (previousSwing<=0f || h.Attack<previousSwing-.25f);
            bool closing=rangeSquared<previousRange || h.Speed>.25f;
            previousSwing=h.Attack;
            previousRange=rangeSquared;

            bool summon=h.Howling && !swing && h.LeapPhase<=0f;
            if(!Source.isPlaying)Calling=false;
            if(Source.isPlaying && Calling!=summon){
                // Do not let a stale near-call occupy a summon, or let the
                // last howl keep playing after the pack resumes pursuit.
                if(fadeOut<0 || now<fadeOut)fadeOut=now;
                if(now-fadeOut<.072d && !onset){
                    Mix(h.Burrow,1f-(float)((now-fadeOut)/.072d));
                    return;
                }
                Source.Stop();
                Calling=false;
            }
            fadeOut=-1;
            if(summon)attackAt=-1;

            // An attack can interrupt the warning. Briefly fade the warning
            // first, and leave gaps between calls during repeated swipes.
            if(onset && now>=nextAttack){
                attackAt=now+(Source.isPlaying ? .055d : 0d);
                retry=0d;
            }
            if(attackAt>=0 && now>attackAt+.36d)attackAt=-1;
            bool attacking=attackAt>=0 && now>=attackAt;
            // Start the first call outside the rush radius. Space out answers
            // from the wings so five voices do not mask one another.
            bool approaching=rangeSquared<=Approach*Approach && (h.Burrow<.86f || rangeSquared<14f*14f);
            if(firstApproach<0 && approaching && closing)firstApproach=now+rank*.36d;
            bool near=!summon && attackAt<0 && !swing && !Source.isPlaying && now>=nextNear &&
                firstApproach>=0 && now>=firstApproach && approaching && (closing || nextNear==0);
            float phase=summon ? CryTime((float)(now%4096d),h.Kind,Serial) : 0f;
            bool answer=summon && !Source.isPlaying && phase<2.5f && AlienDirector.Summons.CanPlay(Serial);
            bool start=now>=retry && (attacking || near || answer);
            if(!start && !Source.isPlaying)return;

            float buried=Mathf.Clamp01(h.Burrow);
            Vector3 mouth=h.Kind==AlienRules.Flyer
                ? AlienVisuals.Mouth(h.Kind,feet,h.Forward,h.Attack)
                : h.Kind==AlienRules.Burrower
                ? Vector3.Lerp(AlienVisuals.Head(h.Kind,feet,h.Forward,0f,h.Attack),feet+Vector3.up*.09f,buried)
                : feet+Vector3.up*Mathf.Lerp(.73f*AlienRules.Height(h.Kind),.09f,buried)
                    +h.Forward*(.17f*(1f-buried));
            if(summon)mouth+=Vector3.up*.19f;
            Source.transform.position=mouth;
            if(start || now>=nextCheck){
                SamplePath(mouth);
                nextCheck=now+.18d;
            }
            if(air<=0f){Stop();retry=now+.3d;return;}
            if(start){
                var clip=answer ? Howl(h.Kind) : FieldAudio.Get((attacking ? Attack : Near)[h.Kind]);
                if(answer && !clip){retry=now+.12d;return;}
                if(clip){
                    Source.Stop();
                    Source.clip=clip;
                    Calling=answer;
                    Source.maxDistance=answer ? HowlRange : Range;
                    Source.pitch=answer ? Pitch(h.Kind,Serial) :
                        (h.Kind==AlienRules.Flyer ? 1.24f : attacking ? .94f : .87f)+Vary()*.14f;
                    gain=answer ? .80f : ((attacking ? .83f : .73f)+.08f*Vary())*(rank==0 ? 1f : .64f);
                    if(answer){
                        started=now;
                        Source.timeSamples=(int)(Mathf.Min(phase,clip.length*.75f)*clip.frequency);
                    }
                    if(attacking){
                        attackAt=-1;
                        nextAttack=now+Math.Max(2.65d,clip.length/Source.pitch+.52d)+Vary()*.81d;
                    }
                    nextNear=now+5.5d+Vary()*5d;
                    occlusion=wall ? 1f : 0f;
                    Mix(buried,answer ? 0f : 1f);
                    Source.Play();
                    if(answer)AlienDirector.Summons.Played();
                    return;
                }
                // FieldAudio caches failures. Leave the other cue available.
                if(attacking){nextAttack=double.PositiveInfinity;attackAt=-1;}
                else nextNear=double.PositiveInfinity;
            }
            if(Source.isPlaying)Mix(buried,Calling ? Mathf.Clamp01((float)(now-started)/.065f) :
                attackAt<0 ? 1f : Mathf.Clamp01((float)(attackAt-now)/.055f));
        }

        private void SamplePath(Vector3 mouth)
        {
            var listener=InventoryManager.ParentHuman;
            if(!listener){air=0f;return;}
            Vector3 ear=listener.HeadBone ? listener.HeadBone.position : listener.CenterPosition+Vector3.up*.65f;
            wall=AlienTerrain.Blocked(ear,mouth,out _,out _);
            underwater=CameraController.IsUnderWater ||
                (Titan.Read(out var front) && ear.y<front.SeaLevel && Sea.Open(ear));
            var atmosphere=listener.WorldAtmosphere ??
                listener.GridController?.AtmosphericsController?.SampleGlobalAtmosphere(listener.WorldGrid);
            float pressure=atmosphere!=null && !atmosphere.BeingDestroyed ? atmosphere.PressureGasses.ToFloat() : 0f;
            air=underwater ? .46f : float.IsFinite(pressure) ? Mathf.Clamp01(pressure/3f) : 0f;
        }

        private void Mix(float buried,float fade)
        {
            if(!Source.outputAudioMixerGroup && AudioManager.Instance?.MixerGroups.TryGetValue(WorldMixer,out var group)==true)
                Source.outputAudioMixerGroup=group;
            occlusion=Mathf.MoveTowards(occlusion,wall ? 1f : 0f,Time.unscaledDeltaTime*8f);
            float level=gain*fade*air*(1f-.53f*occlusion)*(1f-.78f*buried);
            if(!Source.outputAudioMixerGroup){
                var settings=Settings.CurrentData;
                level*=Mathf.Clamp01(settings.MasterVolume*.01f)*Mathf.Clamp01(settings.SoundVolume*.01f)
                    *Mathf.Clamp01(ListenerEffectManager.WorldVolumeMultiplier);
            }
            Source.volume=Mathf.Clamp01(level);
            float cutoff=underwater ? 860f : Mathf.Lerp(18500f,1420f,occlusion);
            filter.cutoffFrequency=Mathf.Lerp(cutoff,540f,buried);
        }
    }
}
