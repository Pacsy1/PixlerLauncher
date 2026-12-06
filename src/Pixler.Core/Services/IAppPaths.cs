namespace Pixler.Core.Services;

public interface IAppPaths
{
    /// <summary>Root directory for application data (config, logs, instances, etc.).</summary>
    string DataRoot { get; }

    /// <summary>Directory containing configuration files.</summary>
    string ConfigDirectory { get; }

    /// <summary>Directory containing log files.</summary>
    string LogsDirectory { get; }

    /// <summary>Directory containing instances.</summary>
    string InstancesDirectory { get; }

    /// <summary>Directory containing downloaded/cached assets and libraries.</summary>
    string CacheDirectory { get; }

    /// <summary>Directory containing plugins.</summary>
    string PluginsDirectory { get; }

    /// <summary>Directory containing themes.</summary>
    string ThemesDirectory { get; }

    /// <summary>Whether the app is running in portable mode (data stored next to executable).</summary>
    bool IsPortable { get; }

    /// <summary>Ensures all known directories exist.</summary>
    void EnsureCreated();
}
