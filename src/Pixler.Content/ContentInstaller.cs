using System.IO.Compression;
using System.Text.Json;
using Pixler.Core.Downloads;
using Pixler.Core.Instances;
using Pixler.Core.Services;

namespace Pixler.Content;

public sealed record ModpackInfo(string Name, string MinecraftVersion, string Loader, string? LoaderVersion, string Summary);

public sealed record ContentInstallProgress(string Message, double Fraction);

public interface IContentInstaller
{
    Task<ModpackInfo?> ReadModpackInfoAsync(ContentProject project, ContentVersion version, CancellationToken cancellationToken = default);

    Task InstallAsync(
        ContentProject project,
        ContentVersion version,
        MinecraftInstance instance,
        IProgress<ContentInstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed class ContentInstaller : IContentInstaller
{
    private readonly IInstanceStore _instances;
    private readonly HttpClient _http;
    private readonly CurseForgeClient _curseForge;
    private readonly ModrinthClient _modrinth;

    public ContentInstaller(IInstanceStore instances, HttpClient http, CurseForgeClient curseForge, ModrinthClient modrinth)
    {
        _instances = instances;
        _http = http;
        _curseForge = curseForge;
        _modrinth = modrinth;
    }

    public async Task<ModpackInfo?> ReadModpackInfoAsync(ContentProject project, ContentVersion version, CancellationToken cancellationToken = default)
    {
        var temp = Path.Combine(Path.GetTempPath(), "pixler-pack-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            var url = await ResolveUrlAsync(version, cancellationToken).ConfigureAwait(false);
            if (url is null)
            {
                return null;
            }

            await DownloadUtil.DownloadFileAsync(_http, url, temp, version.Sha1, null, cancellationToken).ConfigureAwait(false);
            return ReadPackInfo(temp);
        }
        catch
        {
            return null;
        }
        finally
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch
            {
                // best effort
            }
        }
    }

    public async Task InstallAsync(
        ContentProject project,
        ContentVersion version,
        MinecraftInstance instance,
        IProgress<ContentInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var gameDirectory = _instances.GetGameDirectory(instance.Id);
        Directory.CreateDirectory(gameDirectory);

        progress?.Report(new ContentInstallProgress($"Preparing {project.Name}...", 0.01));
        var url = await ResolveUrlAsync(version, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new InvalidOperationException("The download URL could not be resolved. Check your CurseForge API key.");
        }

        if (version.Kind == ContentKind.Modpack)
        {
            await InstallPackAsync(project, version, url, instance, gameDirectory, progress, cancellationToken).ConfigureAwait(false);
            return;
        }

        var folder = Path.Combine(gameDirectory, ContentMapping.FolderFor(version.Kind));
        Directory.CreateDirectory(folder);
        var fileName = SanitizeFileName(version.FileName);
        var destination = Path.Combine(folder, fileName);

        var enabledTwin = destination + ".disabled";
        if (File.Exists(enabledTwin))
        {
            File.Delete(enabledTwin);
        }

        var download = new Progress<DownloadProgress>(p =>
            progress?.Report(new ContentInstallProgress($"Downloading {fileName}...", 0.1 + (p.Fraction * 0.85))));
        await DownloadUtil.DownloadFileAsync(_http, url, destination, version.Sha1, download, cancellationToken).ConfigureAwait(false);

        progress?.Report(new ContentInstallProgress($"{project.Name} installed.", 1));

        if (version.Source == ContentSource.Modrinth && version.Kind == ContentKind.Mod)
        {
            await InstallRequiredModrinthDependenciesAsync(version, folder, progress, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task InstallRequiredModrinthDependenciesAsync(ContentVersion version, string folder, IProgress<ContentInstallProgress>? progress, CancellationToken cancellationToken)
    {
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { version.Id };
        var pending = new Queue<ContentDependency>();
        foreach (var dependency in version.Dependencies.Where(d => d.Type is "required" or "embedded"))
        {
            pending.Enqueue(dependency);
        }

        var count = 0;
        while (pending.Count > 0 && count < 20)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dependency = pending.Dequeue();
            if (string.IsNullOrWhiteSpace(dependency.VersionId) || !installed.Add(dependency.VersionId))
            {
                continue;
            }

            var resolved = await _modrinth.GetVersionAsync(dependency.VersionId, cancellationToken).ConfigureAwait(false);
            if (resolved is null || string.IsNullOrWhiteSpace(resolved.FileUrl))
            {
                continue;
            }

            count++;
            var fileName = SanitizeFileName(resolved.FileName);
            var destination = Path.Combine(folder, fileName);
            var progressValue = Math.Min(0.98, 0.7 + (count * 0.02));
            progress?.Report(new ContentInstallProgress($"Installing dependency {fileName}...", progressValue));
            await DownloadUtil.DownloadFileAsync(_http, resolved.FileUrl, destination, resolved.Sha1, null, cancellationToken).ConfigureAwait(false);

            foreach (var nested in resolved.Dependencies.Where(d => d.Type is "required" or "embedded"))
            {
                pending.Enqueue(nested);
            }
        }
    }

    private async Task InstallPackAsync(
        ContentProject project,
        ContentVersion version,
        string url,
        MinecraftInstance instance,
        string gameDirectory,
        IProgress<ContentInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var temp = Path.Combine(Path.GetTempPath(), "pixler-pack-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            var download = new Progress<DownloadProgress>(p =>
                progress?.Report(new ContentInstallProgress($"Downloading {project.Name}...", p.Fraction * 0.15)));
            await DownloadUtil.DownloadFileAsync(_http, url, temp, version.Sha1, download, cancellationToken).ConfigureAwait(false);

            using var archive = ZipFile.OpenRead(temp);
            var modrinthEntry = archive.GetEntry("modrinth.index.json");
            if (modrinthEntry is not null)
            {
                await InstallMrpackAsync(archive, modrinthEntry, gameDirectory, progress, cancellationToken).ConfigureAwait(false);
                return;
            }

            var manifestEntry = archive.GetEntry("manifest.json");
            if (manifestEntry is not null)
            {
                await InstallCursePackAsync(archive, manifestEntry, gameDirectory, progress, cancellationToken).ConfigureAwait(false);
                return;
            }

            progress?.Report(new ContentInstallProgress("Extracting pack files...", 0.3));
            ExtractOverrides(archive, "overrides/", gameDirectory, progress, 0.3, 0.95);
            progress?.Report(new ContentInstallProgress($"{project.Name} extracted.", 1));
        }
        finally
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch
            {
                // best effort
            }
        }
    }

    private async Task InstallMrpackAsync(ZipArchive archive, ZipArchiveEntry indexEntry, string gameDirectory, IProgress<ContentInstallProgress>? progress, CancellationToken cancellationToken)
    {
        using var stream = indexEntry.Open();
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;

        var files = new List<(string Path, string Url, string? Sha1)>();
        if (root.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in filesElement.EnumerateArray())
            {
                var path = ContentMapping.StringOrNull(file, "path");
                if (string.IsNullOrWhiteSpace(path) ||
                    !file.TryGetProperty("downloads", out var downloads) ||
                    downloads.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var download = downloads.EnumerateArray().FirstOrDefault();
                if (download.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var url = download.GetString();
                if (string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                string? sha1 = null;
                if (file.TryGetProperty("hashes", out var hashes) && hashes.ValueKind == JsonValueKind.Object)
                {
                    sha1 = ContentMapping.StringOrNull(hashes, "sha1");
                }

                files.Add((path, url, sha1));
            }
        }

        var total = Math.Max(1, files.Count);
        for (var i = 0; i < files.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = files[i];
            var relative = SafeRelativePath(file.Path) ?? throw new InvalidOperationException("The modpack contains an unsafe file path.");
            var destination = Path.Combine(gameDirectory, relative);
            progress?.Report(new ContentInstallProgress($"Downloading {Path.GetFileName(destination)} ({i + 1}/{total})...", 0.15 + (0.6 * i / total)));
            await DownloadUtil.DownloadFileAsync(_http, file.Url, destination, file.Sha1, null, cancellationToken).ConfigureAwait(false);
        }

        ExtractOverrides(archive, "overrides/", gameDirectory, progress, 0.78, 0.98);
        ExtractOverrides(archive, "client-overrides/", gameDirectory, progress, 0.78, 0.98);
        progress?.Report(new ContentInstallProgress("Modpack installed.", 1));
    }

    private async Task InstallCursePackAsync(ZipArchive archive, ZipArchiveEntry manifestEntry, string gameDirectory, IProgress<ContentInstallProgress>? progress, CancellationToken cancellationToken)
    {
        using var stream = manifestEntry.Open();
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;

        var files = new List<(string ModId, string FileId)>();
        if (root.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in filesElement.EnumerateArray())
            {
                var modId = ContentMapping.LongOrZero(file, "projectID").ToString(System.Globalization.CultureInfo.InvariantCulture);
                var fileId = ContentMapping.LongOrZero(file, "fileID").ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (modId != "0" && fileId != "0")
                {
                    files.Add((modId, fileId));
                }
            }
        }

        var total = Math.Max(1, files.Count);
        for (var i = 0; i < files.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (modId, fileId) = files[i];
            var version = new ContentVersion(
                Id: fileId,
                ProjectId: modId,
                Name: fileId,
                VersionNumber: fileId,
                GameVersions: [],
                Loaders: [],
                FileUrl: string.Empty,
                FileName: $"{modId}-{fileId}.jar",
                FileSize: 0,
                Sha1: null,
                Sha512: null,
                Source: ContentSource.CurseForge,
                Kind: ContentKind.Mod,
                Dependencies: []);

            var url = await _curseForge.ResolveDownloadUrlAsync(version, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            progress?.Report(new ContentInstallProgress($"Downloading mod {i + 1}/{total}...", 0.15 + (0.6 * i / total)));
            await DownloadUtil.DownloadFileAsync(_http, url, Path.Combine(gameDirectory, "mods", $"{modId}-{fileId}.jar"), null, null, cancellationToken).ConfigureAwait(false);
        }

        ExtractOverrides(archive, "overrides/", gameDirectory, progress, 0.78, 0.98);
        progress?.Report(new ContentInstallProgress("Modpack installed.", 1));
    }

    private static void ExtractOverrides(ZipArchive archive, string prefix, string gameDirectory, IProgress<ContentInstallProgress>? progress, double start, double end)
    {
        var entries = archive.Entries.Where(e => e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(e.Name)).ToList();
        var total = Math.Max(1, entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var relative = SafeRelativePath(entry.FullName[prefix.Length..]);
            if (relative is null)
            {
                continue;
            }

            var destination = Path.Combine(gameDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
            progress?.Report(new ContentInstallProgress($"Extracting {entry.Name}...", start + ((end - start) * i / total)));
        }
    }

    private static ModpackInfo? ReadPackInfo(string path)
    {
        try
        {
            using var archive = ZipFile.OpenRead(path);
            var modrinthEntry = archive.GetEntry("modrinth.index.json");
            if (modrinthEntry is not null)
            {
                using var stream = modrinthEntry.Open();
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                var name = ContentMapping.StringOrNull(root, "name") ?? "Imported modpack";
                var dependencies = root.TryGetProperty("dependencies", out var deps) ? deps : default;
                var minecraft = dependencies.ValueKind == JsonValueKind.Object ? ContentMapping.StringOrNull(dependencies, "minecraft") ?? string.Empty : string.Empty;
                var (loader, loaderVersion) = ParseLoader(dependencies);
                var summary = ContentMapping.StringOrNull(root, "summary") ?? string.Empty;
                return new ModpackInfo(name, minecraft, loader, loaderVersion, summary);
            }

            var manifestEntry = archive.GetEntry("manifest.json");
            if (manifestEntry is not null)
            {
                using var stream = manifestEntry.Open();
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                var name = ContentMapping.StringOrNull(root, "name") ?? "Imported modpack";
                var minecraft = root.TryGetProperty("minecraft", out var mc) ? ContentMapping.StringOrNull(mc, "version") ?? string.Empty : string.Empty;
                var loader = "Vanilla";
                string? loaderVersion = null;
                if (root.TryGetProperty("minecraft", out var mcElement) &&
                    mcElement.TryGetProperty("modLoaders", out var loaders) &&
                    loaders.ValueKind == JsonValueKind.Array)
                {
                    var first = loaders.EnumerateArray().FirstOrDefault();
                    var id = ContentMapping.StringOrNull(first, "id") ?? string.Empty;
                    var dash = id.IndexOf('-');
                    if (dash > 0)
                    {
                        loader = id[..dash] switch
                        {
                            "forge" => "Forge",
                            "fabric" => "Fabric",
                            "quilt" => "Quilt",
                            "neoforge" => "NeoForge",
                            _ => "Vanilla",
                        };
                        loaderVersion = id[(dash + 1)..];
                    }
                }

                return new ModpackInfo(name, minecraft, loader, loaderVersion, string.Empty);
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static (string Loader, string? Version) ParseLoader(JsonElement dependencies)
    {
        if (dependencies.ValueKind != JsonValueKind.Object)
        {
            return ("Vanilla", null);
        }

        var fabric = ContentMapping.StringOrNull(dependencies, "fabric-loader");
        if (!string.IsNullOrWhiteSpace(fabric))
        {
            return ("Fabric", fabric);
        }

        var quilt = ContentMapping.StringOrNull(dependencies, "quilt-loader");
        if (!string.IsNullOrWhiteSpace(quilt))
        {
            return ("Quilt", quilt);
        }

        var forge = ContentMapping.StringOrNull(dependencies, "forge");
        if (!string.IsNullOrWhiteSpace(forge))
        {
            return ("Forge", forge);
        }

        var neoForge = ContentMapping.StringOrNull(dependencies, "neoforge");
        if (!string.IsNullOrWhiteSpace(neoForge))
        {
            return ("NeoForge", neoForge);
        }

        return ("Vanilla", null);
    }

    private async Task<string?> ResolveUrlAsync(ContentVersion version, CancellationToken cancellationToken)
    {
        if (version.Source == ContentSource.CurseForge)
        {
            return await _curseForge.ResolveDownloadUrlAsync(version, cancellationToken).ConfigureAwait(false);
        }

        return version.FileUrl;
    }

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName);
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        return string.IsNullOrWhiteSpace(name) ? "download.bin" : name;
    }

    private static string? SafeRelativePath(string relative)
    {
        var normalized = relative.Replace('\\', '/').TrimStart('/');
        if (normalized.Split('/').Any(part => part == ".."))
        {
            return null;
        }

        return normalized;
    }
}
