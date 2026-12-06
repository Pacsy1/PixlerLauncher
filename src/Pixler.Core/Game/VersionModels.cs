using System.Text.Json;
using System.Text.Json.Serialization;
using Pixler.Core.Services;

namespace Pixler.Core.Game;

public sealed class VersionManifest
{
    [JsonPropertyName("latest")]
    public LatestVersions Latest { get; set; } = new();

    [JsonPropertyName("versions")]
    public List<VersionManifestEntry> Versions { get; set; } = [];
}

public sealed class LatestVersions
{
    [JsonPropertyName("release")]
    public string Release { get; set; } = string.Empty;

    [JsonPropertyName("snapshot")]
    public string Snapshot { get; set; } = string.Empty;
}

public sealed class VersionManifestEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("time")]
    public DateTimeOffset Time { get; set; }

    [JsonPropertyName("releaseTime")]
    public DateTimeOffset ReleaseTime { get; set; }
}

public sealed class VersionDetail
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "release";

    [JsonPropertyName("mainClass")]
    public string MainClass { get; set; } = string.Empty;

    [JsonPropertyName("assets")]
    public string Assets { get; set; } = string.Empty;

    [JsonPropertyName("assetIndex")]
    public VersionAssetIndex AssetIndex { get; set; } = new();

    [JsonPropertyName("downloads")]
    public VersionDownloads Downloads { get; set; } = new();

    [JsonPropertyName("javaVersion")]
    public VersionJavaVersion? JavaVersion { get; set; }

    [JsonPropertyName("libraries")]
    public List<VersionLibrary> Libraries { get; set; } = [];

    [JsonPropertyName("arguments")]
    public VersionArguments? Arguments { get; set; }

    [JsonPropertyName("minecraftArguments")]
    public string? MinecraftArguments { get; set; }

    [JsonPropertyName("inheritsFrom")]
    public string? InheritsFrom { get; set; }
}

public sealed class VersionAssetIndex
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("sha1")]
    public string Sha1 { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("totalSize")]
    public long TotalSize { get; set; }
}

public sealed class VersionDownloads
{
    [JsonPropertyName("client")]
    public VersionDownload? Client { get; set; }

    [JsonPropertyName("server")]
    public VersionDownload? Server { get; set; }
}

public sealed class VersionDownload
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("sha1")]
    public string Sha1 { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }
}

public sealed class VersionJavaVersion
{
    [JsonPropertyName("component")]
    public string Component { get; set; } = string.Empty;

    [JsonPropertyName("majorVersion")]
    public int MajorVersion { get; set; }
}

public sealed class VersionLibrary
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("downloads")]
    public LibraryDownloads? Downloads { get; set; }

    [JsonPropertyName("natives")]
    public Dictionary<string, string>? Natives { get; set; }

    [JsonPropertyName("rules")]
    public List<VersionRule>? Rules { get; set; }

    [JsonPropertyName("extract")]
    public LibraryExtract? Extract { get; set; }
}

public sealed class LibraryDownloads
{
    [JsonPropertyName("artifact")]
    public LibraryArtifact? Artifact { get; set; }

    [JsonPropertyName("classifiers")]
    public Dictionary<string, LibraryArtifact>? Classifiers { get; set; }
}

public sealed class LibraryArtifact
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("sha1")]
    public string Sha1 { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
}

public sealed class LibraryExtract
{
    [JsonPropertyName("exclude")]
    public List<string>? Exclude { get; set; }
}

public sealed class VersionArguments
{
    [JsonPropertyName("game")]
    public List<JsonElement>? Game { get; set; }

    [JsonPropertyName("jvm")]
    public List<JsonElement>? Jvm { get; set; }
}

public sealed class VersionRule
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "allow";

    [JsonPropertyName("os")]
    public VersionRuleOs? Os { get; set; }

    [JsonPropertyName("features")]
    public Dictionary<string, bool>? Features { get; set; }
}

public sealed class VersionRuleOs
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("arch")]
    public string? Arch { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }
}

