using MechForge.Core.Properties;

namespace MechForge.Core.ValueObjects;

/// <summary>
/// Immutable positive linear dimension value object in millimeters.
/// </summary>
public readonly record struct PositiveDimension
{
    public double Millimeters { get; }

    public PositiveDimension(double millimeters)
    {
        if (double.IsNaN(millimeters) || double.IsInfinity(millimeters) || millimeters <= 0)
            throw new ArgumentOutOfRangeException(nameof(millimeters), Resources.Err_DimensionPositive);

        Millimeters = Math.Round(millimeters, 4);
    }

    public override string ToString() => string.Format(Resources.Fmt_Millimeters, Millimeters);
    public static implicit operator double(PositiveDimension d) => d.Millimeters;
}
