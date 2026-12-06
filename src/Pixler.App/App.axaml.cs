using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Pixler.App.Services;
using Pixler.App.ViewModels;
using Pixler.App.Views;
using Pixler.Auth;
using Pixler.Content;
using Pixler.Core.Config;
using Pixler.Core.Game;
using Pixler.Core.Java;
using Pixler.Core.Launch;
using Pixler.Core.Servers;
using Pixler.Core.Services;
using Pixler.Core.Skins;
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

            // Run initialization on the UI dispatcher once the window exists so awaits resume
            // on the UI thread instead of deadlocking startup.
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    await mainVm.InitializeAsync();

                    // Development/testing hook: jump straight to a page.
                    var startPage = Environment.GetEnvironmentVariable("PIXLER_START_PAGE");
                    if (!string.IsNullOrWhiteSpace(startPage))
                    {
                        mainVm.Navigate(startPage);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Failed to initialize the main window");
                    mainVm.StatusText = $"Startup problem: {ex.Message}";
                }
            });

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

        // Shared HTTP client. Long timeout because modpack and Java downloads can be large.
        services.AddSingleton(_ => new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10),
        });

        // Core services
        services.AddSingleton<IAppPaths, AppPaths>();
        services.AddSingleton<IConfigService, ConfigService>();
        services.AddSingleton<Pixler.Core.Instances.IInstanceStore, Pixler.Core.Instances.InstanceStore>();
        services.AddSingleton<IVersionService, VersionService>();
        services.AddSingleton<IJavaService, JavaService>();
        services.AddSingleton<ILauncherService, LauncherService>();
        services.AddSingleton<IServerStore, ServerStore>();
        services.AddSingleton<IServerPingService, ServerPingService>();
        services.AddSingleton<ISkinService, SkinService>();

        // Accounts and authentication
        services.AddSingleton<IAccountStore, AccountStore>();
        services.AddSingleton<IMicrosoftAuthService, MicrosoftAuthService>();
        services.AddSingleton<IAccountManager, AccountManager>();

        // Content
        services.AddSingleton<ModrinthClient>();
        services.AddSingleton<CurseForgeClient>();
        services.AddSingleton<IContentInstaller, ContentInstaller>();

        // App services
        services.AddSingleton<BrandingService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IShellService, ShellService>();

        // Shell view model (creates page view models itself)
        services.AddSingleton<MainWindowViewModel>();
    }
}
