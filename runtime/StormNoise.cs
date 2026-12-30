namespace KrakenMare;

// One stereo PCM stream. Keep all filter history on the audio thread and
// let the main thread publish only scalar targets. The reader never calls
// Unity, takes a lock, allocates a sample buffer or starts a one-shot voice.
internal sealed class StormNoise
{
    internal const int Rate=24000;
    private volatile float low,wind,howl,resonance,wet,grit,snow,charge,ice,shower,gale;
    private readonly Channel left=new(0x5017e1u),right=new(0xf01d2bu);
    private uint seed=0x86792fbu;
    private float roll,gust,breath,bass,sub,air,rumble,blast;
    private float whine,frequency=.1f,rain,dust,frost,staticAir,fractures,patter,crosswind;
    private float howlLow,howlBand,crack,groan,spark,galeSwell=1f;

    internal void SetShower(float surge,float coverage)
    {
        // This small cell has light winds even at its peak. Keep the
        // monsoon's continuous spray and hard impacts out of the shower.
        Set(.27f,.10f+.055f*surge,.10f,410f,0,0,0,0,0,coverage);
    }

    internal void SetSuperstorm(float force,float hit,float surge)
    {
        // Leave sharp transients to the actual strikes. The gale builds
        // through the warning without the snow hiss or random spark bursts.
        Set(.38f+.68f*force+.40f*hit,.08f+.13f*force+.06f*hit,
            .25f+.54f*force+.19f*surge,290f+96f*force+140f*surge,
            0,0,0,0,0,gale:.13f+.37f*force+.08f*hit);
    }

    internal void Set(float low,float wind,float howl,float hz,float rain,float dust,float snow,float charge,float ice,
        float shower=0f,float gale=0f)
    {
        this.low=low;this.wind=wind;this.howl=howl;
        resonance=hz*(6.2831853f/Rate);
        wet=rain;grit=dust;this.snow=snow;this.charge=charge;this.ice=ice;
        this.shower=shower;this.gale=gale;
    }

    private static float Random(ref uint x)
    {
        x^=x<<13;x^=x>>17;x^=x<<5;
        return (x>>8)*(1f/16777216f);
    }

    // Keep the distant bass centred. Faster fluctuations in each channel
    // give blowing dust, precipitation and the electrical hiss some width.
    internal void Fill(float[] data)
    {
        float targetLow=low,targetWind=wind,targetHowl=howl,targetPitch=resonance;
        float targetRain=wet,targetDust=grit,targetSnow=snow,targetArc=charge,targetIce=ice;
        float targetShower=shower,targetGale=gale;
        for(int i=0;i+1<data.Length;i+=2){
            // Slew the controls even across abrupt forecast corrections.
            if((i&31)==0){
                rumble+=.013f*(targetLow-rumble);
                blast+=.013f*(targetWind-blast);
                whine+=.013f*(targetHowl-whine);
                frequency+=.006f*(targetPitch-frequency);
                rain+=.012f*(targetRain-rain);
                patter+=.012f*(targetShower-patter);
                if(targetShower==0 && patter<.00001f)patter=0;
                crosswind+=.012f*(targetGale-crosswind);
                if(targetGale==0 && crosswind<.00001f)crosswind=0;
                dust+=.012f*(targetDust-dust);
                frost+=.012f*(targetSnow-frost);
                staticAir+=.012f*(targetArc-staticAir);
                fractures+=.012f*(targetIce-fractures);
            }
            float n=2f*Random(ref seed)-1f;
            // Slow turbulent pressure changes and faster flutter modulate
            // a broad wind band and a drifting, narrowly filtered whistle.
            roll+=.000045f*(n-roll);
            gust+=.00031f*(n-gust);
            breath+=.0016f*(n-breath);
            float gusts=Limit(1f+roll*49f+gust*16f,.48f,1.44f);
            if(crosswind>0){
                // Give superstorm gusts a longer swell. Crossfade the
                // envelope too if a forecast correction switches storms.
                galeSwell+=.00023f*(gusts-galeSwell);
                gusts+=(galeSwell-gusts)*Limit(crosswind*2f,0f,1f);
            }
            bass+=.019f*(n-bass);
            sub+=.0047f*(bass-sub);
            air+=.094f*(n-air);
            float tune=frequency*Limit(1f+roll*31f+gust*8f,.75f,1.35f);
            howlLow+=tune*howlBand;
            howlBand+=tune*(n-howlLow-.184f*howlBand);
            // Occasional pressure cracks trail off into a low groan. Short
            // static bursts leave the lightning system's loud reports clear.
            float eventRoll=Random(ref seed);
            if(eventRoll<.000022f*fractures){crack=1f;groan=1f;}
            if(eventRoll>1f-.00011f*staticAir)spark=.42f+.58f*Random(ref seed);
            crack*=.9972f;
            groan*=.99982f;
            spark*=.99933f;
            float deep=(bass-sub)*(1.32f*rumble+.93f*groan);
            float rushing=(air-bass)*.55f*blast;
            float whistle=howlBand*(.148f*whine+.12f*groan);
            float centre=(deep+rushing+whistle)*gusts;
            float sweep=Limit(gusts+breath*8f,.4f,1.64f);
            float hiss=.064f*rain+.055f*frost+.046f*dust;
            data[i]=left.Sample(centre,sweep,hiss,rain,dust,frost,spark,crack,patter,crosswind);
            data[i+1]=right.Sample(centre,sweep,hiss,rain,dust,frost,spark,crack,patter,crosswind);
        }
    }

