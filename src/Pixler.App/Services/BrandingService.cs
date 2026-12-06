using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Serilog;

namespace Pixler.App.Services;

/// <summary>
/// Loads the Pixler logo from the runtime "assets/logo.png" (next to the executable).
/// Falls back to the embedded Avalonia asset if the file is missing or invalid.
/// Never throws.
/// </summary>
public sealed class BrandingService
{
    private readonly ILogger _logger;

    public BrandingService(ILogger logger)
    {
        _logger = logger;
        Logo = LoadLogo();
    }

    public Bitmap? Logo { get; }

    private Bitmap? LoadLogo()
    {
        // 1) Runtime file next to the executable (replaceable by the user/packager).
        var exeDir = AppContext.BaseDirectory;
        var runtimePath = Path.Combine(exeDir, "assets", "logo.png");
        try
        {
            if (File.Exists(runtimePath))
            {
                using var stream = File.OpenRead(runtimePath);
                _logger.Information("Loaded logo from runtime path {Path}", runtimePath);
                return new Bitmap(stream);
            }

            _logger.Warning("Logo not found at {Path}; falling back to embedded placeholder", runtimePath);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to load runtime logo from {Path}; falling back to embedded placeholder", runtimePath);
        }

        // 2) Embedded fallback (packaged as AvaloniaResource).
        try
        {
            var uri = new Uri("avares://Pixler.App/Assets/logo-fallback.png");
            if (AssetLoader.Exists(uri))
            {
                using var stream = AssetLoader.Open(uri);
                return new Bitmap(stream);
            }
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to load embedded fallback logo");
        }

        _logger.Warning("No logo available; continuing without a logo");
        return null;
    }
}
