using System.Text.Json;
using Pixler.Core.Config;

namespace Pixler.Content;

public sealed class CurseForgeApiKeyException : Exception
{
    public CurseForgeApiKeyException(string message) : base(message)
    {
    }
}

public sealed class CurseForgeClient : IContentClient
{
    private readonly HttpClient _http;
    private readonly IConfigService _config;
    private const string BaseUrl = "https://api.curseforge.com/v1";

    public CurseForgeClient(HttpClient http, IConfigService config)
    {
        _http = http;
        _config = config;
    }

    public ContentSource Source => ContentSource.CurseForge;

    public static bool HasKey(IConfigService config) => !string.IsNullOrWhiteSpace(config.Current.Network.CurseForgeApiKey);

    public async Task<ContentSearchResult> SearchAsync(ContentSearchQuery query, CancellationToken cancellationToken = default)
    {
        var key = GetKey();
        var parameters = new List<string>
        {
            "gameId=432",
            "searchFilter=" + Uri.EscapeDataString(query.Text ?? string.Empty),
            "classId=" + ContentMapping.CurseForgeClassId(query.Kind),
            "sortField=" + MapSortField(query.Sort),
            "sortOrder=desc",
            "pageSize=" + Math.Clamp(query.Limit, 1, 50),
            "index=" + Math.Max(0, query.Offset),
        };

        if (!string.IsNullOrWhiteSpace(query.GameVersion))
        {
            parameters.Add("gameVersion=" + Uri.EscapeDataString(query.GameVersion));
        }

        var loader = ContentMapping.CurseForgeLoader(query.Loader);
        if (loader > 0 && query.Kind is ContentKind.Mod or ContentKind.Modpack)
        {
            parameters.Add("modLoaderType=" + loader);
        }

        using var response = await SendAsync($"{BaseUrl}/mods/search?{string.Join('&', parameters)}", key, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        var root = document.RootElement;

        var items = new List<ContentProject>();
        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in data.EnumerateArray())
            {
                var classId = element.TryGetProperty("classId", out var classElement) ? classElement.GetInt32() : 6;
                var categories = element.TryGetProperty("categories", out var categoriesElement) && categoriesElement.ValueKind == JsonValueKind.Array
                    ? categoriesElement.EnumerateArray().Select(c => ContentMapping.StringOrNull(c, "name") ?? string.Empty).Where(c => c.Length > 0).ToList()
                    : [];
                var versions = element.TryGetProperty("latestFilesIndexes", out var indexesElement) && indexesElement.ValueKind == JsonValueKind.Array
                    ? indexesElement.EnumerateArray().Select(i => ContentMapping.StringOrNull(i, "gameVersion") ?? string.Empty).Where(v => v.Length > 0).Distinct().ToList()
                    : [];

                items.Add(new ContentProject(
                    Id: ContentMapping.LongOrZero(element, "id").ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Slug: ContentMapping.StringOrNull(element, "slug") ?? string.Empty,
                    Name: ContentMapping.StringOrNull(element, "name") ?? "Untitled",
                    Author: ParseAuthor(element),
                    Description: ContentMapping.StringOrNull(element, "summary") ?? string.Empty,
                    IconUrl: ParseLogo(element),
                    Downloads: ContentMapping.LongOrZero(element, "downloadCount"),
                    Source: ContentSource.CurseForge,
                    Kind: ContentMapping.FromCurseForgeClassId(classId),
                    Categories: categories,
                    Versions: versions));
            }
        }

