using System;

namespace KrakenMare;

// One map-wide forecast from a saved clock and world seed. Individual sensors,
// turbines and people then sample the moving wind field in world coordinates.
internal readonly struct Front
{
    internal readonly LongNight Night;

    // A separate orbit-scale event can overlap any of the moving weather
    // systems. Each nominal five-day boundary has a seeded one-day jitter.
    // Subtract the initial jitter so day zero is always the first landing.
    // Consecutive starts differ by 4, 5 or 6 days, with no calendar replay.
    internal readonly struct LongNight
    {
        internal readonly int Sequence;
        internal readonly double Until, Remaining;
        internal readonly float Depth, Reception;
        internal readonly bool Warning;
        internal bool Active=>Remaining>0;

        internal static double StartDay(int seed,int sequence)
        {
            int salt=seed^0x13567abd;
            return sequence*5d+(Mix(sequence,salt)&1u)-(Mix(0,salt)&1u);
        }

        internal LongNight(double age,int seed,double day)
        {
            this=default;
            Reception=1f;
            if(!(age>=0) || !double.IsFinite(age) || !(day>0))return;
            int n=(int)Math.Min(int.MaxValue-2,Math.Max(1d,Math.Floor(age/(day*5d))));
            // Three quarters of a day under the cloud, with a quarter-day
            // heads up for crews that have a powered orbital weather link.
            double start=StartDay(seed,n)*day;
            if(age>=start+.75d*day)start=StartDay(seed,++n)*day;
            if(age>=start+.75d*day)start=StartDay(seed,++n)*day;
            Sequence=n;
            Until=Math.Max(0,start-age);
            Warning=Until>0 && Until<=day*.25d;
            if(age<start)return;
            double elapsed=age-start;
            Remaining=start+.75d*day-age;
            Depth=Ramp(elapsed/(.045d*day))*Ramp(Remaining/(.075d*day));
            // Irregular short dropouts on the receiver. Keep the emergency
            // captions, controls and all actual multiplayer traffic intact.
            double cycle=elapsed%37d;
            float dip=Ramp((cycle-7)/.4d)*Ramp((10-cycle)/.65d)+
                Ramp((cycle-26)/.25d)*Ramp((27.5d-cycle)/.35d);
            Reception=1f-.96f*Depth*dip;
        }
    }
    internal readonly double Seconds, Until, Remaining, StormAge;
    internal readonly float Haze, Rain, Wind, SeaLevel, Transmission;
    internal readonly int Mode, Kind, Category, StormSeed, FloodSeed, Bearing;
    internal readonly float Electric, Snow, SnowCover, Dust, Cold;
    internal readonly float FromX, FromZ, EyeX, EyeZ, Flood, Sediment, Downburst;
    internal const double Warning = 300, HorizonLead = Warning + 20, Cycle = 1200;
    internal const int SuperDuration = 120, RedDuration = 228;
    internal const int CycloneHours = 10;
    // The visible column meets the ground here. Dust and spray extend
    // beyond it, but the destructive updraft occupies only the inner swath.
    internal const float FunnelRadius = 65f, FunnelHeight = 550f;
    internal const float CycloneReach = 860f;
    private readonly float lane;
    internal readonly double CycloneDuration;
    // The forecast advances immediately at the all-clear. Rendering keeps
    // the same weather system on its route until it passes over the horizon.
    // Use slot n, already retained for the physical tide and cold tails, so
    // loading a save or joining during the departure needs no local history.
    internal readonly Passage Sky;
    internal readonly struct Passage
    {
        internal readonly int Kind, Seed, Bearing;
        internal readonly double Age, Length;
        internal readonly float FromX, FromZ, Lane;
        internal Passage(int slot,int seed,double age,double cyclone)
        {
            Kind=EventFor(slot);
            Seed=unchecked(seed ^ (slot*16381));
            Age=age;
            Length=Duration(Kind,cyclone);
            Bearing=(int)(Mix(slot,seed ^ 0x7f1c5be)%360u);
            double bearing=Bearing*Math.PI/180d;
            FromX=(float)Math.Sin(bearing);
            FromZ=(float)Math.Cos(bearing);
            Lane=(int)(Mix(slot,seed ^ 0x6d730bc1)%2681u)-1340;
        }

        internal (float X,float Z) CycloneAt(double age)
        {
            // Continue beyond the map at the approach speed even on worlds
            // with very short/long days. Preserve the phase at the last tick.
            if(age>Length)age=Length*(1d+(age-Length)/500d);
            return Track(age,Length,Lane,FromX,FromZ);
        }
        internal (float X,float Z) Bend(float h,float age)=>FunnelOffset(h,age,FromX,FromZ);
    }
    private const int Slots = 24, CycloneSlot = 10;
    private const int SnowDuration = 310, MegaDuration = 390, MaxJitter = 160;
    internal const float ShowerPeak=.76f;
    // At least four slots between identical fronts, including the wrap
    // from shower 22 to shower 2. The opening sequence through the first
    // cyclone is unchanged. Inversion and shower have traded slots 11/14.
    internal static int EventFor(int n) => (n % Slots) switch {
        0 or 6 or 12 or 18 => 4, 3 or 9 or 15 or 21 => 7,
        1 or 13 => 5, 2 or 11 or 17 or 22 => 8, 4 or 16 => 6,
        5 or 19 => 10, 7 => 1, 8 or 20 => 3, CycloneSlot => 11, 14 => 2, _ => 9 };
    internal string Name => Kind switch {
        11=>"Polar cyclone",10=>"Equinox windstorm",9=>"Methane megastorm",8=>"Convective shower",
        7=>"Electrical superstorm",6=>"Organic dust wall",5=>"Methane snow",4=>"Red lightning",
        3=>"Double squall",2=>"Inversion",_=>"Methane monsoon"};
    internal static string Compass(int degrees) => ((degrees + 22) / 45 % 8) switch {
        0=>"N",1=>"NE",2=>"E",3=>"SE",4=>"S",5=>"SW",6=>"W",_=>"NW"};
    internal bool InCyclone => Kind==11 && Mode==2;
    internal bool InCategoryFive => Category==5 && Mode==2;

    // One exceptional, map-wide high-wind front in every two rotations.
    // Select from squalls, snow, dust, monsoons and megastorms. Keep 15
    // intervening fronts even if the next block picks its earliest slot.
    // Local funnels, lightning ignition and the equinox cleanup retain
    // separate rules and can never coincide with the non-breaking event.
    internal static int CategoryFor(int slot, int seed)
    {
        const int span = Slots * 2;
        int severe = (Mix(slot / span, seed ^ 0x32e47ba9) % 10u) switch {
            0=>8, 1=>13, 2=>16, 3=>20, 4=>23, 5=>28, 6=>31, 7=>32, 8=>37, _=>40
        };
        if (slot % span == severe) return 5;
        uint roll = Mix(slot, seed ^ 0x51a264db) % 100u;
        return EventFor(slot) switch {
            2 or 8 => 1,
            9 or 11 => 4,
            3 or 7 => roll < 60 ? 3 : 4,
            6 => roll < 70 ? 3 : 4,
            _ => slot == 0 || roll < 65 ? 2 : 3
        };
    }

    // Power is available to the grid only where the turbine actually
    // catches the wind. Keep clear weather and the squall lull unchanged.
    internal static float TurbineOutput(float local, float regular, float storm, int category)
    {
        if (!(local > 0f)) return 0f;
        float speed = local / .76f;
        float baseline = regular * Math.Min(1f, .55f * speed + .45f * speed * speed * speed);
        float boost = Math.Min(1f, TurbineBoost(local));
        if (boost == 0f) return baseline;
        float multiplier = category switch { 2=>1.5f, 3=>2f, 4=>3f, 5=>5f, _=>1f };
        return baseline + boost * Math.Max(0f, storm * multiplier - regular);
    }
    // The storm term of the actual turbine curve. A dig needs the same
    // local wind as an exposed turbine, even on a map with no turbines.
    internal static float TurbineBoost(float speed) => Math.Max(0f,speed-2.5f)/7f;

    // Retain the equinox downbursts and their peak edit budget. Other
    // storms carry soil according to wind speed, independent of rainfall.
    internal double InfillRate => Mode==2 && TurbineBoost(Wind)>0f
        ? Math.Min(12.5d,Wind*1.25d)*(Kind==10 ? Sediment : 1f) : 0d;
    internal bool CanRestoreAt(float x,float z) => InfillRate>0d &&
        (!InCyclone || TurbineBoost(WindAt(x,z).Speed)>0f);

    // A cyclone travels opposite From along a lane that weaves 95 m
    // either side of centre. Revisit cuts ahead of it, skipping those
    // already behind the wind field or too far to the side to ever enter.
    internal bool WindMayArrive(float x,float z) => InCyclone &&
        (x-EyeX)*FromX+(z-EyeZ)*FromZ<=CycloneReach &&
        Math.Abs(x*FromZ-z*FromX-lane)<=CycloneReach+95f;
    internal double InfillRevisit => InCyclone ? Math.Min(45d,CycloneDuration/12d) : 45d;
    private static float Ramp(double x) { x = Math.Max(0, Math.Min(x, 1)); return (float)(x*x*(3-2*x)); }
    private static uint Mix(int n, int seed) {
        uint bits = unchecked((uint)(seed + 7919*n));
        bits ^= bits >> 16; bits = unchecked(bits * 0x7feb352du); bits ^= bits >> 15;
        return bits;
    }
    private static double Start(int n, int seed, double spacing, double extra)
    {
        int pastCyclones = n/Slots + (n%Slots>CycloneSlot ? 1 : 0);
        return n*spacing + extra*pastCyclones + 640 + Mix(n,seed)%(MaxJitter+1u);
    }
    private static double Duration(int kind, double cyclone) => kind switch {
        1=>265,2=>260,4=>RedDuration,5=>SnowDuration,6=>295,7=>SuperDuration,
        8=>85,9=>MegaDuration,10=>330,11=>cyclone,_=>365};

    internal Front(double seconds, int seed):this(seconds,seed,false) {}
    internal Front(double seconds, int seed, bool nativeSnow, int rise = 0, int daySeconds = 1200,
        double landingAge = -1d)
    {
        Seconds = seconds;
        // Stationeers specifies the length of one in-game day in elapsed
        // seconds. A ten-hour passage takes 500 s at the default day length.
        double day=daySeconds>0 ? daySeconds : Cycle;
        Night=new LongNight(landingAge,seed,day);
        CycloneDuration=day*(CycloneHours/24d);
        // Leave three whole game days from the previous all-clear to the
        // next approach of that type, even at opposite jitter extremes.
        // The longest fixed front is the megastorm. Give the cyclone its
        // own extension only if it still needs longer than the wider slot.
        double spacing=Math.Max(Cycle,Math.Ceiling((3d*day+MaxJitter+MegaDuration+HorizonLead)/4d));
        double extra=Math.Max(0d,CycloneDuration-500d-(spacing-Cycle));
        double repeat=Slots*spacing+extra;
        int block=(int)Math.Floor(seconds/repeat);
        double position=seconds-block*repeat;
        if(position>=(CycloneSlot+1)*spacing)
            position=Math.Max(CycloneSlot*spacing,position-extra);
        int n=block*Slots+(int)Math.Floor(position/spacing);
        // Retain the outgoing front's tide, flood and cold tails across slot
        // boundaries. Even the longest cyclone ends before the next approach.
        if (n>0 && seconds < Start(n,seed,spacing,extra)-HorizonLead) --n;
        double t = seconds - Start(n,seed,spacing,extra);
        int kind = EventFor(n);
        double end = t - Duration(kind,CycloneDuration);
        Sky=new Passage(n,seed,t,CycloneDuration);
        var forecast = end >= 0 ?
            new Passage(n+1,seed,seconds-Start(n+1,seed,spacing,extra),CycloneDuration) : Sky;
        Kind = forecast.Kind;
        Category = CategoryFor(end >= 0 ? n + 1 : n, seed);
        StormAge = forecast.Age;
        Until = Math.Max(0,-StormAge);
        Remaining = t >= 0 ? Math.Max(0,-end) : 0;
        Mode = Remaining > 0 ? 2 : Until <= Warning ? 1 : 0;
        StormSeed = forecast.Seed;
        FloodSeed = Sky.Seed;
        Bearing = forecast.Bearing;
        FromX = forecast.FromX;
        FromZ = forecast.FromZ;
        // A slow track, distinct from the much faster wind around the eye.
        // Traverse a seeded lane across the 4 km map. A broad lateral
        // offset means even a base at the origin can miss a storm entirely.
        // Seed, slot and time are the only inputs, never player positions.
        lane = forecast.Lane;
        var centre = Track(StormAge, CycloneDuration, lane, FromX, FromZ);
        EyeX = centre.X;
        EyeZ = centre.Z;

        // The warning has already given crews time to prepare. Once the
        // front arrives, the local wind and precipitation build together.
        float envelope = Ramp(t/9) * Ramp(-end/16);
        float eye = kind==3 ? Ramp((t-103)/15)*Ramp((188-t)/10) : 0;
        float calm = kind==2 ? envelope : Ramp(end/16)*Ramp((EndForCalm(kind)-end)/20);
        Electric=kind switch {4=>Ramp(t/8)*Ramp(-end/12),7=>Ramp(t/2)*Ramp(-end/1.6),_=>0};
        float storm = kind==2 ? 0 : envelope * (1-eye);
        float variable = (float)(0.5+0.5*Math.Sin(0.014*seconds + seed%37));
        float scud = Ramp((t+120)/125)*Ramp((70-end)/80);
        float gust=(float)(.86+.09*Math.Sin(.41*t)+.05*Math.Sin(1.03*t));
        Downburst = kind==10 ? storm * Ramp((gust-.8f)/.18f) : 0;
        float peak=kind switch {3 when t>185=>24,7=>24,6=>23,4=>19,5=>20,8=>3,9=>24,10=>9.7f,11=>20,_=>18};
        float quiet = .30f + .28f*variable;
        Wind = kind==11 ? quiet+(20f-quiet)*storm :
            (1-calm)*(1-eye)*(quiet+storm*peak*gust);
        if (kind==10) Wind=Math.Min(10f,Wind);
        Snow = nativeSnow ? 1 : kind==7 ? Ramp(t/8)*Ramp(-end/12) : kind==5 ? storm : 0;
        // An inversion traps a cold, optically dense layer at ground level.
        // It stays dry and windless. StormCold applies the methane floor.
        Cold=kind==7 ? Ramp((t+40)/55)*Ramp((45-end)/60) :
            Math.Max(.90f*Snow,kind==2 ? .88f*envelope : 0f);
        // The dry outflow arrives in front of the heavy methane rain.
        Dust = kind switch { 6=>storm,10=>storm*.38f+.38f*Downburst,
            1 or 9=>Ramp(t/7)*Ramp((62-t)/21),_=>0 };
        Sediment = kind==10 ? storm*(.38f+.62f*Downburst) : 0;
        Rain = nativeSnow ? 0 : kind switch {
            5 or 6 or 7 or 10=>0, 1 or 9=>storm*Ramp((t-48)/23),
            8=>storm*ShowerPeak,4=>storm*.94f,_=>storm };
        Flood = kind==9 && !nativeSnow ? Ramp((t-72)/72)*Ramp((145-end)/165) : 0;
        int snowSlot = kind is 5 or 7 ? n : n-1;
        int snowKind = snowSlot >= 0 ? EventFor(snowSlot) : 0;
        double snowAge = snowKind is 5 or 7 ? seconds-Start(snowSlot,seed,spacing,extra) : -1;
        double fallTime = snowKind==7 ? SuperDuration : SnowDuration;
        SnowCover = nativeSnow ? 1f : Ramp(snowAge/(snowKind==7 ? 42 : 75))*Ramp((fallTime+660-snowAge)/600);
        float cover = kind==8 ? .53f : kind==11 ? .55f : 1f;
        Haze = Math.Min(1f, .04f+.17f*variable+cover*(.28f*scud+.60f*storm)+
            (kind==2?.90f:.70f)*calm+.24f*Dust+.18f*Snow);
        float crest = kind is 2 or 6 or 8 or 10 ? 0 : Ramp((t+12)/125)*Ramp((90-end)/105);
        float trough = kind==2 ? envelope : Ramp((end-70)/65)*Ramp((305-end)/100);
        SeaLevel = 20f + rise + .25f*(float)Math.Sin(seconds*(2*Math.PI/(15.945*1200)) + seed%23)
            + (kind is 3 or 9 or 11 ? .65f : .35f)*crest - .20f*trough;
        Transmission = .10f*(1f-.87f*Haze);
        if(Night.Depth>0){
            Cold=Math.Max(Cold,Night.Depth);
            Haze=Math.Max(Haze,.85f*Night.Depth);
            Transmission*=1f-Night.Depth;
        }
    }

    private static (float X,float Z) Track(double age,double duration,float lane,float fromX,float fromZ)
    {
        float along = 2280f - 4560f * (float)(age / (age < 0 ? 500d : duration));
        float cross = lane + 95f * (float)Math.Sin(.013 * age * 500d / duration + lane * .021);
        return (fromX * along + fromZ * cross, fromZ * along - fromX * cross);
    }

    // Let rendering interpolate between forecast samples without keeping
    // a second path or integrating a separate, client-dependent velocity.
    internal (float X,float Z) EyeAt(double age) => Track(age,CycloneDuration,lane,FromX,FromZ);

    // Both the mesh and airborne targets follow the same tilt, bend and
    // widening. The cross-track vector is perpendicular to the storm lane.
    internal (float X,float Z) FunnelOffset(float h,float age)=>FunnelOffset(h,age,FromX,FromZ);

    private static (float X,float Z) FunnelOffset(float h,float age,float fromX,float fromZ)
    {
        float along=h*h*69f;
        float cross=h*(29f*(float)Math.Sin(6.8f*h-.15f*age)+13f*(float)Math.Sin(13f*h+.23f*age));
        return (fromX*along+fromZ*cross,fromZ*along-fromX*cross);
    }

    internal static float FunnelWidth(float h) => .78f*FunnelRadius+h*(29f+h*(71f+201f*h*h*h));

    internal float FunnelAt(float x,float y,float z,out (float X,float Z) radial) =>
        FunnelAt(x,y,z,out radial,out _);

    // Debris hits inside the visible column. Air already converges further
    // out, through the cloud of dust or spray surrounding its foot.
    internal float FunnelAt(float x,float y,float z,out (float X,float Z) radial,out float inflow)
    {
        radial=default;
        inflow=0f;
        if (!InCyclone || Wind<=7f || y<=SeaLevel || y>=SeaLevel+FunnelHeight) return 0f;
        float h=(y-SeaLevel)/FunnelHeight;
        var shift=FunnelOffset(h,(float)StormAge);
        x-=EyeX+shift.X; z-=EyeZ+shift.Z;
        radial=(x,z);
        double distance=Math.Sqrt(x*x+z*z);
        float radius=FunnelWidth(h)/.78f;
        float gain=Ramp((Wind-7f)/11f)*(1f-Ramp((h-.80f)/.20f));
        inflow=Ramp((radius+90f-distance)/70f)*gain;
        return Ramp((radius+40f-distance)/40f)*gain;
    }

    internal int BearingAt(float x, float z)
    {
        if (Kind!=11) return Bearing;
        return ((int)Math.Round(Math.Atan2(EyeX-x,EyeZ-z)*180/Math.PI)+360)%360;
    }

    internal float RainAt(float x,float z)
    {
        if (Rain<=0) return 0;
        if (Kind==8) {
            double d = x*FromX + z*FromZ + (StormAge-42.5)*6;
            double across = x*FromZ - z*FromX;
            // One moving shower, with a full-strength core and soft margins.
            return Rain * Ramp((1 - d*d/(420*420) - across*across/(780*780))*2);
        }
        if (!InCyclone) return Rain;
        x-=EyeX; z-=EyeZ;
        double r=Math.Sqrt(x*x+z*z);
        double band=Math.Cos(3*Math.Atan2(z,x) + .014*r - .14*StormAge);
        return Rain*Ramp((r-60)/90)*Ramp((940-r)/560)*(.78f+.22f*(float)band);
    }

    internal (float X,float Z,float Speed) WindAt(float x,float z)
    {
        if (!InCyclone) return (-FromX,-FromZ,Wind);
        x-=EyeX; z-=EyeZ;
        float r=(float)Math.Sqrt(x*x+z*z);
        // The tornado occupies the old calm eye. Keep a finite, unit
        // direction even exactly on axis for prop forces and shelter rays.
        if(r<.01f)return (-FromX,-FromZ,Wind);
        float strength=Ramp((CycloneReach-r)/635);
        float speed=.30f+Math.Max(0,Wind-.30f)*strength;
        // Tangential flow with a small inward component.
        return ((-.96f*z-.28f*x)/r,(.96f*x-.28f*z)/r,speed);
    }
    private static double EndForCalm(int kind) => kind==3 ? 235 : 145;
}

