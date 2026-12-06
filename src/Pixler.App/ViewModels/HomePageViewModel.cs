using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.App.Services;
using Pixler.Auth;
using Pixler.Core.Instances;
using Pixler.Core.Launch;

namespace Pixler.App.ViewModels;

public partial class HomePageViewModel : PageViewModel
{
    private readonly IShell _shell;
    private readonly ILauncherService _launcher;
    private readonly IAccountManager _accounts;
    private readonly IShellService _shellService;

    public HomePageViewModel(IShell shell, ILauncherService launcher, IAccountManager accounts, IShellService shellService)
    {
        _shell = shell;
        _launcher = launcher;
        _accounts = accounts;
        _shellService = shellService;

        _launcher.ProgressChanged += OnProgress;
        _launcher.Exited += OnExited;
        _accounts.Changed += OnAccountsChanged;
        _shell.StateChanged += OnShellStateChanged;
    }

    public override string Key => "Home";
    public override string Title => "Home";
    public override string Description => "Your current instance, ready when you are.";

    public override Task OnActivatedAsync()
    {
        Refresh();
        return Task.CompletedTask;
    }

    public ObservableCollection<InstanceViewModel> Instances => _shell.Instances;

    public InstanceViewModel? SelectedInstance => _shell.SelectedInstance;
    public bool HasInstance => _shell.SelectedInstance is not null;
    public bool HasNoInstances => _shell.Instances.Count == 0;
    public bool HasAccount => _accounts.ActiveAccount is not null;

    public string InstanceName => SelectedInstance?.Name ?? "No instance selected";
    public string InstanceLine => SelectedInstance?.LoaderLine ?? "Create an instance to begin.";
    public string InstanceNotes => SelectedInstance?.Notes ?? "No notes yet.";
    public string InstancePlaytime => SelectedInstance?.PlayTimeText ?? "Not played yet";
    public string InstanceLastPlayed => SelectedInstance?.LastPlayedText ?? "Never launched";
    public string MinecraftVersion => SelectedInstance?.MinecraftVersion ?? "—";
    public string LoaderName => SelectedInstance?.Loader ?? "—";
    public string InstanceVersionLine => SelectedInstance?.VersionLine ?? "No world selected yet";

    public string DataRoot => _shell.Paths.DataRoot;
    public string ConfigDirectory => _shell.Paths.ConfigDirectory;
    public bool IsPortable => _shell.Paths.IsPortable;
    public string LibraryCountText => _shell.Instances.Count switch
    {
        0 => "No instances yet",
        1 => "1 instance",
        _ => $"{_shell.Instances.Count} instances",
    };

    public string AccountName => _accounts.ActiveAccount?.Username ?? "Not signed in";
    public string AccountInitial => _accounts.ActiveAccount?.Initial ?? "?";
    public string AccountType => _accounts.ActiveAccount?.IsMicrosoft == true ? "Microsoft account" : "Offline profile";
    public bool IsMicrosoftAccount => _accounts.ActiveAccount?.IsMicrosoft == true;

    public bool IsRunning => _launcher.IsRunning;
    public bool IsLaunching { get; private set; }
    public bool IsBusy => IsRunning || IsLaunching;

    public string PlayLabel
    {
        get
        {
            if (IsRunning)
            {
                return "Stop";
            }

            if (IsLaunching)
            {
                return "Launching...";
            }

            return SelectedInstance is null ? "Create instance" : "Play";
        }
    }

    public string LaunchMessage => _shell.LaunchStatus;
    public double LaunchPercent => _shell.LaunchFraction;

    [ObservableProperty]
    public partial bool IsPreparing { get; set; }

    public string StatusLine => IsRunning
        ? "Minecraft is running."
        : HasNoInstances
            ? "No instances yet. Create one whenever you are ready."
            : $"{_shell.Instances.Count} instance{(_shell.Instances.Count == 1 ? string.Empty : "s")} in your library.";

    [RelayCommand]
    private async Task PlayOrStopAsync()
    {
        if (IsRunning)
        {
            await _launcher.StopAsync().ConfigureAwait(true);
            return;
        }

        await PlayAsync().ConfigureAwait(true);
    }

    public async Task PlayAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var instance = _shell.SelectedInstance;
        if (instance is null)
        {
            await _shell.PromptCreateInstanceAsync().ConfigureAwait(true);
            return;
        }

        if (string.IsNullOrWhiteSpace(instance.MinecraftVersion))
        {
            _shell.OpenInstance(instance);
            _shell.ShowToast("Choose a Minecraft version before launching.", ToastKind.Warning);
            return;
        }

        var account = _accounts.ActiveAccount;
        if (account is null)
        {
            _shell.ShowToast("Sign in or add an offline profile to play.", ToastKind.Warning);
            _shell.Navigate("Accounts");
            return;
        }

