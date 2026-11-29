using MechForge.Core.Analysis;
using MechForge.Core.Domain;
using MechForge.Core.Storage;

namespace MechForge.Core.Contracts;

public interface ICalculatable<out TResult>
{
    TResult Calculate();
}

public interface IProjectStorage
{
    string Description { get; }
    Task SaveAsync(ProjectDto project, string? path = null, CancellationToken cancellationToken = default);
    Task<ProjectDto?> LoadAsync(string? path = null, CancellationToken cancellationToken = default);
    Task<byte[]?> LoadCadPartBinaryAsync(Guid shaftPartId, CancellationToken cancellationToken = default);
}

public interface ICadService
{
    string ServiceName { get; }
    bool IsCadAvailable();
    Task<CadGenerationResult> BuildShaftAsync(
        ShaftPart shaft,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface IFileDialogService
{
    string? PickSaveFile(string filter, string defaultFileName);
    string? PickOpenFile(string filter);
}

public interface IRepository<T> where T : class
{
    void Add(T item);
    bool Remove(T item);
    IReadOnlyCollection<T> GetAll();
}
