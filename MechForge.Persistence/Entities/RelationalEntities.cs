using MechForge.Persistence.Properties;
namespace MechForge.Persistence.Entities;

public sealed class ProjectEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ModifiedAt { get; set; }

    public List<MechanismEntity> Mechanisms { get; set; } = [];
    public List<MechanismConnectionEntity> Connections { get; set; } = [];
}

public sealed class MechanismEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double InputPowerKw { get; set; }
    public double InputRpm { get; set; }

    public ProjectEntity? Project { get; set; }
    public List<SubAssemblyEntity> Assemblies { get; set; } = [];
}

public sealed class MechanismConnectionEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SourceMechanismId { get; set; }
    public Guid TargetMechanismId { get; set; }
    public string ConnectionType { get; set; } = Resources.DefaultPartCategory_Coupling;
    public double GearRatio { get; set; }
    public double Efficiency { get; set; }

    public ProjectEntity? Project { get; set; }
}

public sealed class SubAssemblyEntity
{
    public Guid Id { get; set; }
    public Guid MechanismId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public MechanismEntity? Mechanism { get; set; }
    public List<PartEntity> Parts { get; set; } = [];
}

/// <summary>
/// TPH base entity for parts inside a sub-assembly (ShaftPartEntity vs StandardPartEntity).
/// </summary>
public abstract class PartEntity
{
    public Guid Id { get; set; }
    public Guid SubAssemblyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string PartNumber { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public double UnitMassKg { get; set; }

    public SubAssemblyEntity? SubAssembly { get; set; }
}

public sealed class StandardPartEntity : PartEntity
{
    public string ComponentKind { get; set; } = Resources.DefaultPartCategory_Bearing;
    public double? MatingBoreDiameterMm { get; set; }
    public double? MatingWidthMm { get; set; }
}

public sealed class ShaftPartEntity : PartEntity
{
    public string MaterialCode { get; set; } = Resources.DefaultMaterialCode;
    public string MaterialName { get; set; } = Resources.DefaultMaterialName;
    public double AllowableShearStressMpa { get; set; } = 25.0;
    public double YieldStrengthMpa { get; set; } = 355.0;
    public double DensityKgPerM3 { get; set; } = 7850.0;
    public double TorqueNm { get; set; }
    public double BendingMomentNm { get; set; }

    public List<ShaftStepEntity> Steps { get; set; } = [];
    public CadExportEntity? CadExport { get; set; }
}

public sealed class ShaftStepEntity
{
    public Guid Id { get; set; }
    public Guid ShaftPartId { get; set; }
    public int OrderIndex { get; set; }
    public string Name { get; set; } = string.Empty;
    public double DiameterMm { get; set; }
    public double LengthMm { get; set; }
    public string Purpose { get; set; } = Resources.DefaultFilletSide;

    public ShaftPartEntity? ShaftPart { get; set; }
    public List<ShaftFeatureEntity> Features { get; set; } = [];
}

/// <summary>
/// TPH base entity for shaft step constructive features (Keyway, Chamfer, Fillet).
/// </summary>
public abstract class ShaftFeatureEntity
{
    public Guid Id { get; set; }
    public Guid StepId { get; set; }
    public string? SwFeatureName { get; set; }

    public ShaftStepEntity? Step { get; set; }
}

public sealed class KeywayFeatureEntity : ShaftFeatureEntity
{
    public double WidthMm { get; set; }
    public double HeightMm { get; set; }
    public double ShaftDepthMm { get; set; }
    public double LengthMm { get; set; }
    public double OffsetFromStepStartMm { get; set; }
}

public sealed class ChamferFeatureEntity : ShaftFeatureEntity
{
    public double SizeMm { get; set; }
    public double AngleDegrees { get; set; }
    public string Side { get; set; } = Resources.DefaultChamferSide;
}

public sealed class FilletFeatureEntity : ShaftFeatureEntity
{
    public double RadiusMm { get; set; }
    public string Side { get; set; } = "RightTransition";
}

// ==============================================================================
// SPLIT CAD TABLES (CadExports, CadMassProperties, CadFiles)
// ==============================================================================

public sealed class CadExportEntity
{
    public Guid Id { get; set; }
    public Guid ShaftPartId { get; set; }
    public bool IsGenerated { get; set; }
    public bool IsFakeCadUsed { get; set; }
    public string SolidWorksVersion { get; set; } = string.Empty;
    public DateTimeOffset GeneratedAtUtc { get; set; }
    public string RebuildStatus { get; set; } = Resources.DefaultRebuildStatus;
    public string RebuildLog { get; set; } = string.Empty;

    public ShaftPartEntity? ShaftPart { get; set; }
    public CadMassPropertyEntity? MassProperties { get; set; }
    public CadFileEntity? CadFile { get; set; }
}

public sealed class CadMassPropertyEntity
{
    public Guid Id { get; set; }
    public Guid CadExportId { get; set; }
    public double MassKg { get; set; }
    public double VolumeMm3 { get; set; }
    public double SurfaceAreaMm2 { get; set; }
    public double CenterOfMassXMm { get; set; }
    public double AxialMomentOfInertiaKgM2 { get; set; }

    public CadExportEntity? CadExport { get; set; }
}

/// <summary>
/// Isolated binary storage for .SLDPRT part files and PNG thumbnails (loaded lazily on demand).
/// </summary>
public sealed class CadFileEntity
{
    public Guid Id { get; set; }
    public Guid CadExportId { get; set; }
    public string PartFileName { get; set; } = string.Empty;
    public byte[]? PartFileBinary { get; set; }
    public byte[]? PreviewImagePng { get; set; }
    public long FileSizeBytes { get; set; }

    public CadExportEntity? CadExport { get; set; }
}
