using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.Core.Config;
using Pixler.Core.Instances;
using Pixler.Core.Services;

namespace Pixler.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly IConfigService _configService;
    private readonly IInstanceStore _instanceStore;
    private int _instanceCounter;

    public MainWindowViewModel(IAppPaths appPaths, IConfigService configService, IInstanceStore instanceStore)
    {
        _configService = configService;
        _instanceStore = instanceStore;
        DataRoot = appPaths.DataRoot;
        IsPortable = appPaths.IsPortable;
        SelectedNav = "Home";
        PinnedInstances = [];
        StatusText = "No instances yet. Create your first one to get started.";
        _ = LoadInstancesAsync();
    }

    public static string Title => "Pixler Launcher";

    public ObservableCollection<InstanceEntryViewModel> PinnedInstances { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedInstance))]
    [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
    [NotifyPropertyChangedFor(nameof(SelectedSummary))]
    [NotifyPropertyChangedFor(nameof(SelectedVersionLine))]
    [NotifyPropertyChangedFor(nameof(PlayButtonText))]
    public partial InstanceEntryViewModel? SelectedInstance { get; set; }

    [ObservableProperty]
    public partial string SelectedNav { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial string DataRoot { get; set; }

    [ObservableProperty]
    public partial bool IsPortable { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayButtonText))]
    public partial bool IsPreparingLaunch { get; set; }

    public bool HasSelectedInstance => SelectedInstance is not null;
    public bool ShowEmptyState => SelectedInstance is null;

    public string SelectedSummary => SelectedInstance is null
        ? "Create an instance to start playing. Your instances will appear in the dock below."
        : $"{SelectedInstance.Loader} · {SelectedInstance.Version} · {SelectedInstance.Details}";

    public string SelectedVersionLine => SelectedInstance is null
        ? "No instance selected"
        : $"Minecraft {SelectedInstance.Version}";

    public string PlayButtonText
    {
        get
        {
            if (SelectedInstance is null)
            {
                return "Create instance";
            }

            return IsPreparingLaunch ? "Preparing..." : "Play";
        }
    }

    public string CurrentPageTitle => SelectedNav switch
    {
        "Home" => "Home",
        "Library" => "Library",
        "Discover" => "Discover",
        "Skins" => "Skins",
        "Servers" => "Servers",
        "Settings" => "Settings",
        "Accounts" => "Accounts",
        _ => SelectedNav
    };

    public string CurrentPageDescription => SelectedNav switch
    {
        "Home" => "Your selected instance and quick actions.",
        "Library" => "All your instances will appear here. Create one to get started.",
        "Discover" => "Browse mods and modpacks from Modrinth and CurseForge.",
        "Skins" => "Manage and preview your Minecraft skins.",
        "Servers" => "Save servers and quick-join them from the launcher.",
        "Settings" => "Configure Pixler Launcher. More options are coming in upcoming milestones.",
        "Accounts" => "Sign in with your Microsoft account to play Minecraft.",
        _ => "This section is coming soon."
    };

    public bool IsHomeSelected => SelectedNav == "Home";
    public bool IsLibrarySelected => SelectedNav == "Library";
    public bool IsDiscoverSelected => SelectedNav == "Discover";
    public bool IsSkinsSelected => SelectedNav == "Skins";
    public bool IsServersSelected => SelectedNav == "Servers";
    public bool IsSettingsSelected => SelectedNav == "Settings";
    public bool IsAccountsSelected => SelectedNav == "Accounts";

    partial void OnSelectedInstanceChanged(InstanceEntryViewModel? value)
    {
        foreach (var instance in PinnedInstances)
        {
            instance.IsSelected = ReferenceEquals(instance, value);
        }
    }

    partial void OnSelectedNavChanged(string value)
    {
        OnPropertyChanged(nameof(CurrentPageTitle));
        OnPropertyChanged(nameof(CurrentPageDescription));
        OnPropertyChanged(nameof(IsHomeSelected));
        OnPropertyChanged(nameof(IsLibrarySelected));
        OnPropertyChanged(nameof(IsDiscoverSelected));
        OnPropertyChanged(nameof(IsSkinsSelected));
        OnPropertyChanged(nameof(IsServersSelected));
        OnPropertyChanged(nameof(IsSettingsSelected));
        OnPropertyChanged(nameof(IsAccountsSelected));
    }

    [RelayCommand]
    private void SelectInstance(InstanceEntryViewModel? instance)
    {
        if (instance is null)
        {
            return;
        }

        SelectedInstance = instance;
        StatusText = $"Selected {instance.Name}.";
        if (SelectedNav != "Home")
        {
            SelectedNav = "Home";
        }
    }

    private async Task LoadInstancesAsync()
    {
        try
        {
            var instances = await _instanceStore.LoadAsync().ConfigureAwait(true);
            PinnedInstances.Clear();
            foreach (var instance in instances)
            {
                PinnedInstances.Add(InstanceEntryViewModel.FromModel(instance));
            }

            _instanceCounter = PinnedInstances.Count;
            SelectedInstance = PinnedInstances.FirstOrDefault();
            StatusText = SelectedInstance is null
                ? "No instances yet. Create your first one to get started."
                : $"Selected {SelectedInstance.Name}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Could not load instances: {ex.Message}";
        }
    }

    private async Task PersistInstancesAsync()
    {
        var models = PinnedInstances
            .Select((vm, index) =>
            {
                vm.SortOrder = index;
                return vm.ToModel();
            })
            .ToList();
        await _instanceStore.SaveAsync(models).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task CreateInstanceAsync()
    {
        _instanceCounter++;
        var name = $"Instance {_instanceCounter.ToString(CultureInfo.InvariantCulture)}";
        var instance = new InstanceEntryViewModel(
            id: Guid.NewGuid().ToString("N"),
            name: name,
            version: "Latest release",
            loader: "Vanilla",
            details: "Ready to configure");

        PinnedInstances.Add(instance);
        SelectedInstance = instance;
        SelectedNav = "Home";
        StatusText = $"Created {name}. Version and loader setup will be available in upcoming milestones.";

        try
        {
            await PersistInstancesAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusText = $"Created {name}, but could not save it: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RemoveSelectedInstanceAsync()
    {
        if (SelectedInstance is null)
        {
            StatusText = "There is no instance to remove.";
            return;
        }

        var removed = SelectedInstance;
        var index = PinnedInstances.IndexOf(removed);
        PinnedInstances.Remove(removed);

        if (PinnedInstances.Count == 0)
        {
            SelectedInstance = null;
            StatusText = $"Removed {removed.Name}. Create a new instance to get started.";
        }
        else
        {
            var nextIndex = Math.Clamp(index, 0, PinnedInstances.Count - 1);
            SelectedInstance = PinnedInstances[nextIndex];
            StatusText = $"Removed {removed.Name}.";
        }

        try
        {
            await PersistInstancesAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusText = $"Removed {removed.Name}, but could not save changes: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task PlayAsync()
    {
        if (SelectedInstance is null)
        {
            await CreateInstanceAsync().ConfigureAwait(true);
            return;
        }

        IsPreparingLaunch = !IsPreparingLaunch;
        StatusText = IsPreparingLaunch
            ? $"Preparing {SelectedInstance.Name}... Launching will be available in Milestone 4."
            : $"Ready to launch {SelectedInstance.Name}.";
    }

    [RelayCommand]
    private void Navigate(string? destination)
    {
        if (string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        SelectedNav = destination;
        StatusText = destination switch
        {
            "Home" when SelectedInstance is null => "No instances yet. Create your first one to get started.",
            "Home" => $"Selected {SelectedInstance.Name}.",
            "Library" => "Library is coming soon. You can create and select instances from the dock for now.",
            "Discover" => "Discover is coming soon. Modrinth and CurseForge integration arrives in Milestone 12.",
            "Skins" => "Skins are coming soon. Skin management arrives in Milestone 13.",
            "Servers" => "Servers are coming soon. Server list and quick-join arrive in Milestone 13.",
            "Settings" => "Settings are coming soon. Full settings pages arrive in upcoming milestones.",
            "Accounts" => "Account sign-in is coming soon. Microsoft authentication arrives in Milestone 3.",
            _ => $"{destination} is coming soon."
        };
    }

    [RelayCommand]
    private void OpenInstanceSettings()
    {
        if (SelectedInstance is null)
        {
            StatusText = "Create an instance first, then you can configure it.";
            Navigate("Library");
            return;
        }

        SelectedNav = "Settings";
        StatusText = $"Instance settings for {SelectedInstance.Name} will be available in Milestone 5.";
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        try
        {
            await _configService.SaveAsync().ConfigureAwait(true);
            StatusText = "Settings saved.";
        }
        catch (Exception ex)
        {
            StatusText = $"Could not save settings: {ex.Message}";
        }
    }
}

public partial class InstanceEntryViewModel : ObservableObject
{
    public InstanceEntryViewModel(string id, string name, string version, string loader, string details)
    {
        Id = id;
        Name = name;
        Version = version;
        Loader = loader;
        Details = details;
    }

    public string Id { get; }
    public string Name { get; }
    public string Version { get; }
    public string Loader { get; }
    public string Details { get; }
    public int SortOrder { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
    public string ShortName => Name.Length > 10 ? Name[..10] : Name;

    public static InstanceEntryViewModel FromModel(MinecraftInstance instance)
    {
        return new InstanceEntryViewModel(instance.Id, instance.Name, instance.MinecraftVersion, instance.Loader, "Ready to configure")
        {
            SortOrder = instance.SortOrder,
        };
    }

    public MinecraftInstance ToModel()
    {
        return new MinecraftInstance
        {
            Id = Id,
            Name = Name,
            MinecraftVersion = Version,
            Loader = Loader,
            SortOrder = SortOrder,
        };
    }
}
