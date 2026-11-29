using MechForge.Core.Analysis;
using MechForge.Core.Properties;

namespace MechForge.Core.Domain.Features;

/// <summary>
/// Parallel keyway feature aligned with DIN 6885 standards.
/// </summary>
public sealed class KeywayFeature : ShaftFeatureBase
{
    public const double MinRecommendedEndMarginMm = 3.0;

    public override string FeatureKind => Resources.FeatureKind_Keyway;
    public double WidthMm { get; set; } = 10.0;
    public double HeightMm { get; set; } = 8.0;
    public double ShaftDepthMm { get; set; } = 5.0;
    public double LengthMm { get; set; } = 36.0;
    public double OffsetFromStepStartMm { get; set; } = 6.0;

    public override string Summary =>
        string.Format(
            Resources.FeatureFmt_KeywaySummary,
            WidthMm,
            ShaftDepthMm,
            LengthMm,
            OffsetFromStepStartMm);

    public string? SwFeatureName { get; set; }

    public override IReadOnlyList<ValidationIssue> Validate(
        ShaftStep parentStep,
        int stepIndex,
        int totalSteps,
        IReadOnlyList<ShaftStep> allSteps)
    {
        var list = new List<ValidationIssue>();

        if (WidthMm <= 0 || HeightMm <= 0 || ShaftDepthMm <= 0 || LengthMm <= 0 || OffsetFromStepStartMm < 0)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_KeywayDimensionInvalid,
                string.Format(Resources.ValFmt_KeywayDimensionInvalid, parentStep.Name),
                Id));
            return list;
        }

        var standard = EngineeringStandards.FindKeywayForDiameter(parentStep.DiameterMm);
        if (standard is null)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                Resources.ValCode_KeywayDiameterOutOfRange,
                string.Format(Resources.ValFmt_KeywayDiameterOutOfRange, parentStep.Name, parentStep.DiameterMm),
                Id));
        }
        else if (Math.Abs(WidthMm - standard.WidthMm) > 1e-3 || Math.Abs(ShaftDepthMm - standard.ShaftDepthMm) > 1e-3)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                Resources.ValCode_KeywayNonStandardSize,
                string.Format(
                    Resources.ValFmt_KeywayNonStandardSize,
                    parentStep.Name,
                    WidthMm,
                    ShaftDepthMm,
                    standard.WidthMm,
                    standard.ShaftDepthMm,
                    parentStep.DiameterMm),
                Id));
        }

        double endPos = OffsetFromStepStartMm + LengthMm;
        if (endPos > parentStep.LengthMm + 1e-6)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_KeywayExceedsStepLength,
                string.Format(Resources.ValFmt_KeywayExceedsStepLength, parentStep.Name, endPos, parentStep.LengthMm),
                Id));
        }
        else
        {
            double rightMargin = parentStep.LengthMm - endPos;
            if (OffsetFromStepStartMm < MinRecommendedEndMarginMm || rightMargin < MinRecommendedEndMarginMm)
            {
                list.Add(new ValidationIssue(
                    ValidationSeverity.Warning,
                    Resources.ValCode_KeywayTightEndMargin,
                    string.Format(Resources.ValFmt_KeywayTightEndMargin, parentStep.Name, MinRecommendedEndMarginMm),
                    Id));
            }
        }

        return list;
    }

    public override string DescribeCadOperation(ShaftStep parentStep, double stepStartXMm)
    {
        double cutX = stepStartXMm + OffsetFromStepStartMm;
        return string.Format(
            Resources.CadOpFmt_Keyway,
            parentStep.Name,
            cutX,
            WidthMm,
            ShaftDepthMm,
            LengthMm);
    }
}
