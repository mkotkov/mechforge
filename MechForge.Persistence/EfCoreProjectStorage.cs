using MechForge.Core.Contracts;
using MechForge.Core.Domain;
using MechForge.Core.Domain.Features;
using MechForge.Core.Storage;
using MechForge.Persistence.Entities;
using MechForge.Persistence.Properties;
using Microsoft.EntityFrameworkCore;

namespace MechForge.Persistence;

public sealed record SavedProjectSummary(
    Guid Id,
    string Name,
    string Author,
    DateTimeOffset ModifiedAt,
    int MechanismsCount);

/// <summary>
/// Relational EF Core + SQLite storage with TPH inheritance, transactional writes,
/// and split CAD tables (CadExports, CadMassProperties, lazy CadFiles BLOB).
/// </summary>
public sealed class EfCoreProjectStorage(IDbContextFactory<MechForgeDbContext> dbFactory) : IProjectStorage
{
    public string Description => Resources.StorageDescription;

    private readonly Dictionary<Guid, byte[]> _pendingCadBinaries = [];

    public void StageCadBinary(Guid shaftPartId, byte[]? binary)
    {
        if (binary is { Length: > 0 })
            _pendingCadBinaries[shaftPartId] = binary;
    }

    public async Task<IReadOnlyList<SavedProjectSummary>> ListProjectsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var items = await db.Projects
            .AsNoTracking()
            .Select(p => new SavedProjectSummary(
                p.Id,
                p.Name,
                p.Author,
                p.ModifiedAt,
                p.Mechanisms.Count))
            .ToListAsync(cancellationToken);

