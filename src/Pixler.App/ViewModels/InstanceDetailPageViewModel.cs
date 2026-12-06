using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.App.Services;
using Pixler.Auth;
using Pixler.Core.Config;
using Pixler.Core.Game;
using Pixler.Core.Java;
using Pixler.Core.Launch;
using Pixler.Core.Theming;

namespace Pixler.App.ViewModels;

public partial class InstanceDetailPageViewModel : PageViewModel
{
    private readonly IShell _shell;
    private readonly IVersionService _versions;
    private readonly IJavaService _java;
    private readonly ILauncherService _launcher;
    private readonly IAccountManager _accounts;
    private readonly IShellService _shellService;

    private InstanceViewModel? _instance;
    private bool _versionsLoaded;

    public InstanceDetailPageViewModel(
        IShell shell,
        IVersionService versions,
        IJavaService java,
        ILauncherService launcher,
        IAccountManager accounts,
        IShellService shellService)
    {
        _shell = shell;
        _versions = versions;
        _java = java;
        _launcher = launcher;
        _accounts = accounts;
        _shellService = shellService;

        Versions = [];
        DetectedJava = [];
        ArtPresets = ArtPreset.All;
        Loaders = ["Vanilla", "Fabric", "Quilt"];
        SelectedArtPreset = ArtPresets[0];
        AvailableVersions = Versions;
    }

    public override string Key => "Instance";
    public override string Title => "Instance settings";
    public override string Description => "Tune the world, memory, and Java for this instance.";

    public ObservableCollection<string> Versions { get; }
    public ObservableCollection<string> AvailableVersions { get; }
    public ObservableCollection<string> DetectedJava { get; }
    public IReadOnlyList<ArtPreset> ArtPresets { get; }
    public IReadOnlyList<string> Loaders { get; }

    [ObservableProperty]
    public partial string InstanceName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedVersion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedLoader { get; set; } = "Vanilla";

    [ObservableProperty]
    public partial string LoaderVersion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ArtPreset SelectedArtPreset { get; set; }

    [ObservableProperty]
    public partial string AccentHex { get; set; } = "#7C6CFF";

    [ObservableProperty]
    public partial int MinMemoryMb { get; set; } = 1024;

    [ObservableProperty]
    public partial int MaxMemoryMb { get; set; } = 4096;

