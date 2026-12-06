using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Pixler.Core.Config;
using Pixler.Core.Downloads;
using Pixler.Core.Game;
using Pixler.Core.Instances;
using Pixler.Core.Java;
using Pixler.Core.Services;

namespace Pixler.Core.Launch;

public sealed record LaunchIdentity(string Username, string Uuid, string AccessToken, string UserType, string? Xuid = null);

public sealed record LaunchOptions(
    string? ServerAddress = null,
    int? ServerPort = null,
    bool Demo = false);

public enum LaunchStage
{
    Preparing,
    ResolvingVersion,
    Java,
    Libraries,
    Assets,
    Starting,
    Running,
    Stopped,
    Failed,
}

public sealed record LaunchProgress(LaunchStage Stage, string Message, double Fraction, long CompletedBytes = 0, long TotalBytes = 0);

public sealed record LaunchExitInfo(string InstanceId, int ExitCode, TimeSpan Duration);

public interface ILauncherService
{
    bool IsRunning { get; }
    string? RunningInstanceId { get; }
    event EventHandler<LaunchProgress>? ProgressChanged;
    event EventHandler<string>? OutputReceived;
    event EventHandler<LaunchExitInfo>? Exited;

    Task LaunchAsync(
        MinecraftInstance instance,
        LaunchIdentity identity,
        JavaConfig javaConfig,
        NetworkConfig networkConfig,
        LaunchOptions options,
        IProgress<LaunchProgress> progress,
        CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);
}

