using MechForge.Core.Domain;
using MechForge.Core.Properties;

namespace MechForge.Core.Analysis;

public enum ValidationSeverity
{
    Info,
    Warning,
    Error
}


/// <summary>
/// Validates stepped shaft geometry, standard diameters, keyways, fillets, chamfers,
/// and sub-assembly bearing mounting compatibility.
/// </summary>
public sealed class ShaftValidationEngine
{
    public const double MinFunctionalShoulderHeightMm = 2.0;
    public const double MaxRecommendedShoulderHeightMm = 45.0;
    public const double MaxRecommendedTotalLengthMm = 1500.0;
    public const double MaxRecommendedSlendernessRatio = 25.0;

    public IReadOnlyList<ValidationIssue> Validate(ShaftPart shaft, SubAssembly? parentAssembly = null)
    {
        ArgumentNullException.ThrowIfNull(shaft);
        var issues = new List<ValidationIssue>();

        if (shaft.Steps.Count == 0)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_ShaftEmpty,
                Resources.ValMsg_ShaftEmpty,
                shaft.Id));
            return issues;
        }

        if (shaft.TorqueNm < 0)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_TorqueNegative,
                Resources.ValMsg_TorqueNegative,
                shaft.Id));
        }

        if (shaft.Material.AllowableShearStressMpa <= 0)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Error,
                Resources.ValCode_MaterialStressInvalid,
                Resources.ValMsg_MaterialStressInvalid,
                shaft.Id));
        }

        double minRequiredD = ShaftCalculator.CalculateMinimumTorsionalDiameterMm(
            shaft.TorqueNm,
            shaft.Material.AllowableShearStressMpa);

        for (int i = 0; i < shaft.Steps.Count; i++)
        {
            var step = shaft.Steps[i];

            if (step.DiameterMm <= 0 || step.LengthMm <= 0)
            {
                issues.Add(new ValidationIssue(
                    ValidationSeverity.Error,
                    Resources.ValCode_DimensionInvalid,
                    string.Format(Resources.ValFmt_DimensionInvalid, i + 1, step.Name),
                    step.Id));
                continue;
            }

            if (step.DiameterMm < minRequiredD)
            {
                var suggested = EngineeringStandards.RoundUpToStandardDiameter(minRequiredD);

                string hint = !suggested.HasValue
                    ? string.Empty
                    : string.Format(
                        Resources.ValFmt_SuggestedDiameterHint,
                        suggested.Value);

                issues.Add(new ValidationIssue(
                    ValidationSeverity.Error,
                    Resources.ValCode_MinTorqueDiameter,
                    string.Format(
                        Resources.ValFmt_MinTorqueDiameter,
                        i + 1,
                        step.Name,
                        step.DiameterMm,
                        minRequiredD,
                        shaft.TorqueNm,
                        hint),
                    step.Id));
            }

            if (!EngineeringStandards.IsStandardDiameter(step.DiameterMm))
            {
                issues.Add(new ValidationIssue(
                    ValidationSeverity.Warning,
                    Resources.ValCode_NonStandardDiameter,
                    string.Format(Resources.ValFmt_NonStandardDiameter, i + 1, step.Name, step.DiameterMm),
                    step.Id));
            }

            if (step.Purpose == StepPurpose.Bearing && Math.Abs(step.DiameterMm % 5.0) > 1e-6)
            {
                issues.Add(new ValidationIssue(
                    ValidationSeverity.Warning,
                    Resources.ValCode_BearingDiameterNotMultipleOf5,
                    string.Format(Resources.ValFmt_BearingDiameterNotMultipleOf5, i + 1, step.Name, step.DiameterMm),
                    step.Id));
            }

            foreach (var feat in step.Features)
            {
                issues.AddRange(feat.Validate(step, i, shaft.Steps.Count, shaft.Steps));
            }

            if (i < shaft.Steps.Count - 1)
            {
                var next = shaft.Steps[i + 1];
                double shoulderHeight = Math.Abs(step.DiameterMm - next.DiameterMm) / 2.0;

                if (shoulderHeight > 0 && shoulderHeight < MinFunctionalShoulderHeightMm)
                {
                    issues.Add(new ValidationIssue(
                        ValidationSeverity.Warning,
                        Resources.ValCode_ShoulderTooSmall,
                        string.Format(
                            Resources.ValFmt_ShoulderTooSmall,
                            i + 1,
                            i + 2,
                            shoulderHeight,
                            MinFunctionalShoulderHeightMm),
                        step.Id));
                }
                else if (shoulderHeight > MaxRecommendedShoulderHeightMm)
                {
                    issues.Add(new ValidationIssue(
                        ValidationSeverity.Warning,
                        Resources.ValCode_ShoulderTooLarge,
                        string.Format(
                            Resources.ValFmt_ShoulderTooLarge,
                            i + 1,
                            i + 2,
                            shoulderHeight,
                            MaxRecommendedShoulderHeightMm),
                        step.Id));
                }

                if (shoulderHeight > 0)
                {
                    bool hasFillet = step.Features.OfType<Domain.Features.FilletFeature>().Any()
                        || next.Features.OfType<Domain.Features.FilletFeature>().Any();
                    if (!hasFillet)
                    {
                        issues.Add(new ValidationIssue(
                            ValidationSeverity.Warning,
                            Resources.ValCode_MissingTransitionFillet,
                            string.Format(Resources.ValFmt_MissingTransitionFillet, i + 1, i + 2),
                            step.Id));
                    }
                }
            }
        }

        if (shaft.TotalLengthMm > MaxRecommendedTotalLengthMm)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                Resources.ValCode_ExcessiveTotalLength,
                string.Format(Resources.ValFmt_ExcessiveTotalLength, shaft.TotalLengthMm, MaxRecommendedTotalLengthMm),
                shaft.Id));
        }

        double avgD = shaft.Steps.Count > 0 ? shaft.Steps.Average(s => s.DiameterMm) : 0;
        if (avgD > 0 && shaft.TotalLengthMm / avgD > MaxRecommendedSlendernessRatio)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                Resources.ValCode_HighSlendernessRatio,
                string.Format(
                    Resources.ValFmt_HighSlendernessRatio,
                    shaft.TotalLengthMm / avgD,
                    MaxRecommendedSlendernessRatio),
                shaft.Id));
        }

        if (parentAssembly is not null)
        {
            issues.AddRange(parentAssembly.ValidateMounting(shaft));
        }

        return issues;
    }
}
