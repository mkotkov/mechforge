using MechForge.Tests.Properties;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MechForge.Cad;
using MechForge.Core.Domain;
using MechForge.Core.Storage;
using MechForge.Persistence;
using Xunit;

namespace MechForge.Tests;

public sealed class CadAndPersistenceTests
{
    private sealed class TestDbFactory(DbContextOptions<MechForgeDbContext> options) : IDbContextFactory<MechForgeDbContext>
    {
        public MechForgeDbContext CreateDbContext() => new(options);
        public Task<MechForgeDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new MechForgeDbContext(options));
    }

    [Fact]
    public async Task FakeCadService_GeneratesMassPropertiesPngAndBinaryPayload()
    {
        var shaft = ShaftTemplates.CreateInputShaftTemplate();
        var cad = new FakeCadService();

        var result = await cad.BuildShaftAsync(shaft);

        Assert.True(result.Success);
        Assert.True(result.IsFakeCad);
        Assert.True(result.MassKg > 1.5);
        Assert.NotNull(result.PartFileBinary);
        Assert.NotEmpty(result.PartFileBinary);
        Assert.NotNull(result.PreviewImagePng);
        // Verify PNG magic signature (89 50 4E 47)
        Assert.Equal(0x89, result.PreviewImagePng[0]);
        Assert.Equal(0x50, result.PreviewImagePng[1]);
        Assert.Equal(0x4E, result.PreviewImagePng[2]);
        Assert.Equal(0x47, result.PreviewImagePng[3]);
    }

    [Fact]
    public async Task EfCoreProjectStorage_PersistsNormalizedHierarchyTphFeaturesAndLazyCadBlob()
    {
        await using var connection = new SqliteConnection(Resources.SqliteInMemoryConnection);
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<MechForgeDbContext>()
            .UseSqlite(connection)
            .Options;

        var factory = new TestDbFactory(options);
        await using (var setupDb = await factory.CreateDbContextAsync())
        {
            await setupDb.Database.EnsureCreatedAsync();
        }

        var storage = new EfCoreProjectStorage(factory);
        var project = MechanicalProject.CreateDemo();
        var shaft = project.Mechanisms[1].Assemblies[0].Parts.OfType<ShaftPart>().First();

        var cadResult = await new FakeCadService().BuildShaftAsync(shaft);
        shaft.LastCadResult = new CadGenerationSummary
        {
            IsGenerated = true,
            IsFakeCadUsed = true,
            SolidWorksVersion = cadResult.CadVersion,
            RebuildStatus = cadResult.RebuildStatus,
            MassKg = cadResult.MassKg,
            VolumeMm3 = cadResult.VolumeMm3,
            SurfaceAreaMm2 = cadResult.SurfaceAreaMm2,
            CenterOfMassXMm = cadResult.CenterOfMassXMm,
            AxialMomentOfInertiaKgM2 = cadResult.AxialMomentOfInertiaKgM2,
            PartFileName = cadResult.PartFileName,
            FileSizeBytes = cadResult.PartFileBinary!.LongLength,
            PreviewImagePng = cadResult.PreviewImagePng
        };
        storage.StageCadBinary(shaft.Id, cadResult.PartFileBinary);

        await storage.SaveAsync(ProjectDto.FromDomain(project));

        // Load into fresh storage instance to verify DB round-trip
        var freshStorage = new EfCoreProjectStorage(factory);
        var loadedDto = await freshStorage.LoadAsync();

        Assert.NotNull(loadedDto);
        Assert.Equal(project.Name, loadedDto!.Project.Name);
        Assert.Single(loadedDto.Project.Connections);
        var loadedShaft = loadedDto.Project.Mechanisms[1].Assemblies[0].Parts.OfType<ShaftPart>().First();
        Assert.Equal(shaft.Steps.Count, loadedShaft.Steps.Count);
        Assert.NotNull(loadedShaft.LastCadResult);
        Assert.Equal(cadResult.MassKg, loadedShaft.LastCadResult!.MassKg);

        // Verify lazy BLOB retrieval
        var loadedBlob = await freshStorage.LoadCadPartBinaryAsync(loadedShaft.Id);
        Assert.NotNull(loadedBlob);
        Assert.Equal(cadResult.PartFileBinary.Length, loadedBlob!.Length);
    }

    [Fact]
    public async Task JsonProjectStorage_RoundTripsPolymorphicProjectAtomically()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), string.Format(Resources.Fmt_TempTestJson, Guid.NewGuid()));
        try
        {
            var storage = new JsonProjectStorage();
            var project = MechanicalProject.CreateDemo();

            await storage.SaveAsync(ProjectDto.FromDomain(project), tempFile);
            var loaded = await storage.LoadAsync(tempFile);

            Assert.NotNull(loaded);
            Assert.Equal(project.Mechanisms.Count, loaded!.Project.Mechanisms.Count);
            Assert.Single(loaded.Project.Connections);
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }
}
