using MechForge.Core.Properties;

namespace MechForge.Core.Domain;

/// <summary>
/// Engineering steel grade specification with allowable shear stress, yield strength, and density.
/// </summary>
public sealed class MaterialSpec
{
    public string Code { get; set; } = Resources.MatCode_Steel45;
    public string DisplayName { get; set; } = Resources.MatName_Steel45;
    public double AllowableShearStressMpa { get; set; } = 25.0;
    public double YieldStrengthMpa { get; set; } = 355.0;
    public double DensityKgPerM3 { get; set; } = 7850.0;

    public MaterialSpec() { }

    public MaterialSpec(string code, string displayName, double allowableShearStressMpa, double yieldStrengthMpa, double densityKgPerM3)
    {
        Code = code;
        DisplayName = displayName;
        AllowableShearStressMpa = allowableShearStressMpa;
        YieldStrengthMpa = yieldStrengthMpa;
        DensityKgPerM3 = densityKgPerM3;
    }

    public static MaterialSpec Steel45 => new(
        Resources.MatCode_Steel45,
        Resources.MatName_Steel45,
        25.0,
        355.0,
        7850.0);

    public static MaterialSpec Steel40X => new(
        Resources.MatCode_Steel40X,
        Resources.MatName_Steel40X,
        35.0,
        785.0,
        7820.0);

    public static MaterialSpec Steel20X => new(
        Resources.MatCode_Steel20X,
        Resources.MatName_Steel20X,
        28.0,
        635.0,
        7840.0);

    public static IReadOnlyList<MaterialSpec> BuiltInMaterials => [Steel45, Steel40X, Steel20X];

    public override string ToString() =>
        string.Format(Resources.MatFmt_Display, DisplayName, AllowableShearStressMpa);
}
