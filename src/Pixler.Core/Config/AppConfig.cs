namespace Pixler.Core.Config;

/// <summary>
/// User-editable application configuration. Stored as JSON in the config directory.
/// </summary>
public sealed class AppConfig
{
    public int ConfigVersion { get; set; } = 1;

    public UiConfig Ui { get; set; } = new();
    public AnimationConfig Animations { get; set; } = new();
    public JavaConfig Java { get; set; } = new();
    public NetworkConfig Network { get; set; } = new();
    public UpdateConfig Updates { get; set; } = new();
    public AuthConfig Auth { get; set; } = new();
}

public sealed class UiConfig
{
    public string Theme { get; set; } = "Midnight";
    public string Language { get; set; } = "system";
    public bool UseNativeWindowDecorations { get; set; } = true;
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 760;
}

public sealed class AnimationConfig
{
    /// <summary>Preset: Off, Smooth, Expressive.</summary>
    public string Preset { get; set; } = "Smooth";
    public bool RespectReducedMotion { get; set; } = true;
    public double SpeedMultiplier { get; set; } = 1.0;
}

public sealed class JavaConfig
{
    /// <summary>auto or system</summary>
    public string Mode { get; set; } = "auto";
    public string? CustomJavaPath { get; set; }
    public int MinMemoryMb { get; set; } = 1024;
    public int MaxMemoryMb { get; set; } = 4096;
}

public sealed class NetworkConfig
{
    /// <summary>CurseForge API key. User-supplied; never committed.</summary>
    public string? CurseForgeApiKey { get; set; }
    public int MaxParallelDownloads { get; set; } = 4;
}

public sealed class UpdateConfig
{
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>stable or beta</summary>
    public string Channel { get; set; } = "stable";
}

public sealed class AuthConfig
{
    /// <summary>
    /// Microsoft OAuth client ID for the Pixler Launcher Azure app.
    /// Must be configured by the user/developer; see README.
    /// </summary>
    public string? MicrosoftClientId { get; set; }
}
