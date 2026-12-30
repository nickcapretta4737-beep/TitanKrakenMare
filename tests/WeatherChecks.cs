using System;
using KrakenMare;

internal static class WeatherChecks
{
    // Keep the expected sequence and timings independent of Front.EventFor and Front.Duration.
    private static readonly int[] Order = {4,5,8,7,6,10,4,1,3,7,11,8,4,5,2,7,6,8,4,10,3,7,8,9};
    private static readonly int[] Lengths = {0,265,260,365,228,310,295,120,85,390,330,500};
    private static readonly string[] Names = {"","Methane monsoon","Inversion","Double squall",
        "Red lightning","Methane snow","Organic dust wall","Electrical superstorm","Convective shower",
        "Methane megastorm","Equinox windstorm","Polar cyclone"};
    private static readonly int[] Seeds = {0,14,-309,int.MaxValue,int.MinValue,29371};

    private static void Check(bool ok, string reason, Front f = default)
    {
        if (!ok) throw new Exception($"{reason} at {f.Seconds:F4}s, kind {f.Kind}, " +
            $"mode {f.Mode}, age {f.StormAge:F4}s, storm seed {f.StormSeed}");
    }

    private static bool Near(double a, double b) => Math.Abs(a-b)<.00001;
    private static bool Unit(float value) => value is >= 0 and <= 1;

