using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Pixler.Core.Config;
using Pixler.Core.Downloads;
using Pixler.Core.Services;

namespace Pixler.Core.Java;

public sealed record JavaRuntime(string ExecutablePath, int MajorVersion, string VersionText, bool IsManaged)
{
    public string DisplayName => $"Java {MajorVersion} ({VersionText})";
}

public sealed record JavaRuntimeProgress(string Message, double Fraction);

public interface IJavaService
{
    Task<IReadOnlyList<JavaRuntime>> DetectAsync(CancellationToken cancellationToken = default);

    Task<JavaRuntime?> ResolveAsync(int requiredMajor, string? instanceJavaPath, JavaConfig config, IProgress<JavaRuntimeProgress>? progress, CancellationToken cancellationToken = default);

    Task<JavaRuntime> DownloadAsync(int majorVersion, IProgress<JavaRuntimeProgress>? progress, CancellationToken cancellationToken = default);
}

public sealed partial class JavaService : IJavaService
{
    private readonly IAppPaths _paths;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private IReadOnlyList<JavaRuntime>? _cache;

    public JavaService(IAppPaths paths, HttpClient http)
    {
        _paths = paths;
        _http = http;
    }

    private string ManagedJavaDirectory => Path.Combine(_paths.CacheDirectory, "java");