public sealed class LauncherService : ILauncherService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly IAppPaths _paths;
    private readonly IInstanceStore _instanceStore;
    private readonly IVersionService _versions;
    private readonly IJavaService _java;
    private readonly HttpClient _http;
    private readonly ILogger<LauncherService>? _logger;

    private Process? _process;

    public LauncherService(
        IAppPaths paths,
        IInstanceStore instanceStore,
        IVersionService versions,
        IJavaService java,
        HttpClient http,
        ILogger<LauncherService>? logger = null)
    {
        _paths = paths;
        _instanceStore = instanceStore;
        _versions = versions;
        _java = java;
        _http = http;
        _logger = logger;
    }

    public bool IsRunning => _process is { HasExited: false };
    public string? RunningInstanceId { get; private set; }

    public event EventHandler<LaunchProgress>? ProgressChanged;
    public event EventHandler<string>? OutputReceived;
    public event EventHandler<LaunchExitInfo>? Exited;

    private string CacheRoot => _paths.CacheDirectory;
    private string LibrariesRoot => Path.Combine(CacheRoot, "libraries");
    private string AssetsRoot => Path.Combine(CacheRoot, "assets");
    private string VersionsRoot => Path.Combine(CacheRoot, "versions");
    private string NativesRoot => Path.Combine(CacheRoot, "natives");

    public async Task LaunchAsync(
        MinecraftInstance instance,
        LaunchIdentity identity,
        JavaConfig javaConfig,
        NetworkConfig networkConfig,
        LaunchOptions options,
        IProgress<LaunchProgress> progress,
        CancellationToken cancellationToken = default)
    {
        if (IsRunning)
        {
            throw new InvalidOperationException("A game is already running. Stop it before launching another instance.");
        }

        var gameDirectory = _instanceStore.GetGameDirectory(instance.Id);
        EnsureGameDirectories(gameDirectory);

        void Report(LaunchStage stage, string message, double fraction)
        {
            var value = new LaunchProgress(stage, message, Math.Clamp(fraction, 0, 1));
            progress.Report(value);
            ProgressChanged?.Invoke(this, value);
        }

        try
        {
            Report(LaunchStage.Preparing, "Preparing instance...", 0.01);

            var baseVersion = await _versions.GetVersionAsync(instance.MinecraftVersion, cancellationToken).ConfigureAwait(false);
            var launchProfile = await ResolveLoaderProfileAsync(instance, baseVersion, cancellationToken).ConfigureAwait(false);
            var version = launchProfile.Detail;

            Report(LaunchStage.ResolvingVersion, $"Resolved Minecraft {baseVersion.Id}", 0.04);

            var javaMajor = baseVersion.JavaVersion?.MajorVersion ?? 8;
            var javaProgress = new Progress<JavaRuntimeProgress>(p =>
                Report(LaunchStage.Java, p.Message, 0.04 + (p.Fraction * 0.10)));
            var javaPath = instance.JavaPath;
            var java = await _java.ResolveAsync(javaMajor, javaPath, javaConfig, javaProgress, cancellationToken).ConfigureAwait(false)
                       ?? throw new InvalidOperationException(
                           $"Java {javaMajor} is required for this version. Enable automatic Java downloads or select a Java runtime in Settings.");

            Report(LaunchStage.Java, $"Using {java.DisplayName}", 0.14);

            var clientJar = Path.Combine(VersionsRoot, baseVersion.Id, "client.jar");
            if (baseVersion.Downloads.Client is { } client)
            {
                var clientProgress = new Progress<DownloadProgress>(p =>
                    Report(LaunchStage.ResolvingVersion, "Downloading Minecraft client...", 0.14 + (p.Fraction * 0.04)));
                await DownloadUtil.DownloadFileAsync(_http, client.Url, clientJar, client.Sha1, clientProgress, cancellationToken).ConfigureAwait(false);
            }
            else if (!File.Exists(clientJar))
            {
                throw new InvalidOperationException($"Minecraft {baseVersion.Id} does not provide a client download.");
            }

            var classpath = new List<string>();
            var nativesDirectory = Path.Combine(NativesRoot, $"{baseVersion.Id}-{instance.Id}");
            Directory.CreateDirectory(nativesDirectory);
            var libraryFiles = new List<(string Url, string Destination, string? Sha1, long Size)>();
            var nativeFiles = new List<(string Url, string Destination, string? Sha1, long Size)>();

            CollectLibraries(baseVersion.Libraries, libraryFiles, nativeFiles, classpath, nativesDirectory);

            if (launchProfile.LoaderLibraries.Count > 0)
            {
                CollectLibraries(launchProfile.LoaderLibraries, libraryFiles, nativeFiles, classpath, nativesDirectory);
            }

            if (File.Exists(clientJar) && !classpath.Contains(clientJar, StringComparer.OrdinalIgnoreCase))
            {
                classpath.Insert(0, clientJar);
            }

            var libraryProgress = new Progress<DownloadProgress>(p =>
                Report(LaunchStage.Libraries, "Downloading libraries...", 0.18 + (p.Fraction * 0.14)));
            var expectedLibraryBytes = libraryFiles.Sum(f => f.Size) + nativeFiles.Sum(f => f.Size);
            var libraryDownload = new CombinedProgress(libraryProgress, expectedLibraryBytes);
            await DownloadUtil.DownloadManyAsync(
                _http,
                libraryFiles.Concat(nativeFiles).Select(f => (f.Url, f.Destination, f.Sha1)),
                Math.Max(1, networkConfig.MaxParallelDownloads),
                libraryDownload,
                cancellationToken).ConfigureAwait(false);

            ExtractNatives(nativeFiles, nativesDirectory);

            Report(LaunchStage.Libraries, "Libraries ready", 0.33);

            var assetsProgress = new Progress<DownloadProgress>(p =>
                Report(LaunchStage.Assets, "Downloading game assets...", 0.33 + (p.Fraction * 0.55)));
            var assetsIndexPath = await DownloadAssetsAsync(baseVersion, assetsProgress, networkConfig, cancellationToken).ConfigureAwait(false);

            Report(LaunchStage.Assets, "Assets ready", 0.90);

            var classpathValue = string.Join(Path.PathSeparator, classpath.Where(File.Exists));
            var replacements = BuildReplacements(instance, baseVersion, version, identity, gameDirectory, nativesDirectory, classpathValue, assetsIndexPath, options);

            var jvmArguments = BuildJvmArguments(version, baseVersion, replacements, javaConfig, nativesDirectory, classpathValue);
            var gameArguments = BuildGameArguments(version, baseVersion, replacements, options);

            if (!string.IsNullOrWhiteSpace(instance.JvmArgs))
            {
                jvmArguments.InsertRange(0, Tokenize(instance.JvmArgs));
            }

            Report(LaunchStage.Starting, "Starting Minecraft...", 0.94);

            var logDirectory = Path.Combine(gameDirectory, "logs");
            Directory.CreateDirectory(logDirectory);
            var logPath = Path.Combine(logDirectory, "pixler-launch.log");

            var args = new List<string>(jvmArguments);
            if (string.IsNullOrWhiteSpace(version.MainClass))
            {
                throw new InvalidOperationException("The launch profile has no main class.");
            }

            args.Add(version.MainClass);
            args.AddRange(gameArguments);

            var startInfo = new ProcessStartInfo
            {
                FileName = java.ExecutablePath,
                WorkingDirectory = gameDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var argument in args)
            {
                startInfo.ArgumentList.Add(argument);
            }

            var startedAt = Stopwatch.StartNew();
            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            var outputGate = new object();

            void WriteLine(string line)
            {
                lock (outputGate)
                {
                    try
                    {
                        File.AppendAllText(logPath, line + Environment.NewLine);
                    }
                    catch
                    {
                        // logging must never break the game
                    }
                }

                OutputReceived?.Invoke(this, line);
            }

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    WriteLine(e.Data);
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    WriteLine(e.Data);
                }
            };
            process.Exited += (_, _) =>
            {
                startedAt.Stop();
                var exitCode = -1;
                try
                {
                    exitCode = process.ExitCode;
                }
                catch
                {
                    // ignore
                }

                var wasRunning = ReferenceEquals(_process, process);
                if (wasRunning)
                {
                    _process = null;
                    RunningInstanceId = null;
                }

                var exit = new LaunchExitInfo(instance.Id, exitCode, startedAt.Elapsed);
                ProgressChanged?.Invoke(this, new LaunchProgress(LaunchStage.Stopped, "Minecraft closed", 1));
                Exited?.Invoke(this, exit);
                process.Dispose();
            };

            WriteLine($"--- Pixler launch {DateTimeOffset.Now:O} ---");
            WriteLine($"Instance: {instance.Name} ({instance.Id})");
            WriteLine($"Minecraft: {baseVersion.Id}; loader: {instance.Loader} {instance.LoaderVersion}");
            WriteLine($"Java: {java.ExecutePathForLog()}");
            WriteLine($"Game directory: {gameDirectory}");
            WriteLine($"Command: {java.ExecutablePath} {string.Join(' ', args.Select(QuoteForLog))}");

            if (!process.Start())
            {
                throw new InvalidOperationException("Minecraft could not be started.");
            }

            _process = process;
            RunningInstanceId = instance.Id;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            Report(LaunchStage.Running, "Minecraft is running", 1);
        }
        catch (OperationCanceledException)
        {
            Report(LaunchStage.Stopped, "Launch cancelled", 0);
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Launch failed for instance {Instance}", instance.Name);
            Report(LaunchStage.Failed, ex.Message, 0);
            throw;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        var process = _process;
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Stopping Minecraft failed");
        }
    }

    private sealed record LoaderProfile(VersionDetail Detail, List<VersionLibrary> LoaderLibraries);

    private async Task<LoaderProfile> ResolveLoaderProfileAsync(MinecraftInstance instance, VersionDetail baseVersion, CancellationToken cancellationToken)
    {
        var loader = (instance.Loader ?? "Vanilla").Trim();
        if (loader.Equals("Vanilla", StringComparison.OrdinalIgnoreCase) || loader.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            return new LoaderProfile(baseVersion, []);
        }

        string metaUrl;
        if (loader.Equals("Fabric", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(instance.LoaderVersion))
            {
                instance.LoaderVersion = await GetLatestFabricLoaderAsync(baseVersion.Id, "https://meta.fabricmc.net/v2/versions/loader/", cancellationToken).ConfigureAwait(false);
            }

            metaUrl = $"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(baseVersion.Id)}/{Uri.EscapeDataString(instance.LoaderVersion!)}/profile/json";
        }
        else if (loader.Equals("Quilt", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(instance.LoaderVersion))
            {
                instance.LoaderVersion = await GetLatestFabricLoaderAsync(baseVersion.Id, "https://meta.quiltmc.org/v3/versions/loader/", cancellationToken).ConfigureAwait(false);
            }

            metaUrl = $"https://meta.quiltmc.org/v3/versions/loader/{Uri.EscapeDataString(baseVersion.Id)}/{Uri.EscapeDataString(instance.LoaderVersion!)}/profile/json";
        }
        else
        {
            throw new NotSupportedException(
                $"{loader} instances are not supported yet. Create a Vanilla, Fabric, or Quilt instance to launch this version.");
        }

        using var response = await _http.GetAsync(metaUrl, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var profile = await JsonSerializer.DeserializeAsync<VersionDetail>(stream, JsonOptions, cancellationToken).ConfigureAwait(false)
                      ?? throw new InvalidOperationException("The mod loader profile could not be read.");

        profile.AssetIndex = baseVersion.AssetIndex;
        profile.Assets = baseVersion.Assets;
        profile.Downloads = baseVersion.Downloads;
        profile.JavaVersion = baseVersion.JavaVersion;
        profile.Type = baseVersion.Type;

        // Combine loader-declared arguments with the vanilla ones.
        profile.Arguments ??= new VersionArguments();
        if (baseVersion.Arguments is { } baseArgs)
        {
            if (baseArgs.Game is { Count: > 0 })
            {
                profile.Arguments.Game = [.. profile.Arguments.Game ?? [], .. baseArgs.Game];
            }

            if (baseArgs.Jvm is { Count: > 0 })
            {
                profile.Arguments.Jvm = [.. profile.Arguments.Jvm ?? [], .. baseArgs.Jvm];
            }
        }

        if (string.IsNullOrWhiteSpace(profile.MainClass))
        {
            profile.MainClass = baseVersion.MainClass;
        }

        profile.MinecraftArguments ??= baseVersion.MinecraftArguments;
        return new LoaderProfile(profile, profile.Libraries);
    }

    private async Task<string> GetLatestFabricLoaderAsync(string minecraftVersion, string rootUrl, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(rootUrl + Uri.EscapeDataString(minecraftVersion), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0)
        {
            throw new InvalidOperationException($"No mod loader builds are available for Minecraft {minecraftVersion}.");
        }

        string? fallback = null;
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            if (!entry.TryGetProperty("loader", out var loader) || !loader.TryGetProperty("version", out var version))
            {
                continue;
            }

            var value = version.GetString();
            fallback ??= value;
            if (loader.TryGetProperty("stable", out var stable) && stable.GetBoolean() && value is not null)
            {
                return value;
            }
        }

        return fallback ?? throw new InvalidOperationException($"No mod loader build was found for Minecraft {minecraftVersion}.");
    }

    private void CollectLibraries(IEnumerable<VersionLibrary> libraries, List<(string, string, string?, long)> files, List<(string, string, string?, long)> natives, List<string> classpath, string nativesDirectory)
    {
        var osName = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        var arch = Environment.Is64BitProcess ? "64" : "32";

        foreach (var library in libraries)
        {
            if (!RulesAllow(library.Rules))
            {
                continue;
            }

            var artifact = library.Downloads?.Artifact;
            if (artifact is not null && !string.IsNullOrWhiteSpace(artifact.Url))
            {
                var path = string.IsNullOrWhiteSpace(artifact.Path) ? MavenPath(library.Name) : artifact.Path;
                var destination = Path.Combine(LibrariesRoot, path);
                files.Add((artifact.Url, destination, artifact.Sha1, artifact.Size));
                classpath.Add(destination);
            }

            if (library.Natives is null || !library.Natives.TryGetValue(osName, out var classifierTemplate))
            {
                continue;
            }

            var classifier = classifierTemplate.Replace("${arch}", arch, StringComparison.Ordinal);
            if (library.Downloads?.Classifiers is null ||
                !library.Downloads.Classifiers.TryGetValue(classifier, out var nativeArtifact) ||
                string.IsNullOrWhiteSpace(nativeArtifact.Url))
            {
                continue;
            }

            var nativePath = string.IsNullOrWhiteSpace(nativeArtifact.Path)
                ? MavenPath(library.Name, classifier)
                : nativeArtifact.Path;
            natives.Add((nativeArtifact.Url, Path.Combine(LibrariesRoot, nativePath), nativeArtifact.Sha1, nativeArtifact.Size));
        }
    }

    private static void ExtractNatives(IEnumerable<(string Url, string Destination, string? Sha1, long Size)> natives, string nativesDirectory)
    {
        foreach (var native in natives)
        {
            if (!File.Exists(native.Destination))
            {
                continue;
            }

            try
            {
                using var archive = ZipFile.OpenRead(native.Destination);
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name) ||
                        entry.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var destination = Path.Combine(nativesDirectory, entry.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);
                }
            }
            catch (InvalidDataException)
            {
                // Not a zip; skip.
            }
        }
    }

    private async Task<string> DownloadAssetsAsync(VersionDetail version, IProgress<DownloadProgress>? progress, NetworkConfig networkConfig, CancellationToken cancellationToken)
    {
        var indexDirectory = Path.Combine(AssetsRoot, "indexes");
        var objectsDirectory = Path.Combine(AssetsRoot, "objects");
        Directory.CreateDirectory(indexDirectory);
        Directory.CreateDirectory(objectsDirectory);

        var indexId = string.IsNullOrWhiteSpace(version.AssetIndex.Id) ? version.Assets : version.AssetIndex.Id;
        var indexPath = Path.Combine(indexDirectory, indexId + ".json");

        if (!string.IsNullOrWhiteSpace(version.AssetIndex.Url))
        {
            await DownloadUtil.DownloadFileAsync(_http, version.AssetIndex.Url, indexPath, version.AssetIndex.Sha1, null, cancellationToken).ConfigureAwait(false);
        }

        if (!File.Exists(indexPath))
        {
            return indexPath;
        }

        await using var stream = File.OpenRead(indexPath);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!document.RootElement.TryGetProperty("objects", out var objects))
        {
            return indexPath;
        }

        var files = new List<(string Url, string Destination, string? Sha1)>();
        foreach (var entry in objects.EnumerateObject())
        {
            if (!entry.Value.TryGetProperty("hash", out var hashElement))
            {
                continue;
            }

            var hash = hashElement.GetString();
            if (string.IsNullOrWhiteSpace(hash) || hash.Length < 2)
            {
                continue;
            }

            var destination = Path.Combine(objectsDirectory, hash[..2], hash);
            files.Add(($"https://resources.download.minecraft.net/{hash[..2]}/{hash}", destination, hash));
        }

        if (files.Count > 0)
        {
            await DownloadUtil.DownloadManyAsync(
                _http,
                files,
                Math.Max(4, networkConfig.MaxParallelDownloads * 2),
                progress,
                cancellationToken).ConfigureAwait(false);
        }

        return indexPath;
    }

    private static Dictionary<string, string> BuildReplacements(
        MinecraftInstance instance,
        VersionDetail baseVersion,
        VersionDetail version,
        LaunchIdentity identity,
        string gameDirectory,
        string nativesDirectory,
        string classpath,
        string assetsIndexPath,
        LaunchOptions options)
    {
        var assetsRoot = Path.GetDirectoryName(Path.GetDirectoryName(assetsIndexPath)) ?? string.Empty;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["${auth_player_name}"] = identity.Username,
            ["${version_name}"] = baseVersion.Id,
            ["${game_directory}"] = gameDirectory,
            ["${assets_root}"] = assetsRoot,
            ["${game_assets}"] = Path.Combine(assetsRoot, "virtual", "legacy"),
            ["${assets_index_name}"] = string.IsNullOrWhiteSpace(baseVersion.Assets) ? baseVersion.AssetIndex.Id : baseVersion.Assets,
            ["${auth_uuid}"] = identity.Uuid,
            ["${auth_access_token}"] = identity.AccessToken,
            ["${auth_session}"] = identity.AccessToken,
            ["${user_type}"] = identity.UserType,
            ["${version_type}"] = baseVersion.Type,
            ["${user_properties}"] = "{}",
            ["${clientid}"] = string.Empty,
            ["${auth_xuid}"] = identity.Xuid ?? string.Empty,
            ["${natives_directory}"] = nativesDirectory,
            ["${launcher_name}"] = "PixlerLauncher",
            ["${launcher_version}"] = "0.1.0",
            ["${classpath}"] = classpath,
            ["${classpath_separator}"] = Path.PathSeparator.ToString(),
            ["${library_directory}"] = Path.Combine(Path.GetPathRoot(gameDirectory) ?? string.Empty, "libraries"),
            ["${resolution_width}"] = "1280",
            ["${resolution_height}"] = "720",
            ["${primary_jar}"] = string.Empty,
        };
    }

    private static List<string> BuildJvmArguments(VersionDetail version, VersionDetail baseVersion, Dictionary<string, string> replacements, JavaConfig javaConfig, string nativesDirectory, string classpath)
    {
        var args = new List<string>
        {
            $"-Xms{javaConfig.MinMemoryMb}M",
            $"-Xmx{math_max(javaConfig.MaxMemoryMb, javaConfig.MinMemoryMb)}M",
            "-Dlog4j2.formatMsgNoLookups=true",
            $"-Djava.library.path={nativesDirectory}",
        };

        var featureArgs = CollectArguments(version.Arguments?.Jvm, features: new Dictionary<string, bool>());
        if (featureArgs.Count == 0)
        {
            featureArgs.Add("-cp");
            featureArgs.Add("${classpath}");
        }

        foreach (var argument in featureArgs)
        {
            var expanded = Replace(argument, replacements);
            if (expanded.Length == 0)
            {
                continue;
            }

            if (expanded is "-cp" or "-classpath" || args.Contains("-cp") || args.Contains("-classpath"))
            {
                if (expanded == "${classpath}")
                {
                    args.Add(classpath);
                    continue;
                }
            }

            args.Add(expanded);
        }

        return args;

        static int math_max(int a, int b) => Math.Max(a, b);
    }

    private static List<string> BuildGameArguments(VersionDetail version, VersionDetail baseVersion, Dictionary<string, string> replacements, LaunchOptions options)
    {
        var features = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["is_demo_user"] = options.Demo,
            ["has_custom_resolution"] = false,
            ["has_quick_plays_support"] = false,
            ["is_quick_play_singleplayer"] = false,
            ["is_quick_play_multiplayer"] = false,
            ["is_quick_play_realms"] = false,
        };

        var args = CollectArguments(version.Arguments?.Game, features);
        if (args.Count == 0 && !string.IsNullOrWhiteSpace(version.MinecraftArguments))
        {
            args.AddRange(Tokenize(version.MinecraftArguments));
        }

        var result = new List<string>();
        foreach (var argument in args)
        {
            var expanded = Replace(argument, replacements);
            if (expanded.Length > 0)
            {
                result.Add(expanded);
            }
        }

        if (!string.IsNullOrWhiteSpace(options.ServerAddress))
        {
            var (host, port) = SplitServer(options.ServerAddress, options.ServerPort);
            result.Add("--server");
            result.Add(host);
            result.Add("--port");
            result.Add(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return result;
    }

    private static List<string> CollectArguments(List<JsonElement>? entries, Dictionary<string, bool> features)
    {
        var result = new List<string>();
        if (entries is null)
        {
            return result;
        }

        foreach (var entry in entries)
        {
            if (entry.ValueKind == JsonValueKind.String)
            {
                var value = entry.GetString();
                if (!string.IsNullOrEmpty(value))
                {
                    result.Add(value);
                }

                continue;
            }

            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var rules = entry.TryGetProperty("rules", out var rulesElement)
                ? JsonSerializer.Deserialize<List<VersionRule>>(rulesElement.GetRawText())
                : null;
            if (!RulesAllow(rules, features))
            {
                continue;
            }

            if (!entry.TryGetProperty("value", out var valueElement))
            {
                continue;
            }

            if (valueElement.ValueKind == JsonValueKind.String)
            {
                var value = valueElement.GetString();
                if (!string.IsNullOrEmpty(value))
                {
                    result.Add(value);
                }
            }
            else if (valueElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in valueElement.EnumerateArray())
                {
                    var value = item.GetString();
                    if (!string.IsNullOrEmpty(value))
                    {
                        result.Add(value);
                    }
                }
            }
        }

        return result;
    }

    private static bool RulesAllow(List<VersionRule>? rules, Dictionary<string, bool>? features = null)
    {
        if (rules is null || rules.Count == 0)
        {
            return true;
        }

        var allowed = false;
        foreach (var rule in rules)
        {
            if (RuleMatches(rule, features))
            {
                allowed = string.Equals(rule.Action, "allow", StringComparison.OrdinalIgnoreCase);
            }
        }

        return allowed;
    }

    private static bool RuleMatches(VersionRule rule, Dictionary<string, bool>? features)
    {
        if (rule.Os is { } os)
        {
            if (!string.IsNullOrWhiteSpace(os.Name))
            {
                var current = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "osx" : "linux";
                if (!string.Equals(os.Name, current, StringComparison.OrdinalIgnoreCase) &&
                    !(os.Name.Equals("osx", StringComparison.OrdinalIgnoreCase) && OperatingSystem.IsMacOS()))
                {
                    return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(os.Arch))
            {
                var currentArch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
                {
                    System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
                    System.Runtime.InteropServices.Architecture.X86 => "x86",
                    _ => "x86_64",
                };
                var normalized = os.Arch.Equals("x86", StringComparison.OrdinalIgnoreCase) ? "x86" : os.Arch;
                if (!string.Equals(normalized, currentArch, StringComparison.OrdinalIgnoreCase) &&
                    !(os.Arch.Equals("x86_64", StringComparison.OrdinalIgnoreCase) && Environment.Is64BitProcess))
                {
                    return false;
                }
            }
        }

        if (rule.Features is { Count: > 0 })
        {
            foreach (var (key, expected) in rule.Features)
            {
                var actual = features is not null && features.TryGetValue(key, out var value) && value;
                if (actual != expected)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static string Replace(string value, IReadOnlyDictionary<string, string> replacements)
    {
        foreach (var (key, replacement) in replacements)
        {
            value = value.Replace(key, replacement, StringComparison.Ordinal);
        }

        return value;
    }

    private static string MavenPath(string name, string? classifier = null)
    {
        var parts = name.Split(':');
        if (parts.Length < 3)
        {
            return name.Replace(':', '/') + ".jar";
        }

        var group = parts[0].Replace('.', '/');
        var artifact = parts[1];
        var version = parts[2];
        var actualClassifier = parts.Length > 3 ? parts[3] : classifier;
        var fileName = string.IsNullOrWhiteSpace(actualClassifier)
            ? $"{artifact}-{version}.jar"
            : $"{artifact}-{version}-{actualClassifier}.jar";
        return Path.Combine(group, artifact, version, fileName);
    }

    private static List<string> Tokenize(string value)
    {
        var results = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        foreach (var character in value)
        {
            if (character == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(character) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    results.Add(current.ToString());
                    current.Clear();
                }

                continue;
            }

            current.Append(character);
        }

        if (current.Length > 0)
        {
            results.Add(current.ToString());
        }

        return results;
    }

    private static (string Host, int Port) SplitServer(string address, int? port)
    {
        if (port is > 0)
        {
            return (address, port.Value);
        }

        var colon = address.LastIndexOf(':');
        if (colon > 0 && int.TryParse(address[(colon + 1)..], out var parsed))
        {
            return (address[..colon], parsed);
        }

        return (address, 25565);
    }

    private static void EnsureGameDirectories(string gameDirectory)
    {
        foreach (var directory in new[] { "mods", "logs", "saves", "screenshots", "resourcepacks", "shaderpacks", "config" })
        {
            Directory.CreateDirectory(Path.Combine(gameDirectory, directory));
        }
    }

    private static string QuoteForLog(string value) => value.Contains(' ') ? $"\"{value}\"" : value;
}

/// <summary>Maps per-file progress from a batch download onto an expected total size.</summary>
internal sealed class CombinedProgress : IProgress<DownloadProgress>
{
    private readonly IProgress<DownloadProgress>? _inner;
    private readonly long _expected;
    private long _completed;

    public CombinedProgress(IProgress<DownloadProgress>? inner, long expected)
    {
        _inner = inner;
        _expected = expected;
    }

    public void Report(DownloadProgress value)
    {
        _completed = Math.Max(_completed, value.DownloadedBytes);
        var total = _expected > 0 ? Math.Max(_expected, _completed) : value.TotalBytes;
        _inner?.Report(new DownloadProgress(_completed, total, value.CurrentFile));
    }
}

internal static class JavaRuntimeLogExtensions
{
    public static string ExecutePathForLog(this JavaRuntime runtime) => $"{runtime.ExecutablePath} ({runtime.VersionText})";
}
