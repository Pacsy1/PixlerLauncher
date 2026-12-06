using System.Text.Json;
using Pixler.Core.Services;

namespace Pixler.Core.Config;

public interface IConfigService
{
    AppConfig Current { get; }
    Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(CancellationToken cancellationToken = default);
}

public sealed class ConfigService : IConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IAppPaths _paths;
    private readonly string _configPath;

    public ConfigService(IAppPaths paths)
    {
        _paths = paths;
        _configPath = Path.Combine(_paths.ConfigDirectory, "config.json");
        Current = new AppConfig();
    }

    public AppConfig Current { get; private set; }

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();

        if (!File.Exists(_configPath))
        {
            Current = new AppConfig();
            await SaveAsync(cancellationToken).ConfigureAwait(false);
            return Current;
        }

        await using var stream = File.OpenRead(_configPath);
        var loaded = await JsonSerializer.DeserializeAsync<AppConfig>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
        Current = Normalize(loaded ?? new AppConfig());
        return Current;
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();
        var tempPath = _configPath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, Current, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(tempPath, _configPath, overwrite: true);
    }

    private static AppConfig Normalize(AppConfig config)
    {
        config.ConfigVersion = Math.Max(1, config.ConfigVersion);
        config.Ui ??= new UiConfig();
        config.Animations ??= new AnimationConfig();
        config.Java ??= new JavaConfig();
        config.Network ??= new NetworkConfig();
        config.Updates ??= new UpdateConfig();
        config.Auth ??= new AuthConfig();

        config.Ui.Theme = string.IsNullOrWhiteSpace(config.Ui.Theme) ? "Midnight" : config.Ui.Theme;
        config.Ui.Language = string.IsNullOrWhiteSpace(config.Ui.Language) ? "system" : config.Ui.Language;
        config.Ui.WindowWidth = Math.Clamp(config.Ui.WindowWidth, 960, 10000);
        config.Ui.WindowHeight = Math.Clamp(config.Ui.WindowHeight, 600, 10000);

        config.Animations.Preset = config.Animations.Preset switch
        {
            "Off" or "Smooth" or "Expressive" => config.Animations.Preset,
            // migrate old names
            "Subtle" => "Smooth",
            "Lively" => "Expressive",
            _ => "Smooth"
        };
        config.Animations.SpeedMultiplier = Math.Clamp(config.Animations.SpeedMultiplier, 0.5, 2.0);

        config.Java.Mode = config.Java.Mode is "auto" or "system" ? config.Java.Mode : "auto";
        config.Java.MinMemoryMb = Math.Clamp(config.Java.MinMemoryMb, 256, 65536);
        config.Java.MaxMemoryMb = Math.Clamp(config.Java.MaxMemoryMb, config.Java.MinMemoryMb, 65536);

        config.Network.MaxParallelDownloads = Math.Clamp(config.Network.MaxParallelDownloads, 1, 32);
        config.Updates.Channel = config.Updates.Channel is "stable" or "beta" ? config.Updates.Channel : "stable";

        return config;
    }
}
