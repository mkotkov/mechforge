using MechForge.Cad.Properties;
using MechForge.Core.Analysis;
using MechForge.Core.Contracts;
using MechForge.Core.Domain;

namespace MechForge.Cad;

/// <summary>
/// Automatically routes CAD generation to SolidWorks COM API when installed,
/// or falls back seamlessly to FakeCadService when running without CAD.
/// </summary>
public sealed class AdaptiveCadService : ICadService
{
    private readonly FakeCadService _fakeCad = new();
    private readonly ICadService? _realCad;

    public AdaptiveCadService()
    {
        if (OperatingSystem.IsWindows())
        {
            var sw = new SolidWorksCadService();
            if (sw.IsCadAvailable())
                _realCad = sw;
        }
    }

    public bool IsCadAvailable() => _realCad is not null;

    public string ServiceName => _realCad is not null
        ? Resources.Status_SwConnected
        : Resources.Status_FakeCadMode;

    public Task<CadGenerationResult> BuildShaftAsync(
        ShaftPart shaft,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var target = _realCad ?? _fakeCad;
        return target.BuildShaftAsync(shaft, progress, cancellationToken);
    }
}