// The server and each listener can recover a strike independently after a
// clock correction. Do not use the visual flicker clock to drive machinery.
internal static class Lightning
{
    internal static bool Latest(Front f, out int index, out float age)
    {
        index = -1;
        age = -1f;
        if (!(f.Electric > 0f)) return false;
        if (f.Kind == 7)
        {
            // Miller's electrical superstorm discharges two seconds into
            // each four-second slot. The shared clock fixes all 30 contacts.
            if (!(f.StormAge >= 2d && f.StormAge < Front.SuperDuration)) return false;
            index = (int)Math.Floor((f.StormAge - 2d) / 4d);
            age = (float)(f.StormAge - 2d - 4d * index);
            return true;
        }
        if (f.Kind != 4 || !(f.StormAge >= 13d && f.StormAge < Front.RedDuration)) return false;
        int candidate = (int)((f.StormAge + 1.6d) / 13d) - 1;
        double elapsed = f.StormAge - At(candidate, f.StormSeed);
        if (elapsed < 0d && candidate > 0)
            elapsed = f.StormAge - At(--candidate, f.StormSeed);
        if (elapsed < 0d || (float)elapsed >= 9f) return false;
        index = candidate;
        age = (float)elapsed;
        return true;
    }

    private static double At(int n, int seed)
    {
        if (n == 0) return 13d;
        uint x = unchecked((uint)seed ^ ((uint)n * 0x9e3779b9u));
        x ^= x >> 16;
        x = unchecked(x * 0x85ebca6bu);
        x ^= x >> 13;
        return (n + 1) * 13d + (x % 3201) * .001d - 1.6d;
    }
}
