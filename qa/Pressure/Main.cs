using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Motherboards;
using Mode = Assets.Scripts.Atmospherics.AtmosphereHelper.AtmosphereMode;
using Gas = Assets.Scripts.Atmospherics.Chemistry.GasType;
namespace KrakenMare;
internal static class Program {
    static int count;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name); count++;}
    static void Near(double a,double b,string note)=>Check(Math.Abs(a-b)<1e-5,note+": "+a+" != "+b);
    static object[] Call(string name,params object[] args){
        typeof(OceanSensors).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,args);
        return args;
    }
    static void Main(){
        GameManager.MainThreadId=Environment.CurrentManagedThreadId;
        NetworkManager.NetworkRole=NetworkRole.Server;
        MoleHelper.Initialize();
        var q=new MoleQuantity(320d);
        var origin = new Atmosphere { Mode=Mode.World, Volume=new VolumeLitres(8000d), IsCachable=true,
            GasMixture = new GasMixture(new Mole(Gas.Nitrogen,q,IdealGas.Energy(new TemperatureKelvin(94d),Mole.SpecificHeat(Gas.Nitrogen),q))) };
        var tablet=new AtmosAnalyser();
        Atmosphere Scan()=> (Atmosphere)Call("Tablet",tablet,origin)[1];
        var s=Scan();
        Check(s!=origin && s.Mode==Mode.Global && !s.WillSave,"private sample");
        Check(Scan()==s,"reused");
        Near(s.PressureGassesAndLiquids.ToDouble(),146.7d+9.28d*.60943185d,"9.28m CH4");
        Near(s.TotalVolumeLiquids.ToDouble(),8000,"litres");
        Near(s.Temperature.ToDouble(),92.5,"temperature");
        Near(s.TotalMoles.ToDouble(),8000/Mole.MolarVolume(Gas.LiquidMethane).ToDouble(),"moles");
        Near(AtmosphereHelper.GasRatio(LogicType.RatioLiquidMethane,s),1,"CH4(l)");
        Near(AtmosphereHelper.GasRatio(LogicType.RatioMethane,s),0,"no methane gas");
        Near(AtmosphereHelper.GasRatio(LogicType.RatioNitrogen,s),0,"no N2");
        Near(origin.GasMixture.Nitrogen.Quantity.ToDouble(),320,"unchanged atmosphere");
        NetworkManager.NetworkRole=NetworkRole.Client;
        origin.Mode=Mode.Global; origin.Volume=new VolumeLitres(6400d);
        tablet.RootParentHuman.CenterPosition.y=14.28f;
        s=Scan();
        Near(s.PressureGassesAndLiquids.ToDouble(),146.7+5*.60943185,"client pressure");
        Near(s.TotalVolumeLiquids.ToDouble(),6400,"client volume");
        Near(s.Temperature.ToDouble(),92.5,"client temperature");
        origin.Mode=Mode.Thing; Check(Scan()==origin,"suit");
        origin.Mode=Mode.Network; Check(Scan()==origin,"pipe");
        origin.Mode=Mode.World; CursorManager.CursorThing=new Thermal(); Check(Scan()==origin,"thermal target"); CursorManager.CursorThing=null;
        Titan.Active=false; Check(Scan()==origin,"other planet"); Titan.Active=true;
        tablet.RootParentHuman.CenterPosition.y=20; Check(Scan()==origin,"head above");
        tablet.RootParentHuman.CenterPosition=new (1364,12,-1620); Check(Scan()==origin,"isolated");
        var sensor=new GasSensor { WorldAtmosphere=origin };
        Call("Sensor",sensor);
        var reading=sensor.WorldAtmosphere;
        Check(reading!=s && reading!=origin,"independent sensor");
        Near(sensor.AirPressure.ToDouble(),146.7+10*.60943185,"sensor pressure");
        NetworkManager.NetworkRole=NetworkRole.Server;
        GameManager.MainThreadId=0;
        try{
            sensor.WorldAtmosphere=origin; sensor.CenterPosition.y=5;
            Call("Sensor",sensor);
            var p=(PressurekPa)Call("LogicPressure",sensor,sensor.AirPressure)[1];
            Near(p.ToDouble(),146.7+15*.60943185,"worker pressure");
            Near(AtmosphereHelper.GasRatio(LogicType.RatioLiquidMethane,sensor.WorldAtmosphere),1,"worker liquid");
            Console.WriteLine($"15 m pressure {p.ToDouble():F5} kPa; {sensor.WorldAtmosphere.Temperature.ToDouble()} K; {sensor.WorldAtmosphere.TotalVolumeLiquids.ToDouble()} L");
        }finally{GameManager.MainThreadId=Environment.CurrentManagedThreadId;}
        Console.WriteLine($"{count} checks passed.");
    }
}