        try
        {
            if (account.IsMicrosoft)
            {
                await _accounts.RefreshActiveAsync(ResolveClientId()).ConfigureAwait(true);
                account = _accounts.ActiveAccount;
                if (account?.IsMicrosoft != true || string.IsNullOrWhiteSpace(account.AccessToken))
                {
                    _shell.ShowToast("Your Microsoft session expired. Sign in again.", ToastKind.Warning);
                    _shell.Navigate("Accounts");
                    return;
                }
            }

            IsLaunching = true;
            Refresh();
            var progress = new Progress<LaunchProgress>(p =>
            {
                IsLaunching = p.Stage is not (LaunchStage.Running or LaunchStage.Stopped or LaunchStage.Failed);
                Refresh();
            });

            var identity = new LaunchIdentity(
                account!.Username,
                account.Uuid,
                account.AccessToken ?? "0",
                account.IsMicrosoft ? "msa" : "legacy",
                account.Xuid);

            await _launcher.LaunchAsync(
                instance.Model,
                identity,
                _shell.Config.Current.Java,
                _shell.Config.Current.Network,
                new LaunchOptions(),
                progress).ConfigureAwait(true);

            IsLaunching = false;
            Refresh();
            _shell.ShowToast($"Launching {instance.Name}.", ToastKind.Success);
        }
        catch (OperationCanceledException)
        {
            _shell.ShowToast("Launch cancelled.", ToastKind.Warning);
        }
        catch (Exception ex)
        {
            _shell.ShowToast(ex.Message, ToastKind.Danger);
        }
        finally
        {
            IsLaunching = false;
            Refresh();
        }
    }

    [RelayCommand]
    private async Task CreateInstanceAsync()
    {
        await _shell.PromptCreateInstanceAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private void OpenLibrary() => _shell.Navigate("Library");

    [RelayCommand]
    private void OpenDiscover() => _shell.Navigate("Discover");

    [RelayCommand]
    private void OpenAccounts() => _shell.Navigate("Accounts");

    [RelayCommand]
    private void OpenSettings() => _shell.Navigate("Settings");

    [RelayCommand]
    private void OpenSelected()
    {
        if (_shell.SelectedInstance is { } instance)
        {
            _shell.OpenInstance(instance);
        }
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        var instance = _shell.SelectedInstance;
        var path = instance is null
            ? _shell.Paths.DataRoot
            : Path.Combine(_shell.Paths.InstancesDirectory, instance.Id);
        _shellService.OpenPath(path);
    }

    [RelayCommand]
    private void SelectInstance(InstanceViewModel? instance)
    {
        if (instance is not null)
        {
            _shell.SelectInstance(instance);
        }
    }

    private string ResolveClientId()
    {
        var configured = _shell.Config.Current.Auth.MicrosoftClientId;
        var env = Environment.GetEnvironmentVariable("PIXLER_MS_CLIENT_ID");
        return !string.IsNullOrWhiteSpace(configured) ? configured!.Trim() : env?.Trim() ?? string.Empty;
    }

    private void OnProgress(object? sender, LaunchProgress progress)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsLaunching = progress.Stage is not (LaunchStage.Running or LaunchStage.Stopped or LaunchStage.Failed);
            Refresh();
        });
    }

    private void OnExited(object? sender, LaunchExitInfo info)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsLaunching = false;
            Refresh();
        });
    }

    private void OnAccountsChanged(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
    }

    private void OnShellStateChanged(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(SelectedInstance));
        OnPropertyChanged(nameof(HasInstance));
        OnPropertyChanged(nameof(HasNoInstances));
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(InstanceName));
        OnPropertyChanged(nameof(InstanceLine));
        OnPropertyChanged(nameof(InstanceNotes));
        OnPropertyChanged(nameof(InstancePlaytime));
        OnPropertyChanged(nameof(InstanceLastPlayed));
        OnPropertyChanged(nameof(MinecraftVersion));
        OnPropertyChanged(nameof(LoaderName));
        OnPropertyChanged(nameof(InstanceVersionLine));
        OnPropertyChanged(nameof(DataRoot));
        OnPropertyChanged(nameof(ConfigDirectory));
        OnPropertyChanged(nameof(IsPortable));
        OnPropertyChanged(nameof(LibraryCountText));
        OnPropertyChanged(nameof(AccountName));
        OnPropertyChanged(nameof(AccountInitial));
        OnPropertyChanged(nameof(AccountType));
        OnPropertyChanged(nameof(IsMicrosoftAccount));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsLaunching));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(PlayLabel));
        OnPropertyChanged(nameof(LaunchMessage));
        OnPropertyChanged(nameof(LaunchPercent));
        OnPropertyChanged(nameof(StatusLine));
        // Instance card text (playtime, notes) can change without a selection change.
        SelectedInstance?.Refresh();
    }
}
