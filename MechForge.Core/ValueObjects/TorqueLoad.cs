using MechForge.Core.Properties;

namespace MechForge.Core.ValueObjects;

/// <summary>
/// Immutable torsional load value object in Newton-meters.
/// </summary>
public readonly record struct TorqueLoad
{
    public double NewtonMeters { get; }

    public TorqueLoad(double newtonMeters)
    {
        if (double.IsNaN(newtonMeters) || double.IsInfinity(newtonMeters) || newtonMeters < 0)
            throw new ArgumentOutOfRangeException(nameof(newtonMeters), Resources.Err_TorqueNonNegative);

        NewtonMeters = Math.Round(newtonMeters, 4);
    }

    public static TorqueLoad Zero => new(0);
    public static TorqueLoad FromNewtonMeters(double nm) => new(nm);

    public double CalculateMinimumShaftDiameterMm(double allowableShearStressMpa)
    {
        if (allowableShearStressMpa <= 0)
            throw new ArgumentOutOfRangeException(nameof(allowableShearStressMpa), Resources.Err_AllowableStressPositive);

        if (NewtonMeters <= 0)
            return 0;

        double tNmm = NewtonMeters * 1000.0;
        double d3 = (16.0 * tNmm) / (Math.PI * allowableShearStressMpa);
        return Math.Cbrt(d3);
    }

    public double CalculateMinDiameterMm(double allowableShearStressMpa)
    => CalculateMinimumShaftDiameterMm(allowableShearStressMpa);

    public override string ToString() => string.Format(Resources.Fmt_NewtonMeters, NewtonMeters);
}
