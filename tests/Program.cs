using System;
using System.Reflection;
using System.Xml.Linq;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Networking;
using KrakenMare;
using Assets.Scripts.GridSystem;
using Gas=Assets.Scripts.Atmospherics.Chemistry.GasType;
using Mode=Assets.Scripts.Atmospherics.AtmosphereHelper.AtmosphereMode;

static void Verify(bool ok,string message){
    if(!ok)throw new Exception(message);
}
PlanChecks.Check();
RescueLayoutChecks.Check();
CycloneFrameChecks.Check();
var performance=new FrameWindow();
var passes=new SurfaceCosts();
passes.Record(100,110,123,134,160,176);
passes.Record(200,202,203,203,210,211);
Verify(passes.Total==87 && passes.Setup==12 && passes.Sky==14 && passes.Snow==11 &&
    passes.Water==33 && passes.Effects==17,"multi-camera timing breakdown");
performance.Add(.010,.001,.0087,passes);
performance.Add(.009,.001,.0087,passes);
performance.Add(double.NaN,0,0,passes);
Verify(performance.Parts.Total==174 && performance.Parts.Water==66,"frame counts and partial windows");
performance.Clear();
Verify(performance.Parts.Total==0,"phase change clears timings");
foreach(int target in new[]{50,120}){
    int n=0;
    while(!performance.Add(1d/target,.0002,.0015))n++;
    Verify(n+1==performance.Count && Math.Abs(performance.Fps-target)<1e-6 &&
        Math.Abs(performance.P95Ms-1000d/target)<1e-6 && Math.Abs(performance.UpdateMs-.2)<1e-6 &&
        Math.Abs(performance.SurfaceMs-1.5)<1e-6,"Frame time reporting");
    performance.Clear();
}
while(!performance.Add(performance.Count%25==0 ? .052 : .008,0,0)){}
Verify(performance.P95Ms==8 && performance.WorstMs==52 && performance.AverageMs>9,"Frame percentiles");
AlienChecks.Check();
AlienVisuals.CheckSurfaces();
NetworkManager.NetworkRole=NetworkRole.Server;
MoleHelper.Initialize();
typeof(GameManager).GetField("_gameState",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,GameState.Running);
typeof(WorldSetting).GetProperty(nameof(WorldSetting.Current)).SetValue(null,new WorldSetting{Id="KrakenMare"});
double pressure=IdealGas.Pressure(new MoleQuantity(1507.24),new TemperatureKelvin(93.65),new VolumeLitres(8000)).ToDouble();
Console.WriteLine($"Baseline {pressure:F4} kPa");
Verify(Math.Abs(pressure-146.7)<.01,"Pressure");
// Verify the actual XML fill with Stationeers' ideal gas implementation.
var starts=XDocument.Load(System.IO.Path.Combine(AppContext.BaseDirectory,"KrakenStarts.xml"));
var tank=starts.Root.Elements("Spawn").Single(s=>(string)s.Attribute("Id")=="KrakenMareHydrogenFuelTank")
    .Element("DynamicThing");
var fuel=tank.Elements("Gas").ToDictionary(g=>(string)g.Attribute("Type"),g=>(float)g.Attribute("Moles"));
Verify((string)tank.Attribute("Id")=="DynamicGasTankAdvanced" && fuel.Count==2 &&
    (string)tank.Element("Color").Attribute("Id")=="Red" && fuel["Hydrogen"]==2*fuel["Oxygen"] &&
    tank.Elements("Gas").All(g=>(float)g.Attribute("Celsius")==20f),"Hydrogen fuel mix");
double fuelPressure=IdealGas.Pressure(new MoleQuantity(fuel.Values.Sum()),new TemperatureKelvin(293.15),new VolumeLitres(790)).ToDouble();
Verify(Math.Abs(fuelPressure-8000)<.01,"Hydrogen fuel pressure");
Console.WriteLine($"PASS Expedition H2/O2 fuel 2:1 at {fuelPressure:F4} kPa, 20 C in the 790 L insulated tank");
var reserveTank=starts.Root.Elements("Spawn").Single(s=>(string)s.Attribute("Id")=="KrakenMareStrandedOxygen")
    .Elements("DynamicThing").Single();
