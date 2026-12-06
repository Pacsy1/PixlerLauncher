using System.Globalization;
using System.Text.Json;

namespace Pixler.Content;

public enum ContentSource
{
    Modrinth,
    CurseForge,
}

public enum ContentKind
{
    Mod,
    Modpack,
    ResourcePack,
    Shader,
    DataPack,
}

public sealed record ContentSearchQuery(
    string Text,
    ContentKind Kind,
    string? GameVersion = null,
    string? Loader = null,
    int Offset = 0,
    int Limit = 20,
    string Sort = "relevance",
    bool IncludeSnapshots = false);

public sealed record ContentProject(
    string Id,
    string Slug,
    string Name,
    string Author,
    string Description,
    string? IconUrl,
    long Downloads,
    ContentSource Source,
    ContentKind Kind,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Versions)
{
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();

    public string DownloadText => Downloads >= 1_000_000
        ? $"{Downloads / 1_000_000d:0.#}M downloads"
        : Downloads >= 1_000
            ? $"{Downloads / 1_000d:0.#}K downloads"
            : $"{Downloads} downloads";
}

public sealed record ContentDependency(string ProjectId, string VersionId, string Type, string? FileName = null);

public sealed record ContentVersion(
    string Id,
    string ProjectId,
    string Name,
    string VersionNumber,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<string> Loaders,
    string FileUrl,
    string FileName,
    long FileSize,
    string? Sha1,
    string? Sha512,
    ContentSource Source,
    ContentKind Kind,
    IReadOnlyList<ContentDependency> Dependencies,
    string? Changelog = null,
    string? DownloadUrl = null)
{
    public bool IsCompatible(string? gameVersion, string? loader)
    {
        if (!string.IsNullOrWhiteSpace(gameVersion) &&
            GameVersions.Count > 0 &&
            !GameVersions.Contains(gameVersion, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(loader) &&
            Loaders.Count > 0 &&
            !Loaders.Contains(loader, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }
}

public sealed record ContentSearchResult(IReadOnlyList<ContentProject> Items, int Total);

public sealed record ContentDownloadProgress(string Message, double Fraction);

public interface IContentClient
{
    ContentSource Source { get; }

    Task<ContentSearchResult> SearchAsync(ContentSearchQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentVersion>> GetVersionsAsync(ContentProject project, string? gameVersion = null, string? loader = null, CancellationToken cancellationToken = default);
}

public static class ContentMapping
{
    public static string ModrinthType(ContentKind kind) => kind switch
    {
        ContentKind.Mod => "mod",
        ContentKind.Modpack => "modpack",
        ContentKind.ResourcePack => "resourcepack",
        ContentKind.Shader => "shader",
        ContentKind.DataPack => "datapack",
        _ => "mod",
    };

    public static ContentKind FromModrinthType(string? type) => type switch
    {
        "modpack" => ContentKind.Modpack,
        "resourcepack" => ContentKind.ResourcePack,
        "shader" => ContentKind.Shader,
        "datapack" => ContentKind.DataPack,
        _ => ContentKind.Mod,
    };

    public static int CurseForgeClassId(ContentKind kind) => kind switch
    {
        ContentKind.Modpack => 4471,
        ContentKind.ResourcePack => 12,
        ContentKind.Shader => 6945,
        ContentKind.DataPack => 6552,
        _ => 6,
    };

    public static ContentKind FromCurseForgeClassId(int classId) => classId switch
    {
        4471 => ContentKind.Modpack,
        12 => ContentKind.ResourcePack,
        6945 => ContentKind.Shader,
        6552 => ContentKind.DataPack,
        _ => ContentKind.Mod,
    };

    public static int CurseForgeLoader(string? loader) => (loader ?? string.Empty).ToLowerInvariant() switch
    {
        "forge" => 1,
        "fabric" => 4,
        "quilt" => 5,
        "neoforge" => 6,
        _ => 0,
    };

    public static string? NormalizeLoader(string? loader) => (loader ?? string.Empty).ToLowerInvariant() switch
    {
        "fabric" => "fabric",
        "quilt" => "quilt",
        "forge" => "forge",
        "neoforge" => "neoforge",
        "vanilla" => null,
        _ => string.IsNullOrWhiteSpace(loader) ? null : loader.ToLowerInvariant(),
    };

    public static string FolderFor(ContentKind kind) => kind switch
    {
        ContentKind.ResourcePack => "resourcepacks",
        ContentKind.Shader => "shaderpacks",
        ContentKind.DataPack => "datapacks",
        _ => "mods",
    };

    public static string FormatBytes(long bytes) => bytes switch
    {
        >= 1_000_000_000 => $"{bytes / 1_000_000_000d:0.#} GB",
        >= 1_000_000 => $"{bytes / 1_000_000d:0.#} MB",
        >= 1_000 => $"{bytes / 1_000d:0.#} KB",
        _ => $"{bytes} B",
    };

    internal static string? StringOrNull(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    internal static long LongOrZero(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
    }

    internal static IReadOnlyList<string> StringArray(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(v => v.ValueKind == JsonValueKind.String)
            .Select(v => v.GetString() ?? string.Empty)
            .Where(v => v.Length > 0)
            .ToList();
    }

    internal static string FormatNumber(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
