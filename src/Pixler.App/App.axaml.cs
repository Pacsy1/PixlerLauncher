using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Pixler.App.Services;
using Pixler.App.ViewModels;
using Pixler.App.Views;
using Pixler.Core.Config;
using Pixler.Core.Services;
using Serilog;

namespace Pixler.App;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();

        // Ensure data directories exist on startup.
        var paths = Services.GetRequiredService<IAppPaths>();
        paths.EnsureCreated();
        Log.Information("Data root: {DataRoot} (portable={IsPortable})", paths.DataRoot, paths.IsPortable);

        // Load config (creates default config on first run).
        var configService = Services.GetRequiredService<IConfigService>();
        try
        {
            configService.LoadAsync().GetAwaiter().GetResult();
            Log.Information("Configuration loaded (theme={Theme}, animations={Preset})",
                configService.Current.Ui.Theme,
                configService.Current.Animations.Preset);
        }
        catch (Exception ex)
        {
            // Never crash on config load; fall back to defaults.
            Log.Warning(ex, "Failed to load config; using defaults");
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainVm = Services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow
            {
                DataContext = mainVm,
            };

            desktop.Exit += (_, _) =>
            {
                Log.Information("Pixler Launcher exiting");
                if (Services is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // Logging (use the Serilog logger configured in Program.Main).
        services.AddLogging(builder => builder.AddSerilog(Log.Logger, dispose: false));
        services.AddSingleton(Log.Logger);

        // Core services
        services.AddSingleton<IAppPaths, AppPaths>();
        services.AddSingleton<IConfigService, ConfigService>();
        services.AddSingleton<Pixler.Core.Instances.IInstanceStore, Pixler.Core.Instances.InstanceStore>();

        // App services
        services.AddSingleton<BrandingService>();

        // ViewModels
        services.AddTransient<MainWindowViewModel>();
    }
}