var oxygenFill=reserveTank.Elements("Gas").Single();
Verify((string)reserveTank.Attribute("Id")=="DynamicGasTankAdvanced" &&
    (string)reserveTank.Element("Color").Attribute("Id")=="White" &&
    (string)oxygenFill.Attribute("Type")=="Oxygen","Brutal portable Mk II oxygen tank");
double oxygenPressure=IdealGas.Pressure(new MoleQuantity((float)oxygenFill.Attribute("Moles")),
    new TemperatureKelvin((float)oxygenFill.Attribute("Celsius")+273.15),new VolumeLitres(790)).ToDouble();
Verify(Math.Abs(oxygenPressure-9000)<.01,"Brutal oxygen pressure");
Console.WriteLine($"PASS Stranded Mk II oxygen at {oxygenPressure:F4} kPa in the 790 L insulated tank");
var legacy=new GlobalGasMix(new VolumeLitres(40000000000d));
legacy.Set(new MoleQuantity(7110386962.890625),Gas.Nitrogen);
legacy.Set(new MoleQuantity(9.2578210658520416E-06),Gas.Methane);
legacy.Set(new MoleQuantity(425812911.98729539),Gas.LiquidMethane);
var heat=new MoleEnergy(425812911987.29492);
Verify(PolarAir.Upgrade(legacy,ref heat),"Upgrade did not recognize old reservoir");
Console.WriteLine($"Restored {legacy.Get(Gas.Methane).ToDouble()/5e6:F3} mol of gas per cell. Remaining latent offset {heat.ToDouble()} J.");
Verify(!PolarAir.Upgrade(legacy,ref heat),"Upgrade should only run once");
Verify(Math.Abs(heat.ToDouble())<1 && Math.Abs(legacy.Get(Gas.Methane).ToDouble()-425812911.9873047)<1 &&
       Math.Abs(legacy.Get(Gas.Hydrogen).ToDouble()/5e6-2.25935276)<.001,"Planetary balance");