    internal static void Check()
    {
        Categories();
        Check(Front.Warning==300 && Front.HorizonLead==320 && Front.Cycle==1200 &&
              Front.CycloneHours==10,"Forecast constants changed");
        Check(Front.TurbineBoost(2.5f)==0 && Front.TurbineBoost(2.501f)>0 &&
            Front.TurbineBoost(9.5f)==1,"Turbine storm threshold");
        int samples=0, events=0, supers=0, discharges=0, cyclones=0;
        foreach (int seed in Seeds)
        {
            int[] starts=new int[12], restores=new int[12];
            int warnings=0, warningSeconds=0, active=0, eyes=0, overlap=0, bolts=0;
            int mode=0, kind=0, start=0;
            bool dust=false, drifts=false, melts=false, snow=false, gale=false;
            for (int i=0; i<90000; i++)
            {
                var f=new Front(i,seed);
                int slot=f.Mode==2 && mode==2 ? active-1 : active;
                Check(f.Category==Front.CategoryFor(slot,seed) && f.Kind==Order[slot%Order.Length],
                    "Category during weather transition",f);
                // Compare to the original turbine curve independently. Neither
                // native snow nor the forecast's next kind can enable repairs.
                float wind=f.WindAt(0,0).Speed;
                Check(Front.TurbineBoost(wind)==Math.Max(0f,wind-2.5f)/7f &&
                    f.CanRestoreAt(0,0)==(f.Mode==2 && wind>2.5f) &&
                    (f.InfillRate>0)==(f.Mode==2 && f.Wind>2.5f) &&
                    f.InfillRate is >=0 and <=12.5,"Terrain and turbine curve disagree",f);
                if(f.InfillRate>0)restores[f.Kind]++;
                Check(Near(new Front(i,seed,false,20).SeaLevel-f.SeaLevel,20),"Datum mismatch",f);
                Check(f.Kind is >=1 and <=11 && f.Name==Names[f.Kind] && f.Mode is >=0 and <=2 &&
                    f.Wind is >=0 and <25 && f.SeaLevel is >=19.549f and <=20.901f,"Weather bounds",f);
                Check(Unit(f.Rain) && Unit(f.Snow) && Unit(f.Dust) && Unit(f.Haze) && Unit(f.SnowCover) &&
                    Unit(f.Cold) && Unit(f.Electric) && Unit(f.Flood) && Unit(f.Sediment) && Unit(f.Downburst) &&
                    f.Until>=0 && f.Remaining>=0 && f.Bearing is >=0 and <360,"Forecast range",f);
                Check(f.Electric==0 || (f.Mode==2 && f.Kind is 4 or 7),"Electrical weather",f);
                Check(f.Snow*f.Rain==0 && f.Snow*f.Dust==0,"Snow mixed with rain or dust",f);
                // The monsoon and megastorm have a short crossfade between their dry
                // outflow and the rain. Both ramps are nonzero only inside this interval.
                bool blend=f.Mode==2 && f.Kind is 1 or 9 && f.StormAge is >48 and <62;
                Check((f.Dust>0 && f.Rain>0)==blend,"Rain and dust transition",f);
                if (blend) overlap++;
                dust|=f.Dust>.9;
                snow|=f.Snow>.9;
                drifts|=f.SnowCover>.99 && f.Snow==0;
                melts|=drifts && f.SnowCover<.001;
                gale|=f.Wind>23;

                if (f.Mode==1 && mode!=1)
                {
                    kind=Order[warnings%Order.Length];
                    start=i+300;
                    Check(mode==0 && f.Kind==kind && f.Until==300,"Warning start or event order",f);
                    warnings++;
                }
                if (f.Mode==1)
                {
                    warningSeconds++;
                    Check(f.Kind==kind && f.Until==start-i && f.Remaining==0 && f.Until>0,"Warning countdown",f);
                }
                if (f.Mode==2 && mode!=2)
                {
                    Check(mode==1 && i==start && f.Kind==kind && f.Remaining==Lengths[kind],
                        "Missing warning or incorrect event duration",f);
                    starts[kind]++;
                    active++;
                    CheckPeak(seed,f);
                }
                if (f.Mode==2)
                {
                    Check(f.Kind==kind && f.StormAge==i-start && f.Until==0 &&
                        f.Remaining==Lengths[kind]-(i-start),"Active countdown",f);
                    if (kind==7)
                    {
                        Check(f.Cold>0 && f.Rain==0 && f.Dust==0,"Superstorm precipitation",f);
                        if (Lightning.Latest(f,out _,out float age) && age==0) bolts++;
                    }
                    if (kind==4) Check(f.Cold==0 && f.Snow==0,"Regular lightning changed",f);
                    if (kind==3 && f.StormAge is >=118 and <=168)
                    {
                        Check(f.Wind==0 && f.Rain==0,"Double squall calm interval",f);
                        eyes++;
                    }
                }
                else
                {
                    if (mode==2) Check(i==start+Lengths[kind],"Unexpected storm end",f);
                    Check(f.Remaining==0 && (f.Mode==1 || f.Until>300),"Weather outside active period",f);
                }
                mode=f.Mode;
                samples++;
            }
            Check(warnings==75 && active==75 && warningSeconds==75*300,"Incomplete five-minute warnings");
            Check(starts[4]==13 && starts[7]==12 && bolts==starts[7]*30,"Alternating electrical fronts");
            Check(eyes==51*starts[3] && overlap==13*(starts[1]+starts[9]),"Incomplete transition coverage");
            Check(snow && dust && drifts && melts && gale,"Snow, drift, melt, dust or gale missing");
            for (int i=1; i<=11; i++){
                Check(starts[i]>0,"Missing "+Names[i]);
                Check((restores[i]>0)==(i!=2),"Unexpected terrain restoration for "+Names[i]);
            }
            events+=active;
            supers+=starts[7];
            discharges+=bolts;
            foreach (int day in new[]{-1,0,600,1200,1235,1310,1311,1446,1447,2400,3600,86400})
                cyclones+=CheckDays(seed,day);
        }
        Console.WriteLine($"Passed {samples:N0} clock samples, all 11 weather types, {events} five-minute warnings, " +
            $"{supers} superstorms, {discharges:N0} superstorm discharges and {cyclones} ten-game-hour cyclone checks.");
    }

