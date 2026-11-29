using MechForge.Core.Properties;

namespace MechForge.Core.Domain;

/// <summary>
/// Stores CAD generation metadata, mass properties from SolidWorks IMassProperty or simulation,
/// and optional preview image bytes.
/// </summary>
public sealed class CadGenerationSummary
{
    public bool IsGenerated { get; set; }
    public bool IsFakeCadUsed { get; set; }
    public string SolidWorksVersion { get; set; } = Resources.CadDefaultVersion;
    public DateTimeOffset GeneratedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public string RebuildStatus { get; set; } = Resources.CadDefaultStatus;
    public string RebuildLog { get; set; } = string.Empty;
    public double MassKg { get; set; }
    public double VolumeMm3 { get; set; }
    public double SurfaceAreaMm2 { get; set; }
    public double CenterOfMassXMm { get; set; }
    public double AxialMomentOfInertiaKgM2 { get; set; }
    public string? PartFileName { get; set; }
    public long FileSizeBytes { get; set; }
    public byte[]? PreviewImagePng { get; set; }
    public Guid ExportId { get; set; }
}