Console.WriteLine($"Methane freezing point {Mole.FreezingTemperature(Gas.Methane).ToDouble():F4} K");
foreach(double k in new[]{83.75,84.15,86,89,91,93.15,293.15}){
    var room=new Atmosphere{Mode=Mode.World,Volume=new(8000),IsCachable=false};
    var T=new TemperatureKelvin(k);
    room.GasMixture.Nitrogen.AddAtTemperature(T,new MoleQuantity(1419.82008));
    room.GasMixture.Methane.AddAtTemperature(T,new MoleQuantity(85.15906));
    room.GasMixture.Hydrogen.AddAtTemperature(T,new MoleQuantity(2.25935276));
    room.GasMixture.Helium.AddAtTemperature(T,new MoleQuantity(.00150724));
    double surface=room.PressureGasses.ToDouble();
    // Free air stays gaseous, including in cold surface rooms. Check both
    // sides of the former 0.065 methane/nitrogen ratio threshold.
    var outside=room.GasMixture;
    for(int n=0;n<60;n++){
        var delta=PolarAir.Phase(ref outside,AtmosphereHelper.MatterState.All,
            room.PressureGasses,room.GetGasVolume(),room);
        outside.Add(delta);
        outside.EqualiseInternalEnergy();
    }
    Console.WriteLine($"Air at {k}K H2 gas {outside.Hydrogen.Quantity.ToDouble()} liquid {outside.LiquidHydrogen.Quantity.ToDouble()}"); Verify(outside.LiquidHydrogen.Quantity.ToDouble()<1e-7 && Math.Abs(outside.Hydrogen.Quantity.ToDouble()-2.25935276)<.0001,"Outdoor hydrogen phase");
    Verify(Math.Abs(outside.Methane.Quantity.ToDouble()-85.15906)<.0001,"Outdoor methane depletion");
    var enriched=outside;
    enriched.Methane.AddAtTemperature(T,new MoleQuantity(50));
    var changed=PolarAir.Phase(ref enriched,AtmosphereHelper.MatterState.All,
        room.PressureGasses,room.GetGasVolume(),room);
    enriched.Add(changed);
    Verify(enriched.LiquidMethane.Quantity.ToDouble()<1e-7 &&
        Math.Abs(enriched.Methane.Quantity.ToDouble()-135.15906)<.0001,"Enriched surface air");
    Verify(k>Mole.FreezingTemperature(Gas.Methane).ToDouble()+2,"Surface ice");
    if(k<100)Verify(MoleHelper.EvaporationPressure(Gas.Nitrogen,T).ToDouble()>surface,"Nitrogen condensing");
    // A real pipe retains native condensation through the same patch.
    var line=new Atmosphere{Mode=Mode.Network,Volume=new(8000),IsCachable=false};
    line.GasMixture=room.GasMixture;
    for(int n=0;n<100;n++){
        var delta=PolarAir.Phase(ref line.GasMixture,AtmosphereHelper.MatterState.All,
            line.PressureGasses,line.GetGasVolume(),line);
        line.GasMixture.Add(delta);
        line.GasMixture.EqualiseInternalEnergy();
    }
    var mix=line.GasMixture;
    var condensed=mix.LiquidMethane.Quantity.ToDouble();
    Console.WriteLine($"Pipe at {k} K, initial {surface:F2} kPa. CH4 liquid {condensed:F3} mol, gas {mix.Methane.Quantity.ToDouble():F3} mol.");
    Verify(Math.Abs(condensed+mix.Methane.Quantity.ToDouble()-85.15906)<.001,"Lost methane");
    Verify(k<100 ? condensed>75 : condensed<.001,"Wrong methane phase");
    Verify(mix.LiquidNitrogen.Quantity.ToDouble()<.0001,"Lost nitrogen");
    Verify(Math.Abs(Liquid.Head(10,surface)-surface-6.0943185)<.0001,"Hydrostatic head");
}
foreach(float start in new[]{-7f,0f,1f}){
    float v=start;
    for(int i=0;i<350;i++)v+=.02f*(-1.354293f+Math.Clamp(SlowSink.Vertical(v,-1.354293f),-18f,18f));
    Verify(v<-.21f&&v>-.23f,"Sink rate");
}
var sample=Liquid.Sample(.45);
Verify(Math.Abs(sample.Temperature.ToDouble()-92.50)<.001 && Math.Abs(sample.VolumeLiquids.ToDouble()-.45)<1e-6,"Intake purity");
foreach(int p in new[]{0,10,80,140,146,150,200}){
    var a=new Atmosphere{Mode=Mode.Network,Volume=new(20),IsCachable=false};
    var T=new TemperatureKelvin(93);
    a.GasMixture.Nitrogen.AddAtTemperature(T,IdealGas.Quantity(new PressurekPa(p),a.GetGasVolume(),T));
    double moved=0;
    for (int i=0;i<100;i++) moved+=Liquid.Feed(a,.45,1);
    Console.WriteLine($"Inlet {p} kPa -> {moved:F3} L / {a.PressureGassesAndLiquids.ToDouble():F3} kPa");
    Verify(moved<=19.600001 && Math.Abs(moved-a.GasMixture.VolumeLiquids.ToDouble())<1e-6,"Inlet accounting");
    Verify(p<147?moved>0:moved==0,"Pressure gate");
    Verify(a.PressureGassesAndLiquids.ToDouble()<=Math.Max(147.31,p+.01),"Exceeded head");
}
WeatherChecks.Check();


namespace KrakenMare { internal static class Titan { public const string World="KrakenMare"; public static bool IsWorld(string id)=>id==World||id=="KrakenMareDeep"; } }


