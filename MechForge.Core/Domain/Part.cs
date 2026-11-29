using MechForge.Core.Properties;
using System.Text.Json.Serialization;

namespace MechForge.Core.Domain;

/// <summary>
/// Base domain class for BOM components (stepped shafts and standard/purchased parts).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$partType")]
[JsonDerivedType(typeof(ShaftPart), "shaft")]
[JsonDerivedType(typeof(StandardPart), "standard")]
public abstract class Part
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = Resources.DefaultPartName;
    public string PartNumber { get; set; } = Resources.DefaultPartNumber;
    public int Quantity { get; set; } = 1;
    public abstract PartKind Kind { get; }
    public virtual double UnitMassKg { get; set; }
    public double TotalMassKg => Math.Round(UnitMassKg * Math.Max(1, Quantity), 4);
}

public sealed class StandardPart : Part
{
    public PartKind ComponentKind { get; set; } = PartKind.Standard;
    public double ConfiguredMassKg { get; set; } = 0.5;
    public double? MatingBoreDiameterMm { get; set; }
    public double? MatingWidthMm { get; set; }

    public override PartKind Kind => ComponentKind;
    public override double UnitMassKg => ConfiguredMassKg;

    public string Description { get; set; }
}
