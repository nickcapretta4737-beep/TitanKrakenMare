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
}
