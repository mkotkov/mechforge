using MechForge.Core.Analysis;
using MechForge.Core.Properties;

namespace MechForge.Core.Domain;

/// <summary>
/// Hierarchical sub-assembly node inside a Mechanism containing shafts and standard components.
/// </summary>
public sealed class SubAssembly
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = Resources.DefaultAssemblyName;
    public string Code { get; set; } = Resources.DefaultAssemblyCode;
    public List<Part> Parts { get; set; } = [];

    public double TotalMassKg => Math.Round(Parts.Sum(p => p.TotalMassKg), 3);

    public string Description { get; set; } = string.Empty;

    public void AddPart(Part part)
    {
        ArgumentNullException.ThrowIfNull(part);
        Parts.Add(part);
    }

    public IReadOnlyList<ValidationIssue> ValidateMounting(ShaftPart shaft)
    {
        var issues = new List<ValidationIssue>();
        var bearings = Parts.OfType<StandardPart>()
            .Where(p => p.ComponentKind == PartKind.Bearing && p.MatingBoreDiameterMm.HasValue)
            .ToList();

        foreach (var bearing in bearings)
        {
            double bore = bearing.MatingBoreDiameterMm!.Value;
            var matchingIndices = shaft.Steps
                .Select((s, idx) => (Step: s, Index: idx))
                .Where(x => x.Step.Purpose == StepPurpose.Bearing && Math.Abs(x.Step.DiameterMm - bore) <= 1e-3)
                .Select(x => x.Index)
                .ToList();

            if (matchingIndices.Count == 0)
            {
                issues.Add(new ValidationIssue(
                    ValidationSeverity.Error,
                    "ASSEMBLY_PART_UNMOUNTABLE",
                    $"{bearing.Name} (bore Ø{bore:0.#} mm) does not match any Bearing step on '{shaft.Name}'.",
                    bearing.Id));
                continue;
            }

            bool hasMountableSeat = matchingIndices.Any(idx =>
            {
                bool clearFromLeft = shaft.Steps.Take(idx).All(s => s.DiameterMm <= bore + 1e-3);
                bool clearFromRight = shaft.Steps.Skip(idx + 1).All(s => s.DiameterMm <= bore + 1e-3);
                return clearFromLeft || clearFromRight;
            });

            if (!hasMountableSeat)
            {
                issues.Add(new ValidationIssue(
                    ValidationSeverity.Error,
                    "ASSEMBLY_PART_UNMOUNTABLE",
                    $"{bearing.Name} (bore Ø{bore:0.#} mm) cannot be mounted onto '{shaft.Name}' because larger-diameter steps block both ends.",
                    bearing.Id));
            }
        }

        return issues;
    }
}
