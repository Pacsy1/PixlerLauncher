using System.Text.Json;
using Pixler.Core.Services;

namespace Pixler.Core.Instances;

public interface IInstanceStore
{
    Task<IReadOnlyList<MinecraftInstance>> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(IReadOnlyList<MinecraftInstance> instances, CancellationToken cancellationToken = default);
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
}
