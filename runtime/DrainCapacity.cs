using System;

namespace KrakenMare;

internal static class DrainCapacity
{
    internal const double HeadspaceRoundingMargin = 0.01d;

    // For a pipe spill, use the incoming mixture's mean molar volume and multiplier.
    internal static double MolesToFill(double target, double liquidVolume, double liquidMoles, double oldMultiplier,
        double incomingMolarVolume, double incomingMultiplier)
    {
        double a = incomingMolarVolume * incomingMultiplier;
        if (!(target > 0d) || !(a > 0d))
            return 0d;
        if (liquidMoles <= 0d)
            return target / a;

        // Game world volume is base liquid volume times the mole-weighted liquid multiplier.
        // Solve (oldVolume + incomingVolume) * (oldWeightedMoles + newWeightedMoles) = target * totalMoles.
        double b = liquidVolume * incomingMultiplier + incomingMolarVolume * liquidMoles * oldMultiplier - target;
        double c = liquidMoles * (liquidVolume * oldMultiplier - target);
        if (!(c < 0d))
            return 0d;
        double discriminant = Math.Sqrt(b * b - 4d * a * c);
        double result = b >= 0d ? -2d * c / (b + discriminant) : (discriminant - b) / (2d * a);
        return double.IsFinite(result) ? result : 0d;
    }
}
