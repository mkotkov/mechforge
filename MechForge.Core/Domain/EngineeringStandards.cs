namespace MechForge.Core.Domain;

public sealed record KeywayStandardEntry(
    double MinDiameterMm,
    double MaxDiameterMm,
    double WidthMm,
    double HeightMm,
    double ShaftDepthMm)
{
    public bool MatchesDiameter(double diameterMm)
        => diameterMm > MinDiameterMm && diameterMm <= MaxDiameterMm;
}

/// <summary>
/// Built-in engineering reference tables (standard diameters Ra40/GOST 6636 and DIN 6885 parallel keyways).
/// </summary>
public static class EngineeringStandards
{
    public static IReadOnlyList<double> StandardDiametersMm { get; } =
    [
        10, 11, 12, 14, 15, 16, 17, 18, 19, 20,
        22, 24, 25, 26, 28, 30, 32, 34, 35, 36,
        38, 40, 42, 45, 48, 50, 52, 55, 56, 60,
        63, 65, 70, 75, 80, 85, 90, 95, 100, 110, 120
    ];

    public static IReadOnlyList<KeywayStandardEntry> KeywayTable { get; } =
    [
        new(10, 12, 4, 4, 2.5),
        new(12, 17, 5, 5, 3.0),
        new(17, 22, 6, 6, 3.5),
        new(22, 30, 8, 7, 4.0),
        new(30, 38, 10, 8, 5.0),
        new(38, 44, 12, 8, 5.0),
        new(44, 50, 14, 9, 5.5),
        new(50, 58, 16, 10, 6.0),
        new(58, 65, 18, 11, 7.0),
        new(65, 75, 20, 12, 7.5),
        new(75, 85, 22, 14, 9.0),
        new(85, 95, 25, 14, 9.0),
        new(95, 110, 28, 16, 10.0)
    ];

    public static bool IsStandardDiameter(double diameterMm, double tolerance = 1e-3)
        => StandardDiametersMm.Any(std => Math.Abs(std - diameterMm) <= tolerance);

    public static double? GetNearestLargerStandardDiameter(double minDiameterMm, bool multipleOfFiveOnly = false)
    {
        return StandardDiametersMm
            .Where(d => d >= minDiameterMm && (!multipleOfFiveOnly || Math.Abs(d % 5.0) < 1e-6))
            .Cast<double?>()
            .FirstOrDefault();
    }

    public static KeywayStandardEntry? FindKeywayForDiameter(double diameterMm)
        => KeywayTable.FirstOrDefault(k => k.MatchesDiameter(diameterMm));

    internal static double? RoundUpToStandardDiameter(double minRequiredD)
    {
        return GetNearestLargerStandardDiameter(minRequiredD);
    }
}
