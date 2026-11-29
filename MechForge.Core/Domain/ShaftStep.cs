using MechForge.Core.Domain.Features;
using MechForge.Core.Properties;

namespace MechForge.Core.Domain;

/// <summary>
/// Cylindrical step segment along a stepped shaft with optional constructive features.
/// </summary>
public sealed class ShaftStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int OrderIndex { get; set; }
    public string Name { get; set; } = Resources.DefaultStepName;
    public double DiameterMm { get; set; } = 40.0;
    public double LengthMm { get; set; } = 50.0;
    public StepPurpose Purpose { get; set; } = StepPurpose.Other;
    public List<ShaftFeatureBase> Features { get; set; } = [];

    public IEnumerable<KeywayFeature> Keyways => Features.OfType<KeywayFeature>();
    public IEnumerable<ChamferFeature> Chamfers => Features.OfType<ChamferFeature>();
    public IEnumerable<FilletFeature> Fillets => Features.OfType<FilletFeature>();

    public double VolumeMm3 => Math.PI * Math.Pow(Math.Max(0, DiameterMm) / 2.0, 2) * Math.Max(0, LengthMm);
}
