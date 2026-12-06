using Avalonia;
using Serilog;

namespace Pixler.App;

internal sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called.
    [STAThread]
    public static int Main(string[] args)
    {
        // Bootstrap logger so startup errors are captured before DI is built.
        var logDir = ResolveBootstrapLogDirectory();
        Directory.CreateDirectory(logDir);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .Enrich.FromLogContext()
            .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .WriteTo.File(
                Path.Combine(logDir, "pixler-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                shared: true,
                formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        try
        {
            Log.Information("Starting Pixler Launcher");
            Avalonia.Logging.Logger.Sink = new AvaloniaLogSink();
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Pixler Launcher terminated unexpectedly");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();

    private static string ResolveBootstrapLogDirectory()
    {
        // Mirror the portable-mode detection used by AppPaths, without taking a dependency cycle.
        var exeDir = AppContext.BaseDirectory;
        var portableFlag = Path.Combine(exeDir, "portable.flag");
        var envPortable = Environment.GetEnvironmentVariable("PIXLER_PORTABLE");
        var isPortable = File.Exists(portableFlag)
            || string.Equals(envPortable, "1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(envPortable, "true", StringComparison.OrdinalIgnoreCase);

        if (isPortable)
        {
            return Path.Combine(exeDir, "portable-data", "logs");
        }

        if (OperatingSystem.IsWindows())
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "PixlerLauncher", "logs");
        }

        var xdgData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var dataRoot = !string.IsNullOrWhiteSpace(xdgData)
            ? Path.Combine(xdgData, "PixlerLauncher")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "PixlerLauncher");
        return Path.Combine(dataRoot, "logs");
    }
}
