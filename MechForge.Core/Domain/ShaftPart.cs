using MechForge.Core.ValueObjects;

namespace MechForge.Core.Domain;

/// <summary>
/// Parametric stepped shaft component supporting engineering validation and SolidWorks generation.
/// </summary>
/// 

public sealed class ShaftPart : Part
{
    private double _unitMassKg;

    private double? _overrideUnitMassKg;
    public override double UnitMassKg =>
    _overrideUnitMassKg ?? EstimateAnalyticalMassKg();

    public override PartKind Kind => PartKind.Shaft;

    public MaterialSpec Material { get; set; } = MaterialSpec.Steel45;
    public double TorqueNm { get; set; } = 200.0;
    public double BendingMomentNm { get; set; }
    public List<ShaftStep> Steps { get; set; } = [];
    public CadGenerationSummary? LastCadResult { get; set; }

    public double TotalLengthMm => Math.Round(Steps.Sum(s => s.LengthMm), 3);
    public double MaxDiameterMm => Steps.Count == 0 ? 0 : Steps.Max(s => s.DiameterMm);
    public double AverageDiameterMm => Steps.Count == 0 ? 0 : Math.Round(Steps.Average(s => s.DiameterMm), 2);

    public string Description { get; set; }

    public double GetStepStartXMm(int stepIndex)
    {
        if (stepIndex < 0 || stepIndex >= Steps.Count)
            return 0;

        return Math.Round(Steps.Take(stepIndex).Sum(s => s.LengthMm), 3);
    }

    public void ReindexSteps()
    {
        for (int i = 0; i < Steps.Count; i++)
            Steps[i].OrderIndex = i;
    }

    public double GetUnitMassKg() => UnitMassKg;

    public double EstimateAnalyticalMassKg()
    {
        double volumeMm3 = 0;
        foreach (var step in Steps)
        {
            double r = step.DiameterMm / 2.0;
            double stepVol = Math.PI * r * r * step.LengthMm;
            foreach (var kw in step.Keyways)
            {
                stepVol -= kw.WidthMm * kw.ShaftDepthMm * kw.LengthMm;
            }
            volumeMm3 += Math.Max(0, stepVol);
        }

        double density = Material.DensityKgPerM3 > 0 ? Material.DensityKgPerM3 : 7850.0;
        return Math.Round((volumeMm3 * 1e-9) * density, 3);
    }

    public void UpdateMassFromCad(double cadMassKg)
    {
        if (cadMassKg > 0)
            UnitMassKg = Math.Round(cadMassKg, 3);
    }

    public TorqueLoad GetTorqueLoad() => new(Math.Max(0, TorqueNm));
}
