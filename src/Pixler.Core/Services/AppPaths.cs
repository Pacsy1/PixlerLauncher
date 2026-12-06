namespace Pixler.Core.Services;

/// <summary>
/// Resolves OS-correct storage locations. Supports portable mode when a "portable.flag"
/// file exists next to the executable or when PIXLER_PORTABLE=1 is set.
/// </summary>
public sealed class AppPaths : IAppPaths
{
    public const string AppName = "PixlerLauncher";

    public string DataRoot { get; }
    public string ConfigDirectory { get; }
    public string LogsDirectory { get; }
    public string InstancesDirectory { get; }
    public string CacheDirectory { get; }
    public string PluginsDirectory { get; }
    public string ThemesDirectory { get; }
    public bool IsPortable { get; }

    public AppPaths(string? portableBaseDirectory = null)
    {
        var exeDir = portableBaseDirectory ?? AppContext.BaseDirectory;
        var portableFlag = Path.Combine(exeDir, "portable.flag");
        var envPortable = Environment.GetEnvironmentVariable("PIXLER_PORTABLE");

        IsPortable = File.Exists(portableFlag) ||
                     string.Equals(envPortable, "1", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(envPortable, "true", StringComparison.OrdinalIgnoreCase);

        if (IsPortable)
        {
            DataRoot = Path.Combine(exeDir, "portable-data");
            ConfigDirectory = Path.Combine(DataRoot, "config");
        }
        else
        {
            DataRoot = GetDefaultDataRoot();
            ConfigDirectory = GetDefaultConfigRoot();
        }

        LogsDirectory = Path.Combine(DataRoot, "logs");
        InstancesDirectory = Path.Combine(DataRoot, "instances");
        CacheDirectory = Path.Combine(DataRoot, "cache");
        PluginsDirectory = Path.Combine(DataRoot, "plugins");
        ThemesDirectory = Path.Combine(DataRoot, "themes");
    }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(ConfigDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(InstancesDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(PluginsDirectory);
        Directory.CreateDirectory(ThemesDirectory);
    }

    private static string GetDefaultDataRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, AppName);
        }

        // Linux / other Unix: XDG_DATA_HOME or ~/.local/share
        var xdgData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdgData))
        {
            return Path.Combine(xdgData, AppName);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".local", "share", AppName);
    }

    private static string GetDefaultConfigRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, AppName, "config");
        }

        var xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdgConfig))
        {
            return Path.Combine(xdgConfig, AppName);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".config", AppName);
    }
}
