using System.Text.Json.Serialization;
using MechForge.Core.Analysis;
using MechForge.Core.Properties;

namespace MechForge.Core.Domain.Features;

/// <summary>
/// Polymorphic base class for constructive shaft features (keyways, chamfers, fillets).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$featureType")]
[JsonDerivedType(typeof(KeywayFeature), "keyway")]
[JsonDerivedType(typeof(ChamferFeature), "chamfer")]
[JsonDerivedType(typeof(FilletFeature), "fillet")]
public abstract class ShaftFeatureBase
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StepId { get; set; }
    public abstract string FeatureKind { get; }
    public abstract string Summary { get; }
    public string SwFeatureName { get; set; }

    public abstract IReadOnlyList<ValidationIssue> Validate(
        ShaftStep parentStep,
        int stepIndex,
        int totalSteps,
        IReadOnlyList<ShaftStep> allSteps);

    public abstract string DescribeCadOperation(ShaftStep parentStep, double stepStartXMm);
}