        return items
            .OrderByDescending(p => p.ModifiedAt)
            .ToList();
    }

    public async Task SaveAsync(ProjectDto dto, string? path = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var project = dto.Project;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // Preserve existing BLOBs if not staged in memory
            var existingBlobs = await db.CadFiles
                .Include(f => f.CadExport)
                .Where(f => f.CadExport != null)
                .Select(f => new { f.CadExport!.ShaftPartId, f.PartFileBinary })
                .ToDictionaryAsync(x => x.ShaftPartId, x => x.PartFileBinary, cancellationToken);

            var existingProject = await db.Projects
                .Include(p => p.Connections)
                .Include(p => p.Mechanisms)
                    .ThenInclude(m => m.Assemblies)
                        .ThenInclude(a => a.Parts)
                .FirstOrDefaultAsync(p => p.Id == project.Id, cancellationToken);

            if (existingProject is not null)
            {
                var existingShaftIds = existingProject.Mechanisms
                    .SelectMany(m => m.Assemblies)
                    .SelectMany(a => a.Parts)
                    .OfType<ShaftPartEntity>()
                    .Select(s => s.Id)
                    .ToList();

                if (existingShaftIds.Count > 0)
                {
                    await db.ShaftSteps
                        .Where(s => existingShaftIds.Contains(s.ShaftPartId))
                        .ExecuteDeleteAsync(cancellationToken);

                    await db.CadExports
                        .Where(c => existingShaftIds.Contains(c.ShaftPartId))
                        .ExecuteDeleteAsync(cancellationToken);
                }

                db.Projects.Remove(existingProject);
                await db.SaveChangesAsync(cancellationToken);
            }

            var entity = MapToEntity(project, existingBlobs);
            db.Projects.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<bool> DeleteProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
            return false;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var existingProject = await db.Projects
                .Include(p => p.Connections)
                .Include(p => p.Mechanisms)
                    .ThenInclude(m => m.Assemblies)
                        .ThenInclude(a => a.Parts)
                .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);

            if (existingProject is null)
                return false;

            var existingShaftIds = existingProject.Mechanisms
                .SelectMany(m => m.Assemblies)
                .SelectMany(a => a.Parts)
                .OfType<ShaftPartEntity>()
                .Select(s => s.Id)
                .ToList();

            if (existingShaftIds.Count > 0)
            {
                await db.ShaftSteps
                    .Where(s => existingShaftIds.Contains(s.ShaftPartId))
                    .ExecuteDeleteAsync(cancellationToken);

                await db.CadExports
                    .Where(c => existingShaftIds.Contains(c.ShaftPartId))
                    .ExecuteDeleteAsync(cancellationToken);

                foreach (var shaftId in existingShaftIds)
                    _pendingCadBinaries.Remove(shaftId);
            }

            db.Projects.Remove(existingProject);
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return true;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<ProjectDto?> LoadAsync(string? path = null, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var latestProjectId = (await db.Projects
            .AsNoTracking()
            .Select(p => new { p.Id, p.ModifiedAt })
            .ToListAsync(cancellationToken))
            .OrderByDescending(p => p.ModifiedAt)
            .Select(p => p.Id)
            .FirstOrDefault();

        if (latestProjectId == Guid.Empty)
            return null;

        return await LoadProjectAsync(latestProjectId, cancellationToken);
    }

    public async Task<ProjectDto?> LoadProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
            return null;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var entity = await db.Projects
            .AsNoTracking()
            .Where(p => p.Id == projectId)
            .Include(p => p.Connections)
            .Include(p => p.Mechanisms)
                .ThenInclude(m => m.Assemblies)
                    .ThenInclude(a => a.Parts)
            .FirstOrDefaultAsync(cancellationToken);

        if (entity is null)
            return null;

        var shaftIds = entity.Mechanisms
            .SelectMany(m => m.Assemblies)
            .SelectMany(a => a.Parts)
            .OfType<ShaftPartEntity>()
            .Select(s => s.Id)
            .ToList();

        // Load steps, features, and CAD metadata/mass properties (excluding heavy PartFileBinary BLOB!)
        var stepsByShaft = await db.ShaftSteps
            .AsNoTracking()
            .Where(s => shaftIds.Contains(s.ShaftPartId))
            .Include(s => s.Features)
            .OrderBy(s => s.OrderIndex)
            .ToListAsync(cancellationToken);

        var cadExports = await db.CadExports
            .AsNoTracking()
            .Where(c => shaftIds.Contains(c.ShaftPartId))
            .Include(c => c.MassProperties)
            .Select(c => new CadExportProjection(
                c.Id,
                c.ShaftPartId,
                c.IsGenerated,
                c.IsFakeCadUsed,
                c.SolidWorksVersion,
                c.GeneratedAtUtc,
                c.RebuildStatus,
                c.RebuildLog,
                c.MassProperties,
                c.CadFile == null
                    ? null
                    : new CadFileMetaProjection(
                        c.CadFile.PartFileName,
                        c.CadFile.FileSizeBytes,
                        c.CadFile.PreviewImagePng)))
            .ToDictionaryAsync(c => c.ShaftPartId, cancellationToken);

        var domain = MapProjectToDomain(entity, stepsByShaft, cadExports);
        return ProjectDto.FromDomain(domain);
    }

    public async Task<byte[]?> LoadCadPartBinaryAsync(Guid shaftPartId, CancellationToken cancellationToken = default)
    {
        if (_pendingCadBinaries.TryGetValue(shaftPartId, out var staged))
            return staged;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.CadFiles
            .AsNoTracking()
            .Where(f => f.CadExport != null && f.CadExport.ShaftPartId == shaftPartId)
            .Select(f => f.PartFileBinary)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static MechanicalProject MapProjectToDomain(
        ProjectEntity entity,
        List<ShaftStepEntity> stepsByShaft,
        Dictionary<Guid, CadExportProjection> cadExports)
    {
        return new MechanicalProject
        {
            Id = entity.Id,
            Name = entity.Name,
            Author = entity.Author,
            CreatedAt = entity.CreatedAt,
            ModifiedAt = entity.ModifiedAt,
            Connections = entity.Connections.Select(c => new MechanismConnection
            {
                Id = c.Id,
                SourceMechanismId = c.SourceMechanismId,
                TargetMechanismId = c.TargetMechanismId,
                Type = Enum.TryParse<ConnectionType>(c.ConnectionType, out var ct) ? ct : ConnectionType.Coupling,
                GearRatio = c.GearRatio,
                Efficiency = c.Efficiency
            }).ToList(),
            Mechanisms = entity.Mechanisms
                .OrderBy(m => m.Code)
                .Select(m => new Mechanism
                {
                    Id = m.Id,
                    Name = m.Name,
                    Code = m.Code,
                    Description = m.Description,
                    InputPowerKw = m.InputPowerKw,
                    InputRpm = m.InputRpm,
                    Assemblies = m.Assemblies
                        .OrderBy(a => a.Code)
                        .Select(a => new SubAssembly
                        {
                            Id = a.Id,
                            Name = a.Name,
                            Code = a.Code,
                            Description = a.Description,
                            Parts = a.Parts.Select(p => MapPartToDomain(p, stepsByShaft, cadExports)).ToList()
                        }).ToList()
                }).ToList()
        };
    }

    private ProjectEntity MapToEntity(MechanicalProject project, Dictionary<Guid, byte[]?> existingBlobs)
    {
        return new ProjectEntity
        {
            Id = project.Id,
            Name = project.Name ?? string.Empty,
            Author = project.Author ?? string.Empty,
            CreatedAt = project.CreatedAt,
            ModifiedAt = project.ModifiedAt,
            Connections = project.Connections.Select(c => new MechanismConnectionEntity
            {
                Id = c.Id,
                ProjectId = project.Id,
                SourceMechanismId = c.SourceMechanismId,
                TargetMechanismId = c.TargetMechanismId,
                ConnectionType = c.Type.ToString(),
                GearRatio = c.GearRatio,
                Efficiency = c.Efficiency
            }).ToList(),
            Mechanisms = project.Mechanisms.Select(m => new MechanismEntity
            {
                Id = m.Id,
                ProjectId = project.Id,
                Name = m.Name ?? string.Empty,
                Code = m.Code ?? string.Empty,
                Description = m.Description ?? string.Empty,
                InputPowerKw = m.InputPowerKw,
                InputRpm = m.InputRpm,
                Assemblies = m.Assemblies.Select(a => new SubAssemblyEntity
                {
                    Id = a.Id,
                    MechanismId = m.Id,
                    Name = a.Name ?? string.Empty,
                    Code = a.Code ?? string.Empty,
                    Description = a.Description ?? string.Empty,
                    Parts = a.Parts.Select(p => MapPartToEntity(p, a.Id, existingBlobs)).ToList()
                }).ToList()
            }).ToList()
        };
    }

    private PartEntity MapPartToEntity(Part part, Guid subAssemblyId, Dictionary<Guid, byte[]?> existingBlobs)
    {
        if (part is ShaftPart shaft)
        {
            shaft.ReindexSteps();
            var shaftEntity = new ShaftPartEntity
            {
                Id = shaft.Id,
                SubAssemblyId = subAssemblyId,
                Name = shaft.Name ?? string.Empty,
                PartNumber = shaft.PartNumber ?? string.Empty,
                Description = shaft.Description ?? string.Empty,
                Quantity = shaft.Quantity,
                UnitMassKg = shaft.UnitMassKg,
                MaterialCode = shaft.Material.Code,
                MaterialName = shaft.Material.DisplayName,
                AllowableShearStressMpa = shaft.Material.AllowableShearStressMpa,
                YieldStrengthMpa = shaft.Material.YieldStrengthMpa,
                DensityKgPerM3 = shaft.Material.DensityKgPerM3,
                TorqueNm = shaft.TorqueNm,
                BendingMomentNm = shaft.BendingMomentNm,
                Steps = shaft.Steps.Select(s => new ShaftStepEntity
                {
                    Id = s.Id,
                    ShaftPartId = shaft.Id,
                    OrderIndex = s.OrderIndex,
                    Name = s.Name,
                    DiameterMm = s.DiameterMm,
                    LengthMm = s.LengthMm,
                    Purpose = s.Purpose.ToString(),
                    Features = s.Features.Select(f => MapFeatureToEntity(f, s.Id)).ToList()
                }).ToList()
            };

            if (shaft.LastCadResult is { IsGenerated: true } cad)
            {
                _pendingCadBinaries.TryGetValue(shaft.Id, out var binary);
                binary ??= existingBlobs.GetValueOrDefault(shaft.Id);

                var exportId = cad.ExportId == Guid.Empty ? Guid.NewGuid() : cad.ExportId;
                shaftEntity.CadExport = new CadExportEntity
                {
                    Id = exportId,
                    ShaftPartId = shaft.Id,
                    IsGenerated = cad.IsGenerated,
                    IsFakeCadUsed = cad.IsFakeCadUsed,
                    SolidWorksVersion = cad.SolidWorksVersion,
                    GeneratedAtUtc = cad.GeneratedAtUtc,
                    RebuildStatus = cad.RebuildStatus,
                    RebuildLog = cad.RebuildLog,
                    MassProperties = new CadMassPropertyEntity
                    {
                        Id = Guid.NewGuid(),
                        CadExportId = exportId,
                        MassKg = cad.MassKg,
                        VolumeMm3 = cad.VolumeMm3,
                        SurfaceAreaMm2 = cad.SurfaceAreaMm2,
                        CenterOfMassXMm = cad.CenterOfMassXMm,
                        AxialMomentOfInertiaKgM2 = cad.AxialMomentOfInertiaKgM2
                    },
                    CadFile = new CadFileEntity
                    {
                        Id = Guid.NewGuid(),
                        CadExportId = exportId,
                        PartFileName = cad.PartFileName ?? $"{shaft.Name}.SLDPRT",
                        PartFileBinary = binary,
                        PreviewImagePng = cad.PreviewImagePng,
                        FileSizeBytes = binary?.LongLength ?? cad.FileSizeBytes
                    }
                };
            }

            return shaftEntity;
        }

        var std = (StandardPart)part;
        return new StandardPartEntity
        {
            Id = std.Id,
            SubAssemblyId = subAssemblyId,
            Name = std.Name ?? string.Empty,
            PartNumber = std.PartNumber ?? string.Empty,
            Description = std.Description ?? string.Empty,
            Quantity = std.Quantity,
            UnitMassKg = std.UnitMassKg,
            ComponentKind = std.ComponentKind.ToString(),
            MatingBoreDiameterMm = std.MatingBoreDiameterMm,
            MatingWidthMm = std.MatingWidthMm
        };
    }

    private static ShaftFeatureEntity MapFeatureToEntity(ShaftFeatureBase feature, Guid stepId) => feature switch
    {
        KeywayFeature kw => new KeywayFeatureEntity
        {
            Id = kw.Id,
            StepId = stepId,
            SwFeatureName = kw.SwFeatureName ?? string.Empty,
            WidthMm = kw.WidthMm,
            HeightMm = kw.HeightMm,
            ShaftDepthMm = kw.ShaftDepthMm,
            LengthMm = kw.LengthMm,
            OffsetFromStepStartMm = kw.OffsetFromStepStartMm
        },
        ChamferFeature ch => new ChamferFeatureEntity
        {
            Id = ch.Id,
            StepId = stepId,
            SwFeatureName = ch.SwFeatureName ?? string.Empty,
            SizeMm = ch.SizeMm,
            AngleDegrees = ch.AngleDegrees,
            Side = ch.Side.ToString()
        },
        FilletFeature fl => new FilletFeatureEntity
        {
            Id = fl.Id,
            StepId = stepId,
            SwFeatureName = fl.SwFeatureName ?? string.Empty,
            RadiusMm = fl.RadiusMm,
            Side = fl.Side.ToString()
        },
        _ => throw new NotSupportedException(string.Format(Resources.ErrFmt_UnsupportedFeatureType, feature.GetType().Name))
    };

    private sealed record CadFileMetaProjection(
        string PartFileName,
        long FileSizeBytes,
        byte[]? PreviewImagePng);

    private sealed record CadExportProjection(
        Guid Id,
        Guid ShaftPartId,
        bool IsGenerated,
        bool IsFakeCadUsed,
        string SolidWorksVersion,
        DateTimeOffset GeneratedAtUtc,
        string RebuildStatus,
        string RebuildLog,
        CadMassPropertyEntity? MassProperties,
        CadFileMetaProjection? FileMeta);

    private static Part MapPartToDomain(
        PartEntity entity,
        List<ShaftStepEntity> allSteps,
        Dictionary<Guid, CadExportProjection> cadExports)
    {
        if (entity is ShaftPartEntity se)
        {
            var steps = allSteps
                .Where(s => s.ShaftPartId == se.Id)
                .OrderBy(s => s.OrderIndex)
                .Select(s => new ShaftStep
                {
                    Id = s.Id,
                    OrderIndex = s.OrderIndex,
                    Name = s.Name,
                    DiameterMm = s.DiameterMm,
                    LengthMm = s.LengthMm,
                    Purpose = Enum.TryParse<StepPurpose>(s.Purpose, out var sp) ? sp : StepPurpose.FreeEnd,
                    Features = s.Features.Select(MapFeatureToDomain).ToList()
                }).ToList();

            CadGenerationSummary? cadSummary = null;
            if (cadExports.TryGetValue(se.Id, out var cad))
            {
                cadSummary = new CadGenerationSummary
                {
                    ExportId = cad.Id,
                    IsGenerated = cad.IsGenerated,
                    IsFakeCadUsed = cad.IsFakeCadUsed,
                    SolidWorksVersion = cad.SolidWorksVersion,
                    GeneratedAtUtc = cad.GeneratedAtUtc,
                    RebuildStatus = cad.RebuildStatus,
                    RebuildLog = cad.RebuildLog,
                    MassKg = cad.MassProperties?.MassKg ?? 0,
                    VolumeMm3 = cad.MassProperties?.VolumeMm3 ?? 0,
                    SurfaceAreaMm2 = cad.MassProperties?.SurfaceAreaMm2 ?? 0,
                    CenterOfMassXMm = cad.MassProperties?.CenterOfMassXMm ?? 0,
                    AxialMomentOfInertiaKgM2 = cad.MassProperties?.AxialMomentOfInertiaKgM2 ?? 0,
                    PartFileName = cad.FileMeta?.PartFileName,
                    FileSizeBytes = cad.FileMeta?.FileSizeBytes ?? 0,
                    PreviewImagePng = cad.FileMeta?.PreviewImagePng
                };
            }

            return new ShaftPart
            {
                Id = se.Id,
                Name = se.Name,
                PartNumber = se.PartNumber,
                Description = se.Description,
                Quantity = se.Quantity,
                UnitMassKg = se.UnitMassKg,
                Material = new MaterialSpec(se.MaterialCode, se.MaterialName, se.AllowableShearStressMpa, se.YieldStrengthMpa, se.DensityKgPerM3),
                TorqueNm = se.TorqueNm,
                BendingMomentNm = se.BendingMomentNm,
                Steps = steps,
                LastCadResult = cadSummary
            };
        }

        var st = (StandardPartEntity)entity;
        return new StandardPart
        {
            Id = st.Id,
            Name = st.Name,
            PartNumber = st.PartNumber,
            Description = st.Description,
            Quantity = st.Quantity,
            UnitMassKg = st.UnitMassKg,
            ComponentKind = Enum.TryParse<PartKind>(st.ComponentKind, out var pk) ? pk : PartKind.Bearing,
            MatingBoreDiameterMm = st.MatingBoreDiameterMm,
            MatingWidthMm = st.MatingWidthMm
        };
    }

    private static ShaftFeatureBase MapFeatureToDomain(ShaftFeatureEntity entity) => entity switch
    {
        KeywayFeatureEntity kw => new KeywayFeature
        {
            Id = kw.Id,
            StepId = kw.StepId,
            SwFeatureName = kw.SwFeatureName,
            WidthMm = kw.WidthMm,
            HeightMm = kw.HeightMm,
            ShaftDepthMm = kw.ShaftDepthMm,
            LengthMm = kw.LengthMm,
            OffsetFromStepStartMm = kw.OffsetFromStepStartMm
        },
        ChamferFeatureEntity ch => new ChamferFeature
        {
            Id = ch.Id,
            StepId = ch.StepId,
            SwFeatureName = ch.SwFeatureName,
            SizeMm = ch.SizeMm,
            AngleDegrees = ch.AngleDegrees,
            Side = (Core.Domain.Features.ChamferSide)(Enum.TryParse<Core.Domain.ChamferSide>(ch.Side, out var cs) ? cs : Core.Domain.ChamferSide.Left)
        },
        FilletFeatureEntity fl => new FilletFeature
        {
            Id = fl.Id,
            StepId = fl.StepId,
            SwFeatureName = fl.SwFeatureName,
            RadiusMm = fl.RadiusMm,
            Side = (Core.Domain.Features.FilletSide)(Enum.TryParse<Core.Domain.FilletSide>(fl.Side, out var fs) ? fs : Core.Domain.FilletSide.RightTransition)
        },
        _ => throw new NotSupportedException(string.Format(Resources.ErrFmt_UnsupportedFeatureEntity, entity.GetType().Name))
    };
}