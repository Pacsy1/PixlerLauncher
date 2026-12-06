using System.Text.Json;

namespace Pixler.Content;

public sealed class ModrinthClient : IContentClient
{
    private readonly HttpClient _http;
    private const string BaseUrl = "https://api.modrinth.com/v2";

    public ModrinthClient(HttpClient http)
    {
        _http = http;
    }

    public ContentSource Source => ContentSource.Modrinth;

    public async Task<ContentSearchResult> SearchAsync(ContentSearchQuery query, CancellationToken cancellationToken = default)
    {
        var facets = new List<List<string>>();
        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            // Query text is handled by the query parameter; facets only narrow type/version/loader.
        }

        facets.Add([$"project_type:{ContentMapping.ModrinthType(query.Kind)}"]);

        if (!string.IsNullOrWhiteSpace(query.GameVersion))
        {
            facets.Add([$"versions:{query.GameVersion}"]);
        }

        var loader = ContentMapping.NormalizeLoader(query.Loader);
        if (!string.IsNullOrWhiteSpace(loader) && query.Kind is ContentKind.Mod or ContentKind.Modpack)
        {
            facets.Add([$"categories:{loader}"]);
        }

        var parameters = new List<string>
        {
            "query=" + Uri.EscapeDataString(query.Text ?? string.Empty),
            "limit=" + Math.Clamp(query.Limit, 1, 50),
            "offset=" + Math.Max(0, query.Offset),
            "index=" + Uri.EscapeDataString(MapIndex(query.Sort)),
            "facets=" + Uri.EscapeDataString(JsonSerializer.Serialize(facets)),
        };

        using var response = await _http.GetAsync($"{BaseUrl}/search?{string.Join('&', parameters)}", cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        var root = document.RootElement;

        var items = new List<ContentProject>();
        if (root.TryGetProperty("hits", out var hits) && hits.ValueKind == JsonValueKind.Array)
        {
            foreach (var hit in hits.EnumerateArray())
            {
                items.Add(new ContentProject(
                    Id: ContentMapping.StringOrNull(hit, "project_id") ?? string.Empty,
                    Slug: ContentMapping.StringOrNull(hit, "slug") ?? string.Empty,
                    Name: ContentMapping.StringOrNull(hit, "title") ?? "Untitled",
                    Author: ContentMapping.StringOrNull(hit, "author") ?? "Unknown",
                    Description: ContentMapping.StringOrNull(hit, "description") ?? string.Empty,
                    IconUrl: ContentMapping.StringOrNull(hit, "icon_url"),
                    Downloads: ContentMapping.LongOrZero(hit, "downloads"),
                    Source: ContentSource.Modrinth,
                    Kind: ContentMapping.FromModrinthType(ContentMapping.StringOrNull(hit, "project_type")),
                    Categories: ContentMapping.StringArray(hit, "categories"),
                    Versions: ContentMapping.StringArray(hit, "versions")));
            }
        }

        var total = root.TryGetProperty("total_hits", out var totalElement) && totalElement.TryGetInt32(out var value)
            ? value
            : items.Count;
        return new ContentSearchResult(items, total);
    }

    public async Task<IReadOnlyList<ContentVersion>> GetVersionsAsync(ContentProject project, string? gameVersion = null, string? loader = null, CancellationToken cancellationToken = default)
    {
        var parameters = new List<string>();
        if (!string.IsNullOrWhiteSpace(gameVersion))
        {
            parameters.Add("game_versions=" + Uri.EscapeDataString(JsonSerializer.Serialize(new[] { gameVersion })));
        }

        var normalizedLoader = ContentMapping.NormalizeLoader(loader);
        if (!string.IsNullOrWhiteSpace(normalizedLoader))
        {
            parameters.Add("loaders=" + Uri.EscapeDataString(JsonSerializer.Serialize(new[] { normalizedLoader })));
        }

        var suffix = parameters.Count > 0 ? "?" + string.Join('&', parameters) : string.Empty;
        using var response = await _http.GetAsync($"{BaseUrl}/project/{Uri.EscapeDataString(project.Id)}/version{suffix}", cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return ParseVersions(document.RootElement, project.Kind, project.Id);
    }

    public async Task<ContentVersion?> GetVersionAsync(string versionId, CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync($"{BaseUrl}/version/{Uri.EscapeDataString(versionId)}", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return ParseVersion(document.RootElement, ContentKind.Mod, null);
    }

    private static IReadOnlyList<ContentVersion> ParseVersions(JsonElement root, ContentKind kind, string? projectId)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var results = new List<ContentVersion>();
        foreach (var element in root.EnumerateArray())
        {
            if (ParseVersion(element, kind, projectId) is { } version)
            {
                results.Add(version);
            }
        }

        return results;
    }

    private static ContentVersion? ParseVersion(JsonElement element, ContentKind kind, string? projectId)
    {
        var id = ContentMapping.StringOrNull(element, "id");
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var files = element.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array
            ? filesElement.EnumerateArray().ToList()
            : [];
        var primary = files.FirstOrDefault(f => f.TryGetProperty("primary", out var p) && p.ValueKind == JsonValueKind.True);
        if (primary.ValueKind != JsonValueKind.Object)
        {
            primary = files.FirstOrDefault();
        }

        if (primary.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var hash = primary.TryGetProperty("hashes", out var hashes) ? hashes : default;
        var dependencies = new List<ContentDependency>();
        if (element.TryGetProperty("dependencies", out var deps) && deps.ValueKind == JsonValueKind.Array)
        {
            foreach (var dep in deps.EnumerateArray())
            {
                dependencies.Add(new ContentDependency(
                    ContentMapping.StringOrNull(dep, "project_id") ?? string.Empty,
                    ContentMapping.StringOrNull(dep, "version_id") ?? string.Empty,
                    ContentMapping.StringOrNull(dep, "dependency_type") ?? "optional",
                    ContentMapping.StringOrNull(dep, "file_name")));
            }
        }

        return new ContentVersion(
            Id: id,
            ProjectId: projectId ?? ContentMapping.StringOrNull(element, "project_id") ?? string.Empty,
            Name: ContentMapping.StringOrNull(element, "name") ?? id,
            VersionNumber: ContentMapping.StringOrNull(element, "version_number") ?? id,
            GameVersions: ContentMapping.StringArray(element, "game_versions"),
            Loaders: ContentMapping.StringArray(element, "loaders"),
            FileUrl: ContentMapping.StringOrNull(primary, "url") ?? string.Empty,
            FileName: ContentMapping.StringOrNull(primary, "filename") ?? id + ".jar",
            FileSize: ContentMapping.LongOrZero(primary, "size"),
            Sha1: hash.ValueKind == JsonValueKind.Object ? ContentMapping.StringOrNull(hash, "sha1") : null,
            Sha512: hash.ValueKind == JsonValueKind.Object ? ContentMapping.StringOrNull(hash, "sha512") : null,
            Source: ContentSource.Modrinth,
            Kind: kind,
            Dependencies: dependencies,
            Changelog: ContentMapping.StringOrNull(element, "changelog"));
    }

    private static string MapIndex(string sort) => sort.ToLowerInvariant() switch
    {
        "downloads" => "downloads",
        "newest" => "newest",
        "updated" => "updated",
        "follows" => "follows",
        _ => "relevance",
    };
}
