using MechForge.Persistence.Properties;
using Microsoft.EntityFrameworkCore;
using MechForge.Persistence.Entities;

namespace MechForge.Persistence;

public sealed class MechForgeDbContext(DbContextOptions<MechForgeDbContext> options) : DbContext(options)
{
    public DbSet<ProjectEntity> Projects => Set<ProjectEntity>();
    public DbSet<MechanismEntity> Mechanisms => Set<MechanismEntity>();
    public DbSet<MechanismConnectionEntity> MechanismConnections => Set<MechanismConnectionEntity>();
    public DbSet<SubAssemblyEntity> SubAssemblies => Set<SubAssemblyEntity>();
    public DbSet<PartEntity> Parts => Set<PartEntity>();
    public DbSet<ShaftStepEntity> ShaftSteps => Set<ShaftStepEntity>();
    public DbSet<ShaftFeatureEntity> ShaftFeatures => Set<ShaftFeatureEntity>();
    public DbSet<CadExportEntity> CadExports => Set<CadExportEntity>();
    public DbSet<CadMassPropertyEntity> CadMassProperties => Set<CadMassPropertyEntity>();
    public DbSet<CadFileEntity> CadFiles => Set<CadFileEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProjectEntity>(e =>
        {
            e.ToTable(Resources.Table_Projects);
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.ModifiedAt);
        });

        modelBuilder.Entity<MechanismEntity>(e =>
        {
            e.ToTable(Resources.Table_Mechanisms);
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Project).WithMany(p => p.Mechanisms).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MechanismConnectionEntity>(e =>
        {
            e.ToTable(Resources.Table_MechanismConnections);
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Project).WithMany(p => p.Connections).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SubAssemblyEntity>(e =>
        {
            e.ToTable(Resources.Table_SubAssemblies);
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Mechanism).WithMany(m => m.Assemblies).HasForeignKey(x => x.MechanismId).OnDelete(DeleteBehavior.Cascade);
        });

        // TPH mapping for Parts (ShaftPartEntity vs StandardPartEntity)
        modelBuilder.Entity<PartEntity>(e =>
        {
            e.ToTable(Resources.Table_Parts);
            e.HasKey(x => x.Id);
            e.HasDiscriminator<string>(Resources.Col_PartDiscriminator)
                .HasValue<ShaftPartEntity>(Resources.Disc_Shaft)
                .HasValue<StandardPartEntity>(Resources.Disc_Standard);
            e.HasOne(x => x.SubAssembly).WithMany(s => s.Parts).HasForeignKey(x => x.SubAssemblyId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ShaftStepEntity>(e =>
        {
            e.ToTable(Resources.Table_ShaftSteps);
            e.HasKey(x => x.Id);
            e.HasOne(x => x.ShaftPart).WithMany(s => s.Steps).HasForeignKey(x => x.ShaftPartId).OnDelete(DeleteBehavior.Cascade);
        });

        // TPH mapping for ShaftFeatures (Keyway, Chamfer, Fillet)
        modelBuilder.Entity<ShaftFeatureEntity>(e =>
        {
            e.ToTable(Resources.Table_ShaftFeatures);
            e.HasKey(x => x.Id);
            e.HasDiscriminator<string>(Resources.Col_FeatureType)
                .HasValue<KeywayFeatureEntity>(Resources.Disc_Keyway)
                .HasValue<ChamferFeatureEntity>(Resources.Disc_Chamfer)
                .HasValue<FilletFeatureEntity>(Resources.Disc_Fillet);
            e.HasOne(x => x.Step).WithMany(s => s.Features).HasForeignKey(x => x.StepId).OnDelete(DeleteBehavior.Cascade);
        });

        // Split CAD output tables (1:0..1 chain)
        modelBuilder.Entity<CadExportEntity>(e =>
        {
            e.ToTable(Resources.Table_CadExports);
            e.HasKey(x => x.Id);
            e.HasOne(x => x.ShaftPart).WithOne(s => s.CadExport).HasForeignKey<CadExportEntity>(x => x.ShaftPartId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CadMassPropertyEntity>(e =>
        {
            e.ToTable(Resources.Table_CadMassProperties);
            e.HasKey(x => x.Id);
            e.HasOne(x => x.CadExport).WithOne(c => c.MassProperties).HasForeignKey<CadMassPropertyEntity>(x => x.CadExportId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CadFileEntity>(e =>
        {
            e.ToTable(Resources.Table_CadFiles);
            e.HasKey(x => x.Id);
            e.HasOne(x => x.CadExport).WithOne(c => c.CadFile).HasForeignKey<CadFileEntity>(x => x.CadExportId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
