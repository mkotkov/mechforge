using MechForge.Core.Analysis;
using MechForge.Core.Properties;

namespace MechForge.Core.Domain.Features;

public enum FilletSide
{
    LeftTransition,
    RightTransition
}

public sealed class FilletFeature : ShaftFeatureBase
{
    public override string FeatureKind => Resources.FeatureKind_Fillet;
    public double RadiusMm { get; set; } = 1.5;
    public FilletSide Side { get; set; } = FilletSide.RightTransition;

    public override string Summary =>
        string.Format(Resources.FeatureFmt_FilletSummary, RadiusMm, Side);

    public string? SwFeatureName { get; set; }

    public override IReadOnlyList<ValidationIssue> Validate(
        ShaftStep parentStep,
        int stepIndex,
        int totalSteps,
        IReadOnlyList<ShaftStep> allSteps)
    {
        var list = new List<ValidationIssue>();
        if (RadiusMm <= 0)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_FilletRadiusInvalid,
                string.Format(Resources.ValFmt_FilletRadiusInvalid, parentStep.Name),
                Id));
            return list;
        }

        bool isLeft = Side == FilletSide.LeftTransition;
        int neighborIdx = isLeft ? stepIndex - 1 : stepIndex + 1;
        if (neighborIdx < 0 || neighborIdx >= allSteps.Count)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                Resources.ValCode_FilletAtFreeEnd,
                string.Format(Resources.ValFmt_FilletAtFreeEnd, parentStep.Name, Side),
                Id));
            return list;
        }

        var neighbor = allSteps[neighborIdx];
        double shoulderHeight = Math.Abs(parentStep.DiameterMm - neighbor.DiameterMm) / 2.0;
        if (shoulderHeight <= 1e-6)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                Resources.ValCode_FilletNoDiameterChange,
                string.Format(Resources.ValFmt_FilletNoDiameterChange, parentStep.Name),
                Id));
            return list;
        }

        if (RadiusMm > shoulderHeight)
        {
            list.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_FilletExceedsShoulder,
                string.Format(Resources.ValFmt_FilletExceedsShoulder, parentStep.Name, RadiusMm, shoulderHeight),
                Id));
        }

        return list;
    }

    public override string DescribeCadOperation(ShaftStep parentStep, double stepStartXMm)
    {
        double edgeX = Side == FilletSide.LeftTransition ? stepStartXMm : stepStartXMm + parentStep.LengthMm;
        return string.Format(Resources.CadOpFmt_Fillet, RadiusMm, parentStep.Name, Side, edgeX);
    }
}