    [ObservableProperty]
    public partial string JavaPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string JvmArgs { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsPinned { get; set; } = true;

    [ObservableProperty]
    public partial bool IsLoadingVersions { get; set; }

    [ObservableProperty]
    public partial string VersionStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string JavaStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDetectingJava { get; set; }

    public bool HasInstance => _instance is not null;
    public string TitleText => _instance?.Name ?? "Instance";
    public string Subtitle => _instance is null ? "No instance selected" : $"{_instance.LoaderLine} · {_instance.PlayTimeText}";
    public string GameDirectory => _instance is null ? string.Empty : Path.Combine(_shell.Paths.InstancesDirectory, _instance.Id);
    public string InstanceId => _instance?.Id ?? string.Empty;
    public bool IsRunningThis => _launcher.IsRunning && _launcher.RunningInstanceId == _instance?.Id;

    public IBrush ArtPreviewBrush
    {
        get
        {
            var preset = SelectedArtPreset ?? ArtPreset.Get("aurora");
            return new LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(1, 1, Avalonia.RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse(preset.Top), 0),
                    new GradientStop(Color.Parse(preset.Mid), 0.55),
                    new GradientStop(Color.Parse(preset.Glow), 1),
                },
            };
        }
    }

    public void Load(InstanceViewModel instance)
    {
        _instance = instance;
        var model = instance.Model;
        InstanceName = model.Name;
        SelectedVersion = model.MinecraftVersion;
        SelectedLoader = string.IsNullOrWhiteSpace(model.Loader) ? "Vanilla" : model.Loader;
        LoaderVersion = model.LoaderVersion ?? string.Empty;
        SelectedArtPreset = ArtPreset.Get(model.ArtPreset);
        AccentHex = model.AccentHex;
        MinMemoryMb = model.MinMemoryMb;
        MaxMemoryMb = model.MaxMemoryMb;
        JavaPath = model.JavaPath ?? string.Empty;
        JvmArgs = model.JvmArgs ?? string.Empty;
        Notes = model.Notes ?? string.Empty;
        IsPinned = model.IsPinned;
        RaiseInstanceFlags();
        _ = EnsureVersionsAsync();
    }

    public override Task OnActivatedAsync()
    {
        if (_instance is null && _shell.SelectedInstance is { } selected)
        {
            Load(selected);
        }

        return Task.CompletedTask;
    }

    partial void OnSelectedArtPresetChanged(ArtPreset value)
    {
        if (value is not null)
        {
            AccentHex = value.Accent;
        }

        OnPropertyChanged(nameof(ArtPreviewBrush));
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_instance is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(InstanceName))
        {
            _shell.ShowToast("Give the instance a name.", ToastKind.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedVersion))
        {
            _shell.ShowToast("Choose a Minecraft version.", ToastKind.Warning);
            return;
        }

        var model = _instance.Model;
        model.Name = InstanceName.Trim();
        model.MinecraftVersion = SelectedVersion.Trim();
        model.Loader = string.IsNullOrWhiteSpace(SelectedLoader) ? "Vanilla" : SelectedLoader;
        model.LoaderVersion = string.IsNullOrWhiteSpace(LoaderVersion) ? null : LoaderVersion.Trim();
        model.ArtPreset = SelectedArtPreset?.Id ?? "aurora";
        model.AccentHex = ColorUtil.NormalizeHex(AccentHex, SelectedArtPreset?.Accent ?? "#7C6CFF");
        model.MinMemoryMb = Math.Clamp(MinMemoryMb, 256, 65536);
        model.MaxMemoryMb = Math.Clamp(Math.Max(MinMemoryMb, MaxMemoryMb), model.MinMemoryMb, 65536);
        model.JavaPath = string.IsNullOrWhiteSpace(JavaPath) ? null : JavaPath.Trim();
        model.JvmArgs = string.IsNullOrWhiteSpace(JvmArgs) ? null : JvmArgs.Trim();
        model.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        model.IsPinned = IsPinned;

        _instance.Refresh();
        await _shell.SaveInstancesAsync().ConfigureAwait(true);
        _shell.ApplyTheme();
        _shell.NotifyStateChanged();
        RaiseInstanceFlags();
        _shell.ShowToast("Instance saved.", ToastKind.Success);
    }

    [RelayCommand]
    private async Task PlayAsync()
    {
        if (_instance is null || _launcher.IsRunning)
        {
            _shell.ShowToast(_launcher.IsRunning ? "A game is already running." : "Choose an instance first.", ToastKind.Warning);
            return;
        }

        await SaveAsync().ConfigureAwait(true);
        _shell.SelectInstance(_instance);
        await _shell.LaunchAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private void Back() => _shell.Navigate("Library");

    [RelayCommand]
    private void OpenFolder() => _shellService.OpenPath(GameDirectory);

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_instance is null)
        {
            return;
        }

        if (IsRunningThis)
        {
            _shell.ShowToast("Stop the game before deleting this instance.", ToastKind.Warning);
            return;
        }

        var confirmed = await _shell.ConfirmAsync(
            $"Delete {_instance.Name}?",
            "The instance and its game files will be removed from this computer. This cannot be undone.",
            "Delete instance",
            danger: true).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        var removed = _instance;
        _instance = null;
        await _shell.DeleteInstanceAsync(removed, deleteData: true).ConfigureAwait(true);
        _shell.Navigate("Library");
        _shell.ShowToast($"Deleted {removed.Name}.", ToastKind.Success);
    }

    [RelayCommand]
    private async Task DetectJavaAsync()
    {
        if (IsDetectingJava)
        {
            return;
        }

        IsDetectingJava = true;
        JavaStatus = "Searching for Java runtimes...";
        try
        {
            var runtimes = await _java.DetectAsync().ConfigureAwait(true);
            DetectedJava.Clear();
            foreach (var runtime in runtimes)
            {
                DetectedJava.Add($"{runtime.DisplayName} · {runtime.ExecutablePath}");
            }

            JavaStatus = runtimes.Count == 0
                ? "No Java found. Pixler can download one when launching."
                : $"Found {runtimes.Count} runtimes.";
            if (runtimes.Count > 0 && string.IsNullOrWhiteSpace(JavaPath))
            {
                JavaPath = runtimes[0].ExecutablePath;
            }
        }
        catch (Exception ex)
        {
            JavaStatus = ex.Message;
        }
        finally
        {
            IsDetectingJava = false;
        }
    }

    [RelayCommand]
    private void AddJvmPreset(string? preset)
    {
        var flags = preset switch
        {
            "performance" => "-XX:+UseG1GC -XX:+ParallelRefProcEnabled -XX:MaxGCPauseMillis=200",
            "aikar" => "-XX:+UseG1GC -XX:+ParallelRefProcEnabled -XX:MaxGCPauseMillis=200 -XX:+UnlockExperimentalVMOptions -XX:+DisableExplicitGC -XX:+AlwaysPreTouch -XX:G1NewSizePercent=30 -XX:G1MaxNewSizePercent=40",
            _ => string.Empty,
        };

        if (flags.Length > 0)
        {
            JvmArgs = string.IsNullOrWhiteSpace(JvmArgs) ? flags : $"{JvmArgs} {flags}";
        }
    }

    private async Task EnsureVersionsAsync()
    {
        if (_versionsLoaded)
        {
            return;
        }

        IsLoadingVersions = true;
        try
        {
            var manifest = await _versions.GetManifestAsync().ConfigureAwait(true);
            Versions.Clear();
            foreach (var version in manifest.Versions.Where(v => v.Type is "release" or "snapshot").Take(150))
            {
                Versions.Add(version.Id);
            }

            if (Versions.Count > 0 && !Versions.Contains(SelectedVersion) && !string.IsNullOrWhiteSpace(SelectedVersion))
            {
                Versions.Insert(0, SelectedVersion);
            }

            _versionsLoaded = true;
            VersionStatus = $"{Versions.Count} versions available.";
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrWhiteSpace(SelectedVersion) && !Versions.Contains(SelectedVersion))
            {
                Versions.Insert(0, SelectedVersion);
            }

            VersionStatus = $"Could not refresh versions: {ex.Message}";
        }
        finally
        {
            IsLoadingVersions = false;
        }
    }

    private void RaiseInstanceFlags()
    {
        OnPropertyChanged(nameof(ArtPreviewBrush));
        OnPropertyChanged(nameof(HasInstance));
        OnPropertyChanged(nameof(TitleText));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(GameDirectory));
        OnPropertyChanged(nameof(InstanceId));
        OnPropertyChanged(nameof(IsRunningThis));
    }
}