    private static void Categories()
    {
        int rare=0;
        foreach(int seed in Seeds)
        {
            int prior=-48;
            for(int block=0;block<1000;block++){
                int count=0;
                for(int i=block*48;i<(block+1)*48;i++){
                    int rank=Front.CategoryFor(i,seed);
                    Check(rank>=1 && rank<=5,"Category out of range");
                    if(rank!=5)continue;
                    Check(i>=8 && i-prior>=16 && Order[i%24] is 1 or 3 or 5 or 6 or 9,
                        "Category 5 spacing or incompatible hazard");
                    prior=i;
                    count++;
                }
                Check(count==1,"Category 5 occurrence rate");
                rare+=count;
            }
        }
        float[] peaks={0,1,1.5f,2,3,5};
        foreach(float rating in new[]{1000f,20000f})
        for(int k=1;k<=5;k++){
            float Power(float speed,int rank)=>Front.TurbineOutput(speed,rating*.1f,rating,rank);
            Check(Power(0,k)==0 && Power(.41f,k)==Power(.41f,0) &&
                Power(2.5f,k)==Power(2.5f,0),"No extra output in calm air");
            Check(Power(9.5f,k)==rating*peaks[k] && Power(24,k)==rating*peaks[k],"Rated peak");
            for(float speed=2.75f;speed<=25;speed+=.25f)
                Check(k==1 || Power(speed,k)>Power(speed,k-1),"Higher category must yield more wind power");
        }
        Console.WriteLine($"PASS {rare} Category 5s in {rare*48} fronts, guarded spacing and both turbine curves.");
    }

    private static void CheckPeak(int seed,Front start)
    {
        Front At(double age,bool nativeSnow=false) => new(start.Seconds+age,seed,nativeSnow);
        var peak=At(42.5);
        var native=At(42.5,true);
        Check(!At(-25,true).CanRestoreAt(0,0) && At(Lengths[start.Kind]).InfillRate==0 &&
              native.InfillRate==peak.InfillRate,"Terrain outside windy weather",peak);
        Check(LooseWear.Fraction(At(-25),0,0)==0 && LooseWear.Fraction(At(Lengths[start.Kind]),0,0)==0,
            "Wear outside active weather",start);
        Check(LooseWear.Fraction(At(-25,true),0,0)>0,"Forced snowfall wear",start);
        float wear=LooseWear.Fraction(peak,0,0);
        Check(start.InCyclone ? wear==0 : wear>0 && wear<.03f,"Local storm wear at origin",peak);
        Check(native.Snow==1 && native.SnowCover==1 && native.Rain==0 && native.Flood==0 &&
            native.Kind==start.Kind && native.StormSeed==peak.StormSeed,"Native snow override",native);
        switch (start.Kind)
        {
            case 1:
            case 9:
                Check(At(20).Dust==1 && At(48).Rain==0 && At(48.125).Rain>0 && At(61.875).Dust>0 &&
                    At(62).Dust==0 && At(72).Rain==1,"Dry front and rain ramps",start);
                Check(At(150).Flood==(start.Kind==9 ? 1 : 0) && At(150,true).Flood==0,
                    "Megastorm flooding",start);
                if (start.Kind==9)
                    Check(At(391).Flood>0 && At(535).Flood==0,"Post-storm runoff",start);
                break;
            case 2:
                Check(peak.Rain==0 && peak.Wind==0 && peak.Haze>=.7f,"Inversion",peak);
                break;
            case 3:
                Check(peak.InfillRate>0 && At(145).InfillRate==0 && At(210).InfillRate>0,
                    "Both squall bands should restore, with no fill during the lull",peak);
                Check(peak.Rain==1 && At(210).Rain==1 && At(210).Wind>15,"Missing squall band",peak);
                Check(LooseWear.Fraction(At(145),0,0)==0 && LooseWear.Fraction(At(210),0,0)>wear,
                    "Quiet eye or stronger second squall",peak);
                break;
            case 4:
                Check(!Lightning.Latest(At(12.99),out _,out _) &&
                    Lightning.Latest(At(13),out int first,out float age) && first==0 && age==0 &&
                    !Lightning.Latest(At(228),out _,out _),"Red lightning boundaries",start);
                break;
            case 5:
                Check(At(130).Snow==1 && At(130).SnowCover==1 && At(315).Snow==0 && At(315).SnowCover==1,
                    "Snow accumulation",start);
                break;
            case 6:
                Check(peak.Dust==1 && peak.Sediment==0 && peak.Rain==0,"Organic dust wall",peak);
                break;
            case 7:
                Check(At(-40).Cold==0 && start.Cold>0 && At(15).Cold==1 &&
                    At(105).Cold==1 && At(120).Cold>0 && At(165).Cold==0,"Cold front and recovery",start);
                var blizzard=At(90);
                Check(blizzard.Snow==1 && blizzard.SnowCover==1 && blizzard.Wind>16 &&
                    At(125).SnowCover==1,"Superstorm snow, drift or wind",blizzard);
                Check(!Lightning.Latest(At(1.99),out _,out _) &&
                    !Lightning.Latest(At(120),out _,out _),"Superstorm boundaries",start);
                for (int j=0; j<30; j++)
                {
                    var strike=At(2+j*4);
                    Check(Lightning.Latest(strike,out int index,out float elapsed) && index==j && elapsed==0,
                        "Four-second discharge schedule",strike);
                    Check(Lightning.Latest(At(3.75+j*4),out int saved,out float delay) && saved==j && delay==1.75f,
                        "Resume after a discharge",strike);
                }
                break;
            case 8:
                Check(Near(peak.RainAt(0,0),.76) && peak.RainAt(1000,1000)==0 && peak.Wind<4,
                    "Shower locality",peak);
                Check(LooseWear.Fraction(peak,1000,1000)==0,"Shower damage outside rain path",peak);
                break;
            case 10:
                Check(Near(wear,LooseWear.Period/330d),"Equinox damage rate",peak);
                bool downburst=false;
                for (int second=0; second<330; second++)
                {
                    var gust=At(second);
                    Check(gust.Wind<=10 && gust.Rain==0,"Equinox wind limit",gust);
                    if(gust.Wind>2.5f)Check(Near(gust.InfillRate,gust.Wind*1.25d*gust.Sediment),
                        "Equinox deposit rate changed",gust);
                    downburst|=gust.Sediment>.95f && gust.Downburst>.95f && gust.Dust>.7f;
                }
                Check(downburst,"Equinox downburst missing",start);
                break;
            case 11:
                Check(start.InCyclone && peak.Wind==20 && peak.Rain==1,"Cyclone envelope",peak);
                Check(Near(LooseWear.Fraction(peak,peak.EyeX+80,peak.EyeZ),.01) &&
                    LooseWear.Fraction(peak,peak.EyeX+900,peak.EyeZ)==0,"Local cyclone wear",peak);
                break;
        }
    }