public interface IVersionService
{
    Task<VersionManifest> GetManifestAsync(bool forceRefresh = false, CancellationToken cancellationToken = default);

    Task<VersionDetail> GetVersionAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Returns the newest release and snapshot, or cached values while offline.</summary>
    Task<IReadOnlyList<VersionManifestEntry>> GetVersionsAsync(bool forceRefresh = false, CancellationToken cancellationToken = default);
}

public sealed class VersionService : IVersionService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly IAppPaths _paths;
    private readonly HttpClient _http;
    private VersionManifest? _manifest;

    public VersionService(IAppPaths paths, HttpClient http)
    {
        _paths = paths;
        _http = http;
    }

    private string ManifestCachePath => Path.Combine(_paths.CacheDirectory, "meta", "version_manifest_v2.json");
    private string VersionCacheDirectory => Path.Combine(_paths.CacheDirectory, "meta", "versions");

    public async Task<VersionManifest> GetManifestAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (_manifest is not null && !forceRefresh)
        {
            return _manifest;
        }

        var cachePath = ManifestCachePath;
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);

        if (!forceRefresh && File.Exists(cachePath) && DateTimeOffset.UtcNow - File.GetLastWriteTimeUtc(cachePath) < TimeSpan.FromHours(6))
        {
            try
            {
                await using var cached = File.OpenRead(cachePath);
                var manifest = await JsonSerializer.DeserializeAsync<VersionManifest>(cached, JsonOptions, cancellationToken).ConfigureAwait(false);
                if (manifest is { Versions.Count: > 0 })
                {
                    _manifest = manifest;
                    return manifest;
                }
            }
            catch (JsonException)
            {
                // fall through to network
            }
        }

        try
        {
            using var response = await _http.GetAsync("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json", cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var remote = await JsonSerializer.DeserializeAsync<VersionManifest>(stream, JsonOptions, cancellationToken).ConfigureAwait(false)
                         ?? throw new InvalidOperationException("The version manifest was empty.");

            await using (var file = File.Create(cachePath))
            {
                await JsonSerializer.SerializeAsync(file, remote, JsonOptions, cancellationToken).ConfigureAwait(false);
            }

            _manifest = remote;
            return remote;
        }
        catch when (File.Exists(cachePath))
        {
            await using var cached = File.OpenRead(cachePath);
            var manifest = await JsonSerializer.DeserializeAsync<VersionManifest>(cached, JsonOptions, cancellationToken).ConfigureAwait(false)
                           ?? throw new InvalidOperationException("Could not load the cached version manifest.");
            _manifest = manifest;
            return manifest;
        }
    }

    public async Task<IReadOnlyList<VersionManifestEntry>> GetVersionsAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        var manifest = await GetManifestAsync(forceRefresh, cancellationToken).ConfigureAwait(false);
        return manifest.Versions;
    }

    public async Task<VersionDetail> GetVersionAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("A Minecraft version id is required.", nameof(id));
        }

        Directory.CreateDirectory(VersionCacheDirectory);
        var cachePath = Path.Combine(VersionCacheDirectory, id + ".json");

        if (File.Exists(cachePath))
        {
            try
            {
                await using var cached = File.OpenRead(cachePath);
                var detail = await JsonSerializer.DeserializeAsync<VersionDetail>(cached, JsonOptions, cancellationToken).ConfigureAwait(false);
                if (detail is not null)
                {
                    return detail;
                }
            }
            catch (JsonException)
            {
                // re-download below
            }
        }

        var manifest = await GetManifestAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var entry = manifest.Versions.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"Minecraft version '{id}' was not found.");

        using var response = await _http.GetAsync(entry.Url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var downloaded = await JsonSerializer.DeserializeAsync<VersionDetail>(stream, JsonOptions, cancellationToken).ConfigureAwait(false)
                         ?? throw new InvalidOperationException($"Version '{id}' could not be read.");

        await using (var file = File.Create(cachePath))
        {
            await JsonSerializer.SerializeAsync(file, downloaded, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        return downloaded;
    }
}
