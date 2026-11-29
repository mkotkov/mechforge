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

    public string Description { get; set; }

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
            bool matchesStep = shaft.Steps.Any(s =>
                s.Purpose == StepPurpose.Bearing && Math.Abs(s.DiameterMm - bore) <= 1e-3);

            if (!matchesStep)
            {
                issues.Add(new ValidationIssue(
                    ValidationSeverity.Warning,
                    "ASSEMBLY_PART_UNMOUNTABLE",
                    $"{bearing.Name} (bore Ø{bore:0.#} mm) does not match any Bearing step on '{shaft.Name}'.",
                    bearing.Id));
            }
        }

        return issues;
    }
}