    private static int CheckDays(int seed,int day)
    {
        // The default-day probe recovers the seed jitter for this slot.
        // On long days keep room for the longer cyclone and three full
        // days between the all-clear and the next approach of each kind.
        double dayLength=day>0 ? day : 1200;
        double length=dayLength*10d/24d;
        double spacing=Math.Max(1200,Math.Ceiling((3*dayLength+160+390+320)/4));
        double extra=Math.Max(0,length+700-spacing);
        Front At(double seconds) => new(seconds,seed,false,20,day);
        int passages=0;
        double previousEnd=0;
        double[] lastEnd=new double[Lengths.Length];
        for (int i=0; i<2*Order.Length; i++)
        {
            int kind=Order[i%Order.Length];
            double probe=i*1200d+330;
            double start=probe+new Front(probe,seed).Until+i*(spacing-1200)+passages*extra;
            double duration=kind==11 ? length : Lengths[kind];
            double end=start+duration;
            var early=At(start-300.125);
            var warning=At(start-299.875);
            var active=At(start+.125);
            var tail=At(end-.125);
            var after=At(end+.125);
            if(lastEnd[kind]>0)
            {
                // Keep history across both sequences, including the shortest
                // return (a shower crossing the end of the 24-slot cycle).
                double arrival=active.Seconds-active.StormAge;
                Check(arrival-320-lastEnd[kind]>=3*dayLength,
                    "Storm repeated within three days at day length "+day,active);
            }
            lastEnd[kind]=active.Seconds+active.Remaining;
            Check(previousEnd<start-300 && early.Kind==kind && early.Mode==0 && Near(early.Until,300.125) &&
                warning.Mode==1 && warning.Kind==kind && Near(warning.Until,299.875) &&
                At(start-.125).Mode==1,"Warning displaced by day length "+day,warning);
            Check(active.Kind==kind && active.Mode==2 && Near(active.Remaining,duration-.125) &&
                tail.Kind==kind && tail.Mode==2 && Near(tail.Remaining,.125) &&
                after.Mode==0 && after.Kind==Order[(i+1)%Order.Length],"Duration at day length "+day,active);
            previousEnd=end;
            if (kind!=11) continue;
            passages++;
            var eye=At(start+length*.5);
            float x=eye.EyeX, z=eye.EyeZ;
            var ring=eye.WindAt(x+175,z);
            var axis=eye.WindAt(x,z);
            Check(eye.InCyclone && Near(eye.CycloneDuration,length) && Near(eye.Remaining,length*.5) &&
                Near(axis.Speed,20) && Near(axis.X*axis.X+axis.Z*axis.Z,1) && Near(eye.WindAt(x+900,z).Speed,.3) &&
                Near(ring.Speed,20) && Near(ring.X,-.28) && Near(ring.Z,.96) &&
                eye.RainAt(x,z)==0 && eye.RainAt(x+175,z)>.55f && eye.RainAt(x+950,z)==0,
                "Tornado centre, rain bands or wind field",eye);
            float above=eye.SeaLevel+1f;
            Check(eye.FunnelAt(x,above,z,out _)==1f && eye.FunnelAt(x+65,above,z,out _)>.95f &&
                eye.FunnelAt(x+110,above,z,out _)==0f && eye.FunnelAt(x,eye.SeaLevel,z,out _)==0f &&
                eye.FunnelAt(x,eye.SeaLevel+Front.FunnelHeight,z,out _)==0f &&
                warning.FunnelAt(warning.EyeX,above,warning.EyeZ,out _)==0f,
                "Funnel footprint, immersion or preview",eye);
            Check(eye.FunnelAt(x+110,above,z,out _,out var draw)==0 && draw>.6f &&
                eye.FunnelAt(x+165,above,z,out _,out var distant)==0 && distant==0 &&
                eye.FunnelAt(x,eye.SeaLevel,z,out _,out var submerged)==0 && submerged==0 &&
                warning.FunnelAt(warning.EyeX,above,warning.EyeZ,out _,out var preview)==0 && preview==0,
                "Inflow reaches the spray but stops outside the storm and underwater",eye);
            var bend=eye.FunnelOffset(.6f,(float)eye.StormAge);
            var projected=eye.EyeAt(eye.StormAge+.05);
            var later=At(eye.Seconds+.05);
            Check(eye.FunnelAt(x+bend.X+105f,eye.SeaLevel+.6f*Front.FunnelHeight,z+bend.Z,out var radial)>.95f &&
                Math.Abs(radial.X-105f)<.001f && Math.Abs(radial.Z)<.001f &&
                Math.Abs(projected.X-later.EyeX)<.001f && Math.Abs(projected.Z-later.EyeZ)<.001f,
                "Funnel shape and shared track",eye);
            double Along(Front f) => f.EyeX*f.FromX + f.EyeZ*f.FromZ;
            // Probe a cut at the midpoint using the survey retry interval.
            // Initially downwind and calm, later reachable, then behind the storm.
            var approaching=At(start+12);
            var leaving=At(end-20);
            Check(!approaching.CanRestoreAt(x,z) && approaching.WindMayArrive(x,z) &&
                !leaving.CanRestoreAt(x,z) && !leaving.WindMayArrive(x,z) &&
                !eye.WindMayArrive(x+1200*eye.FromZ,z-1200*eye.FromX),
                "Cyclone terrain track or retry direction",eye);
            bool reached=false;
            for(double t=12;t<length;t+=approaching.InfillRevisit)
                if(At(start+t).CanRestoreAt(x,z)){reached=true;break;}
            Check(reached && approaching.InfillRevisit is >0 and <=45,
                "Cyclone passed between terrain surveys",eye);
            Check(Along(active)>2270 && Math.Abs(Along(eye))<.001 && Along(tail)<-2270,
                "Cyclone did not cross the map",eye);
        }
        return passages;
    }
}
