using MechForge.Core.Analysis;
using MechForge.Core.Properties;

namespace MechForge.Core.Domain.Features;

public enum ChamferSide
{
    Left,
    Right
}

public sealed class ChamferFeature : ShaftFeatureBase
{
    public override string FeatureKind => Resources.FeatureKind_Chamfer;
    public double SizeMm { get; set; } = 1.5;
    public double AngleDegrees { get; set; } = 45.0;
    public ChamferSide Side { get; set; } = ChamferSide.Left;

    public override string Summary =>
        string.Format(Resources.FeatureFmt_ChamferSummary, SizeMm, AngleDegrees, Side);

    public string? SwFeatureName { get; set; }

    public override IReadOnlyList<ValidationIssue> Validate(
        ShaftStep parentStep,
        int stepIndex,
        int totalSteps,
        IReadOnlyList<ShaftStep> allSteps)
    {
        var list = new List<ValidationIssue>();
        if (SizeMm <= 0 || AngleDegrees <= 0 || AngleDegrees >= 90)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_ChamferInvalid,
                string.Format(Resources.ValFmt_ChamferInvalid, parentStep.Name),
                Id));
            return list;
        }

        double maxAllowed = Math.Min(parentStep.DiameterMm * 0.25, parentStep.LengthMm * 0.4);
        if (SizeMm > maxAllowed)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_ChamferTooLarge,
                string.Format(Resources.ValFmt_ChamferTooLarge, parentStep.Name, SizeMm),
                Id));
        }

        return list;
    }

    public override string DescribeCadOperation(ShaftStep parentStep, double stepStartXMm)
    {
        double edgeX = Side == ChamferSide.Left ? stepStartXMm : stepStartXMm + parentStep.LengthMm;
        return string.Format(Resources.CadOpFmt_Chamfer, SizeMm, AngleDegrees, parentStep.Name, Side, edgeX);
    }
}