    private static float Limit(float x,float min,float max)=>x<min?min:x>max?max:x;

    private sealed class Channel
    {
        private uint seed;
        private float mid,high,drop,wetLow,wetBand,grain,spit,shiver;
        private float mist,body,splash,attack,decay,tone=.3f,tapLow,tapBand;
        private float gust,drift,eddy;

        internal Channel(uint seed)=>this.seed=seed;

        private float Shower(float amount,float pick,float sweep)
        {
            // A soft distant wash and individual drops on nearby surfaces.
            // Vary each splash's pitch and tail. Ease into the noise burst
            // over a millisecond so its leading edge doesn't click.
            mist+=.16f*(mid-mist);
            body+=.045f*(mist-body);
            if(pick<amount*.00135f){
                float size=Random(ref seed);
                splash=.17f+.56f*size*size;
                decay=.993f+.0045f*size;
                tone=.23f+.45f*Random(ref seed);
            }
            attack+=.044f*(splash-attack);
            splash*=decay;
            tapLow+=tone*tapBand;
            tapBand+=tone*(attack*mid-tapLow-.33f*tapBand);
            return amount*((mist-body)*(.065f+.025f*sweep)+.34f*tapBand+.20f*attack*mist);
        }

        internal float Sample(float centre,float sweep,float hiss,float rain,float dust,float snow,float spark,float crack,
            float patter,float crosswind)
        {
            float n=2f*Random(ref seed)-1f;
            mid+=.26f*(n-mid);
            high+=.81f*(n-high);
            float white=high-mid;
            float pick=Random(ref seed);
            // Scattered wet taps carry a rounded impact under the spray.
            // The drier blowing grains rattle much faster and die away sooner.
            float impact=0f;
            if(pick<rain*.0046f){drop=.34f+.54f*Random(ref seed);impact=drop;}
            if(pick>1f-.013f*dust)grain=.35f+.65f*Random(ref seed);
            if(pick>.47f && pick<.47f+.0024f*snow)shiver=.32f+.56f*Random(ref seed);
            drop*=.987f;grain*=.84f;shiver*=.982f;
            wetLow+=.29f*wetBand;
            wetBand+=.29f*(impact-wetLow-.125f*wetBand);
            spit=pick<spark*.084f?1f:spit*.73f;
            float drizzle=.37f*wetBand+.36f*drop*mid;
            float air=white*(hiss+.49f*grain+.16f*shiver)*sweep;
            float snaps=(n-mid)*(.29f*spit+.14f*spark+.31f*crack);
            float signal=centre+drizzle+air+snaps;
            if(patter>0)signal+=Shower(patter,pick,sweep);
            if(crosswind>0){
                // Rounded stereo gusts. Keep the lowest rumble centred.
                gust+=(.033f+.039f*sweep)*(mid-gust);
                eddy+=.18f*(gust-eddy);
                drift+=.027f*(eddy-drift);
                signal+=(eddy-drift)*crosswind*sweep;
            }
            // Gentle saturation on the strongest coincident impulses only.
            return signal/(1f+.34f*signal*signal);
        }
    }
}