    public async Task<IReadOnlyList<JavaRuntime>> DetectAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_cache is not null)
            {
                return _cache;
            }
        }

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (Directory.Exists(path))
            {
                var exe = FindJavaExecutable(path);
                if (exe is not null)
                {
                    candidates.Add(exe);
                }
            }
            else if (File.Exists(path))
            {
                candidates.Add(path);
            }
        }

        AddCandidate(Environment.GetEnvironmentVariable("JAVA_HOME"));
        AddCandidate(FindOnPath());
        AddCandidate(Path.Combine(ManagedJavaDirectory, "current"));

        foreach (var root in CommonJavaRoots())
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            try
            {
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    AddCandidate(directory);
                }
            }
            catch (UnauthorizedAccessException)
            {
                // ignore unreadable directories
            }
        }

        var results = new List<JavaRuntime>();
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var runtime = await TryInspectAsync(candidate, cancellationToken).ConfigureAwait(false);
            if (runtime is not null)
            {
                results.Add(runtime);
            }
        }

        var ordered = results
            .GroupBy(r => r.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(r => r.MajorVersion)
            .ThenBy(r => r.ExecutablePath)
            .ToList();

        lock (_gate)
        {
            _cache = ordered;
        }

        return ordered;
    }

    public async Task<JavaRuntime?> ResolveAsync(int requiredMajor, string? instanceJavaPath, JavaConfig config, IProgress<JavaRuntimeProgress>? progress, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(instanceJavaPath) && File.Exists(instanceJavaPath))
        {
            var custom = await TryInspectAsync(instanceJavaPath, cancellationToken).ConfigureAwait(false);
            if (custom is not null && custom.MajorVersion >= requiredMajor)
            {
                return custom;
            }
        }

        if (!string.IsNullOrWhiteSpace(config.CustomJavaPath) && File.Exists(config.CustomJavaPath))
        {
            var configured = await TryInspectAsync(config.CustomJavaPath, cancellationToken).ConfigureAwait(false);
            if (configured is not null && configured.MajorVersion >= requiredMajor)
            {
                return configured;
            }
        }

        var detected = await DetectAsync(cancellationToken).ConfigureAwait(false);
        var match = detected
            .Where(r => r.MajorVersion >= requiredMajor)
            .OrderBy(r => r.MajorVersion)
            .FirstOrDefault();
        if (match is not null)
        {
            return match;
        }

        if (!config.AutoDownload || config.Mode == "system")
        {
            return null;
        }

        return await DownloadAsync(requiredMajor, progress, cancellationToken).ConfigureAwait(false);
    }

    public async Task<JavaRuntime> DownloadAsync(int majorVersion, IProgress<JavaRuntimeProgress>? progress, CancellationToken cancellationToken = default)
    {
        var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "mac" : "linux";
        var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.Arm64 => "aarch64",
            System.Runtime.InteropServices.Architecture.X86 => "x86",
            _ => "x64",
        };

        var imageType = OperatingSystem.IsWindows() ? "jre" : "jre";
        var url = $"https://api.adoptium.net/v3/assets/latest/{majorVersion}/hotspot?os={os}&architecture={arch}&image_type={imageType}";
        progress?.Report(new JavaRuntimeProgress($"Looking up a Java {majorVersion} runtime...", 0.02));

        using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var first = document.RootElement.EnumerateArray().FirstOrDefault();
        if (first.ValueKind == System.Text.Json.JsonValueKind.Undefined)
        {
            throw new InvalidOperationException($"No Java {majorVersion} runtime is available for this platform.");
        }

        var package = first.GetProperty("binary").GetProperty("package");
        var link = package.GetProperty("link").GetString() ?? throw new InvalidOperationException("The Java runtime download had no URL.");
        var checksum = package.TryGetProperty("checksum", out var checksumElement) ? checksumElement.GetString() : null;
        var name = package.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
        var archiveName = string.IsNullOrWhiteSpace(name) ? $"java-{majorVersion}{ArchiveExtension()}" : name!;

        var archiveDirectory = Path.Combine(ManagedJavaDirectory, "archives");
        Directory.CreateDirectory(archiveDirectory);
        var archivePath = Path.Combine(archiveDirectory, archiveName);

        var downloadProgress = new Progress<DownloadProgress>(p =>
        {
            var fraction = p.Fraction == 0 ? 0 : Math.Clamp(0.05 + (p.Fraction * 0.65), 0.05, 0.7);
            progress?.Report(new JavaRuntimeProgress($"Downloading Java {majorVersion}...", fraction));
        });

        await DownloadUtil.DownloadFileAsync(_http, link, archivePath, checksum, downloadProgress, cancellationToken).ConfigureAwait(false);

        var destination = Path.Combine(ManagedJavaDirectory, majorVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (Directory.Exists(destination))
        {
            Directory.Delete(destination, recursive: true);
        }

        Directory.CreateDirectory(destination);
        progress?.Report(new JavaRuntimeProgress($"Extracting Java {majorVersion}...", 0.75));

        if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archivePath, destination, overwriteFiles: true);
        }
        else
        {
            await using var file = File.OpenRead(archivePath);
            await using var gzip = new GZipStream(file, CompressionMode.Decompress);
            await TarFile.ExtractToDirectoryAsync(gzip, destination, overwriteFiles: true, cancellationToken).ConfigureAwait(false);
        }

        var executable = FindJavaExecutable(destination)
                         ?? throw new InvalidOperationException("The downloaded Java runtime did not contain a java executable.");

        var runtime = await TryInspectAsync(executable, cancellationToken).ConfigureAwait(false)
                      ?? throw new InvalidOperationException("The downloaded Java runtime could not be started.");

        var current = Path.Combine(ManagedJavaDirectory, "current");
        try
        {
            if (Directory.Exists(current))
            {
                Directory.Delete(current);
            }

            Directory.Move(destination, current);
            executable = FindJavaExecutable(current) ?? executable;
            runtime = new JavaRuntime(executable, runtime.MajorVersion, runtime.VersionText, IsManaged: true);
        }
        catch (IOException)
        {
            // Keep the versioned directory when "current" is locked; it is still usable.
        }

        lock (_gate)
        {
            _cache = null;
        }

        progress?.Report(new JavaRuntimeProgress($"Java {majorVersion} is ready.", 1));
        return runtime;
    }

    private static string ArchiveExtension() => OperatingSystem.IsWindows() ? ".zip" : ".tar.gz";

    private static IEnumerable<string> CommonJavaRoots()
    {
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".jdks");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sdkman", "candidates", "java");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gradle", "jdks");

        if (OperatingSystem.IsLinux())
        {
            yield return "/usr/lib/jvm";
            yield return "/usr/java";
            yield return "/opt/java";
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return "/Library/Java/JavaVirtualMachines";
        }
        else if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Adoptium");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Eclipse Adoptium");
        }
    }

    private static string? FindOnPath()
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var exe = OperatingSystem.IsWindows() ? "java.exe" : "java";
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim('"'), exe);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
                // ignore malformed PATH entries
            }
        }

        return null;
    }

    private static string? FindJavaExecutable(string root)
    {
        var exe = OperatingSystem.IsWindows() ? "java.exe" : "java";
        var direct = Path.Combine(root, "bin", exe);
        if (File.Exists(direct))
        {
            return direct;
        }

        try
        {
            return Directory.EnumerateFiles(root, exe, SearchOption.AllDirectories).FirstOrDefault();
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<JavaRuntime?> TryInspectAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = path,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("-version");

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var stderr = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
                return null;
            }

            var output = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            var match = JavaVersionRegex().Match(output);
            if (!match.Success)
            {
                return null;
            }

            var versionText = match.Groups["version"].Value;
            if (!TryParseMajor(versionText, out var major))
            {
                return null;
            }

            return new JavaRuntime(path, major, versionText, IsManaged: false);
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex(@"version\s+""(?<version>[^""]+)""|openjdk\s+(?<version>\d+[^\s]*)", RegexOptions.IgnoreCase)]
    private static partial Regex JavaVersionRegex();

    private static bool TryParseMajor(string versionText, out int major)
    {
        major = 0;
        var numbers = versionText.Split('.', '_', '-', '+');
        if (numbers.Length >= 2 && numbers[0] == "1")
        {
            return int.TryParse(numbers[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out major);
        }

        var first = new string(versionText.TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(first, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out major);
    }
}