        var total = root.TryGetProperty("pagination", out var pagination) &&
                    pagination.TryGetProperty("totalCount", out var totalElement) &&
                    totalElement.TryGetInt32(out var totalValue)
            ? totalValue
            : items.Count;
        return new ContentSearchResult(items, total);
    }

    public async Task<IReadOnlyList<ContentVersion>> GetVersionsAsync(ContentProject project, string? gameVersion = null, string? loader = null, CancellationToken cancellationToken = default)
    {
        var key = GetKey();
        var parameters = new List<string> { "pageSize=50" };
        if (!string.IsNullOrWhiteSpace(gameVersion))
        {
            parameters.Add("gameVersion=" + Uri.EscapeDataString(gameVersion));
        }

        var loaderId = ContentMapping.CurseForgeLoader(loader);
        if (loaderId > 0)
        {
            parameters.Add("modLoaderType=" + loaderId);
        }

        using var response = await SendAsync($"{BaseUrl}/mods/{Uri.EscapeDataString(project.Id)}/files?{string.Join('&', parameters)}", key, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var results = new List<ContentVersion>();
        foreach (var element in data.EnumerateArray())
        {
            var fileId = ContentMapping.LongOrZero(element, "id").ToString(System.Globalization.CultureInfo.InvariantCulture);
            var fileUrl = ContentMapping.StringOrNull(element, "downloadUrl");
            var hashes = element.TryGetProperty("hashes", out var hashesElement) && hashesElement.ValueKind == JsonValueKind.Array
                ? hashesElement
                : default;
            var sha1 = default(string);
            if (hashes.ValueKind == JsonValueKind.Array)
            {
                foreach (var hash in hashes.EnumerateArray())
                {
                    var algo = ContentMapping.LongOrZero(hash, "algo");
                    if (algo == 1)
                    {
                        sha1 = ContentMapping.StringOrNull(hash, "value");
                    }
                }
            }

            var dependencies = new List<ContentDependency>();
            if (element.TryGetProperty("dependencies", out var deps) && deps.ValueKind == JsonValueKind.Array)
            {
                foreach (var dep in deps.EnumerateArray())
                {
                    dependencies.Add(new ContentDependency(
                        ContentMapping.LongOrZero(dep, "modId").ToString(System.Globalization.CultureInfo.InvariantCulture),
                        string.Empty,
                        ContentMapping.LongOrZero(dep, "relationType").ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }

            var version = new ContentVersion(
                Id: fileId,
                ProjectId: project.Id,
                Name: ContentMapping.StringOrNull(element, "displayName") ?? ContentMapping.StringOrNull(element, "fileName") ?? fileId,
                VersionNumber: ContentMapping.StringOrNull(element, "displayName") ?? fileId,
                GameVersions: ContentMapping.StringArray(element, "gameVersions"),
                Loaders: LoaderNames(ContentMapping.StringArray(element, "gameVersions")),
                FileUrl: fileUrl ?? string.Empty,
                FileName: ContentMapping.StringOrNull(element, "fileName") ?? fileId + ".jar",
                FileSize: ContentMapping.LongOrZero(element, "fileLength"),
                Sha1: sha1,
                Sha512: null,
                Source: ContentSource.CurseForge,
                Kind: project.Kind,
                Dependencies: dependencies,
                DownloadUrl: fileUrl);

            if (version.IsCompatible(gameVersion, loader))
            {
                results.Add(version);
            }
        }

        return results;
    }

    public async Task<string?> ResolveDownloadUrlAsync(ContentVersion version, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(version.DownloadUrl))
        {
            return version.DownloadUrl;
        }

        var key = GetKey();
        using var response = await SendAsync(
            $"{BaseUrl}/mods/{Uri.EscapeDataString(version.ProjectId)}/files/{Uri.EscapeDataString(version.Id)}/download-url",
            key,
            cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return document.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.String
            ? data.GetString()
            : null;
    }

    private static int MapSortField(string? sort) => sort?.ToLowerInvariant() switch
    {
        "downloads" => 6,
        "newest" => 11,
        "updated" => 3,
        _ => 2,
    };

    private string GetKey()
    {
        var key = _config.Current.Network.CurseForgeApiKey;
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new CurseForgeApiKeyException(
                "CurseForge search needs a free API key. Add one in Settings, Network, or choose Modrinth.");
        }

        return key.Trim();
    }

    private async Task<HttpResponseMessage> SendAsync(string url, string apiKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("x-api-key", apiKey);
        request.Headers.Add("Accept", "application/json");
        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            throw new CurseForgeApiKeyException("CurseForge rejected the API key. Check it in Settings, Network.");
        }

        response.EnsureSuccessStatusCode();
        return response;
    }

    private static string ParseAuthor(JsonElement element)
    {
        if (element.TryGetProperty("authors", out var authors) && authors.ValueKind == JsonValueKind.Array)
        {
            var first = authors.EnumerateArray().FirstOrDefault();
            if (first.ValueKind == JsonValueKind.Object)
            {
                return ContentMapping.StringOrNull(first, "name") ?? "Unknown";
            }
        }

        return "Unknown";
    }

    private static string? ParseLogo(JsonElement element)
    {
        if (!element.TryGetProperty("logo", out var logo) || logo.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return ContentMapping.StringOrNull(logo, "thumbnailUrl") ?? ContentMapping.StringOrNull(logo, "url");
    }

    private static List<string> LoaderNames(IReadOnlyList<string> gameVersions)
    {
        var loaders = new List<string>();
        foreach (var value in gameVersions)
        {
            var normalized = value.ToLowerInvariant();
            if (normalized is "forge" or "fabric" or "quilt" or "neoforge")
            {
                loaders.Add(normalized);
            }
        }

        return loaders;
    }
}
