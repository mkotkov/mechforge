using MechForge.Core.Domain;

namespace MechForge.Core.Analysis;

public sealed record ValidationIssue
{
    public ValidationIssue(
        ValidationSeverity Severity,
        string Code,
        string Message,
        Guid? TargetId = null)
    {
        this.Severity = Severity;
        this.Code = Code;
        this.Message = Message;
        this.TargetId = TargetId;
    }

    public ValidationIssue(
        Domain.ValidationSeverity error,
        string valCode_ChamferInvalid,
        string v,
        Guid id)
        : this(
            (ValidationSeverity)(int)error,
            valCode_ChamferInvalid,
            v,
            id)
    {
    }

    public ValidationSeverity Severity { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public Guid? TargetId { get; init; }
}

public sealed record SegmentResult(
    Guid StepId,
    string Name,
    double DiameterMm,
    double ActualShearStressMpa,
    double CombinedVonMisesMpa,
    double SafetyFactor,
    double RequiredDiameterMm,
    bool Passed);

public sealed record ShaftAnalysisResult(
    double TorqueNm,
    double BendingMomentNm,
    double AllowableShearStressMpa,
    double RequiredDiameterMm,
    double TotalLengthMm,
    double AnalyticalMassKg,
    IReadOnlyList<SegmentResult> Steps,
    DateTimeOffset CalculatedAt)
{
    public bool Passed => Steps.All(s => s.Passed);
}

public sealed record CalculationSnapshot(
    Guid PartId,
    string PartName,
    double TorqueNm,
    double BendingMomentNm,
    double AllowableShearStressMpa,
    IReadOnlyList<ShaftStep> Steps);

public sealed record CalculationReport(
    string Title,
    string Mode,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    IReadOnlyList<SegmentResult> Results,
    bool Cancelled = false)
{
    public TimeSpan Duration => FinishedAt - StartedAt;
}

public sealed record CadGenerationResult(
    bool Success,
    bool IsFakeCad,
    string CadVersion,
    string RebuildStatus,
    string Message,
    IReadOnlyList<string> OperationLog,
    double MassKg,
    double VolumeMm3,
    double SurfaceAreaMm2,
    double CenterOfMassXMm,
    double AxialMomentOfInertiaKgM2,
    string? PartFileName = null,
    byte[]? PartFileBinary = null,
    byte[]? PreviewImagePng = null);
