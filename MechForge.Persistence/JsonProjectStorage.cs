using MechForge.Persistence.Properties;
using System.Text.Json;
using System.Text.Json.Serialization;
using MechForge.Core.Contracts;
using MechForge.Core.Domain;
using MechForge.Core.Storage;

namespace MechForge.Persistence;

/// <summary>
/// Atomic JSON file storage (writes to .tmp and moves over target to avoid partial writes).
/// </summary>
public sealed class JsonProjectStorage : IProjectStorage
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private string? _currentPath;

    public string Description => Resources.JsonStorageDescription;
    public string? CurrentPath => _currentPath;

    public async Task SaveAsync(ProjectDto project, string? path = null, CancellationToken cancellationToken = default)
    {
        var target = path ?? _currentPath ?? throw new ArgumentException(Resources.Err_SavePathRequired, nameof(path));
        var full = Path.GetFullPath(target);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        var tempPath = $"{full}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, project, Options, cancellationToken);
            }

            File.Move(tempPath, full, overwrite: true);
            _currentPath = full;
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    public async Task<ProjectDto?> LoadAsync(string? path = null, CancellationToken cancellationToken = default)
    {
        var target = path ?? _currentPath ?? throw new ArgumentException(Resources.Err_LoadPathRequired, nameof(path));
        await using var stream = File.OpenRead(target);
        var dto = await JsonSerializer.DeserializeAsync<ProjectDto>(stream, Options, cancellationToken);
        if (dto is null || dto.SchemaVersion != 1 || dto.Project is null)
            throw new InvalidDataException(Resources.Err_InvalidJsonProject);

        _currentPath = Path.GetFullPath(target);
        return dto;
    }

    public async Task<byte[]?> LoadCadPartBinaryAsync(Guid shaftPartId, CancellationToken cancellationToken = default)
    {
        if (_currentPath is null || !File.Exists(_currentPath))
            return null;

        var dto = await LoadAsync(_currentPath, cancellationToken);
        var shaft = dto?.Project.Mechanisms
            .SelectMany(m => m.Assemblies)
            .SelectMany(a => a.Parts)
            .OfType<ShaftPart>()
            .FirstOrDefault(s => s.Id == shaftPartId);

        if (shaft is null)
            return null;

        var json = JsonSerializer.Serialize(shaft, Options);
        return System.Text.Encoding.UTF8.GetBytes(json);
    }
}
