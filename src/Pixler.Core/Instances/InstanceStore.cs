using System.Text.Json;
using Pixler.Core.Services;

namespace Pixler.Core.Instances;

public interface IInstanceStore
{
    Task<IReadOnlyList<MinecraftInstance>> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(IReadOnlyList<MinecraftInstance> instances, CancellationToken cancellationToken = default);

    /// <summary>Absolute game directory for an instance (created on demand by callers).</summary>
    string GetGameDirectory(string instanceId);

    /// <summary>Deletes an instance folder recursively.</summary>
    Task DeleteInstanceDataAsync(string instanceId, CancellationToken cancellationToken = default);
}

public sealed class InstanceStore : IInstanceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IAppPaths _paths;

    public InstanceStore(IAppPaths paths)
    {
        _paths = paths;
    }

    private string InstancesIndexPath => Path.Combine(_paths.InstancesDirectory, "instances.json");

    public string GetGameDirectory(string instanceId)
    {
        var safe = string.IsNullOrWhiteSpace(instanceId) ? Guid.NewGuid().ToString("N") : instanceId;
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(invalid, '_');
        }

        return Path.Combine(_paths.InstancesDirectory, safe);
    }

    public async Task<IReadOnlyList<MinecraftInstance>> LoadAsync(CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();
        if (!File.Exists(InstancesIndexPath))
        {
            return [];
        }

        await using var stream = File.OpenRead(InstancesIndexPath);
        var instances = await JsonSerializer.DeserializeAsync<List<MinecraftInstance>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
        return (instances ?? [])
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.CreatedAt)
            .ToList();
    }

    public async Task SaveAsync(IReadOnlyList<MinecraftInstance> instances, CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();
        var tempPath = InstancesIndexPath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, instances, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(tempPath, InstancesIndexPath, overwrite: true);
    }

    public Task DeleteInstanceDataAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        var directory = GetGameDirectory(instanceId);
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        return Task.CompletedTask;
    }
}
