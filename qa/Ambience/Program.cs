using KrakenMare;

const int rate=StormNoise.Rate;
static float[] Render(float wet)
{
    var noise=new StormNoise();
    var result=new float[rate*2*8];
    var block=new float[960];
    for(int i=0;i<result.Length;i+=block.Length){
        float surge=.5f+.5f*MathF.Sin(.47f*i/(2*rate));
        noise.SetShower(surge,wet);
        noise.Fill(block);
        block.CopyTo(result,i);
    }
    return result;
}

static float[] Superstorm(float age)
{
    const int seed=25;
    double onset=4300d-new Front(4300d,seed).StormAge;
    var noise=new StormNoise();
    var result=new float[rate*2*8];
    var block=new float[960];
    for(int i=0;i<result.Length;i+=block.Length){
        var f=new Front(onset+age+i/(2d*rate),seed);
        if(f.Kind!=7)throw new Exception("Expected electrical superstorm");
        float force=f.Mode==2 ? Math.Clamp(f.Wind/21f,0f,1f) : 0f;
        float t=Math.Clamp(((float)f.StormAge-1f)/8f,0f,1f);
        float hit=f.Mode==2 ? 1f-t*t*(3f-2f*t) : 0f;
        float surge=.5f+.5f*(float)Math.Sin(f.Seconds*.47+(f.StormSeed&255));
        noise.SetSuperstorm(force,hit,surge);
        noise.Fill(block);
        block.CopyTo(result,i);
    }
    return result;
}

static void Save(string path,float[] pcm)
{
    using var writer=new BinaryWriter(File.Create(path));
    writer.Write("RIFF"u8);writer.Write(36+2*pcm.Length);
    writer.Write("WAVEfmt "u8);writer.Write(16);writer.Write((short)1);writer.Write((short)2);
    writer.Write(rate);writer.Write(rate*4);writer.Write((short)4);writer.Write((short)16);
    writer.Write("data"u8);writer.Write(2*pcm.Length);
    for(int i=0;i<pcm.Length;i++){
        float fade=Math.Min(1f,Math.Min(i,pcm.Length-1-i)/(float)(rate/5));
        writer.Write((short)(pcm[i]*32767*fade));
    }
}

static double Db(double energy)=>10*Math.Log10(energy);
static double Measure(string label,float[] pcm,double maxDifference=-5)
{
    double energy=0,change=0;
    for(int i=2;i<pcm.Length;i++){
        float x=pcm[i],d=x-pcm[i-2];
        if(!float.IsFinite(x) || Math.Abs(x)>=.9f)throw new Exception(label+" has invalid samples or clips");
        energy+=x*x;
        change+=d*d;
    }
    double rms=Db(energy/pcm.Length),diff=Db(change/pcm.Length);
    Console.WriteLine($"{label} level {rms:F2} dBFS, first difference {diff:F2} dBFS, peak {pcm.Max(x=>Math.Abs(x)):F3}");
    // Weight fast sample changes relative to total energy, so simply
    // lowering gain still fails. In 0.5.14 the isolated rain was -0.13 dB.
    if(!(diff-rms < maxDifference))throw new Exception(label+" has too much broadband hiss");
    return rms;
}
var wet=Render(1f);
var dry=Render(0f);
var rain=wet.Zip(dry,(a,b)=>a-b).ToArray();
double full=Measure("Shower",wet);
double wind=Measure("No rain",dry);
double drops=Measure("Rain alone",rain);
if(full< -36 || full> -27 || drops<wind-4)throw new Exception("Shower level or balance");
if(Measure("Light rain",Render(.25f))>=full-1)throw new Exception("Shower does not follow local rain");

static bool IsMono(float[] data)
{
    for(int i=0;i<data.Length;i+=2)if(data[i]!=data[i+1])return false;
    return true;
}
if(!IsMono(dry) || IsMono(wet))throw new Exception("Stereo rain outside the shower or absent at its centre");
var stream=new StormNoise();
var buffer=new float[1024];
stream.SetShower(.5f,1f);
stream.Fill(buffer);
long start=GC.GetAllocatedBytesForCurrentThread();
for(int i=0;i<400;i++)stream.Fill(buffer);
if(GC.GetAllocatedBytesForCurrentThread()!=start)throw new Exception("Allocations in audio callback");
stream.Set(.3f,.1f,.1f,410f,0,0,0,0,0);
for(int i=0;i<48;i++)stream.Fill(buffer);
if(!IsMono(buffer))throw new Exception("Rain persisted after changing weather");
if(args.Length>0)Save(args[0],wet);
// The old peak mix measured -3.4 dB relative first-difference energy.
// Check both the distant warning and the loudest part of the gale.
var peak=Superstorm(40);
if(args.Length>1)Save(args[1],peak);
double storm=Measure("Superstorm",peak,-8);
double warning=Measure("Superstorm warning",Superstorm(-10),-8);
Measure("Superstorm onset",Superstorm(0),-8);
Measure("Superstorm departure",Superstorm(Front.SuperDuration-8),-8);
if(IsMono(peak) || storm< -26 || storm> -18 || warning>storm-4)
    throw new Exception("Superstorm stereo width or warning balance");
stream.SetSuperstorm(1,0,.5f);
stream.Fill(buffer);
start=GC.GetAllocatedBytesForCurrentThread();
for(int i=0;i<400;i++)stream.Fill(buffer);
if(GC.GetAllocatedBytesForCurrentThread()!=start)throw new Exception("Allocations in gale callback");
stream.Set(.3f,.1f,.1f,410f,0,0,0,0,0);
for(int i=0;i<48;i++)stream.Fill(buffer);
if(!IsMono(buffer))throw new Exception("Gale persisted after changing weather");
Console.WriteLine("PASS shower and superstorm stereo, spectrum, intensity, weather transitions and audio allocations.");
