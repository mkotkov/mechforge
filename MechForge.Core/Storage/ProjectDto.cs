using MechForge.Core.Domain;

namespace MechForge.Core.Storage;

public sealed class ProjectDto
{
    public int SchemaVersion { get; set; } = 1;
    public MechanicalProject Project { get; set; } = new();

    public static ProjectDto FromDomain(MechanicalProject project) => new()
    {
        SchemaVersion = 1,
        Project = project
    };

    public MechanicalProject ToDomain() => Project;
}
