using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;

namespace KrakenMare;

internal static class Liquid
{
    private const Chemistry.GasType Fuel=Chemistry.GasType.LiquidMethane;
    internal static GasMixture Sample(double litres){
        var q=new MoleQuantity(litres/Mole.MolarVolume(Fuel).ToDouble());
        var mix=GasMixtureHelper.Create();
        mix.Add(new Mole(Fuel,q,IdealGas.Energy(new TemperatureKelvin(92.5d),Mole.SpecificHeat(Fuel),q)));
        return mix;
    }
    // 450 kg/m³ liquid CH4 under Titan gravity. Result and pipe limits in kPa.
    internal static double Head(double depth,double surface) =>
        surface + .450 * 1.354293 * Math.Max(0,depth);
    internal static double Feed(Atmosphere pipe,double litres,double depth,double surface=146.7){
        if(pipe==null||pipe.Mode!=AtmosphereHelper.AtmosphereMode.Network||pipe.BeingDestroyed||
           pipe.IsAwaitingEvent||!pipe.GasMixture.IsValid||!AtmosphereHelper.CanWriteAccess)return 0;
        // rho*g*h for a 450 kg/m3 sea. Leave at least 2% vapour space.
        double limit=Math.Min(Head(depth,surface), Chemistry.Limits.MAXPressureLiquidPipe.ToDouble()*.5);
        if(!(pipe.PressureGassesAndLiquids.ToDouble()<limit))return 0;
        var mix=pipe.GasMixture;
        double space=pipe.GetGasVolume().ToDouble();
        double reserve=Math.Max(pipe.Volume.ToDouble()*.02,Atmosphere.GetMinimumGasVolume(pipe.Mode).ToDouble()+.01);
        double amount=Math.Min(litres,space-reserve);
        if(!(amount>0)||!double.IsFinite(amount))return 0;
        var gas=mix.GetTotalMolesGasses;
        if(gas.ToDouble()>0){
            double highT=Math.Max(92.5,mix.Temperature.ToDouble());
            double minVolume=IdealGas.Pressure(gas,new TemperatureKelvin(highT),new VolumeLitres(1)).ToDouble()/limit;
            amount=Math.Min(amount,space-minVolume);
        }
        if(!(amount>1e-8))return 0;
        var fuel=Sample(amount);
        if(!fuel.IsValid)return 0;
        pipe.Add(fuel);
        return amount;
    }
}
