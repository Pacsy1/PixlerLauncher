using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.Core.Services;

namespace Pixler.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    public MainWindowViewModel(IAppPaths appPaths)
    {
        DataRoot = appPaths.DataRoot;
        IsPortable = appPaths.IsPortable;
        StatusText = "Ready. Create an instance to get started.";

        PinnedInstances =
        [
            new InstanceSlotViewModel(1, "Survival", "1.21.4", "Fabric", "47 mods · played 38 h", true),
            new InstanceSlotViewModel(2, "Create", "1.20.1", "Forge", "126 mods · played 12 h", false),
            new InstanceSlotViewModel(3, "Vanilla", "1.21.4", "Vanilla", "No mods · played 4 h", false),
            new InstanceSlotViewModel(4, "Snapshot", "24w14a", "Vanilla", "Testing latest snapshot", false),
            new InstanceSlotViewModel(5, "Skyblock", "1.20.4", "Quilt", "32 mods · played 9 h", false),
            new InstanceSlotViewModel(6, "Empty slot", "", "", "Pin an instance here", false, isEmpty: true),
            new InstanceSlotViewModel(7, "Empty slot", "", "", "Pin an instance here", false, isEmpty: true),
            new InstanceSlotViewModel(8, "Empty slot", "", "", "Pin an instance here", false, isEmpty: true),
            new InstanceSlotViewModel(9, "Empty slot", "", "", "Pin an instance here", false, isEmpty: true),
        ];

        SelectedInstance = PinnedInstances[0];
        SelectedNav = "Home";
    }

    public static string Title => "Pixler Launcher";

    public ObservableCollection<InstanceSlotViewModel> PinnedInstances { get; }

    [ObservableProperty]
    public partial InstanceSlotViewModel SelectedInstance { get; set; }

    [ObservableProperty]
    public partial string SelectedNav { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial string DataRoot { get; set; }

    [ObservableProperty]
    public partial bool IsPortable { get; set; }

    [ObservableProperty]
    public partial bool IsLaunching { get; set; }

    [ObservableProperty]
    public partial string PlayButtonText { get; set; } = "Play";

    public string SelectedSummary => SelectedInstance.IsEmpty
        ? "Choose an instance slot to pin an instance for quick launch."
        : $"{SelectedInstance.Loader} · {SelectedInstance.Details}";

    public string SelectedVersionLine => SelectedInstance.IsEmpty
        ? "No instance selected"
        : $"Minecraft {SelectedInstance.Version}";

    partial void OnSelectedInstanceChanged(InstanceSlotViewModel value)
    {
        foreach (var slot in PinnedInstances)
        {
            slot.IsSelected = ReferenceEquals(slot, value);
        }

        OnPropertyChanged(nameof(SelectedSummary));
        OnPropertyChanged(nameof(SelectedVersionLine));
        StatusText = value.IsEmpty ? "Select a pinned instance or create a new one." : $"Selected {value.Name} ({value.Version}).";
    }

    [RelayCommand]
    private void SelectSlot(InstanceSlotViewModel? slot)
    {
        if (slot is null || slot.IsEmpty)
        {
            StatusText = "This slot is empty. Instance pinning will be available in a later milestone.";
            return;
        }

        SelectedInstance = slot;
    }

    [RelayCommand]
    private void Play()
    {
        if (SelectedInstance.IsEmpty)
        {
            StatusText = "No instance selected. Create or pin an instance first.";
            return;
        }

        // Milestone 1-4 placeholder: real launch pipeline comes later.
        IsLaunching = !IsLaunching;
        PlayButtonText = IsLaunching ? "Preparing..." : "Play";
        StatusText = IsLaunching
            ? $"Preparing {SelectedInstance.Name}... (launch pipeline arrives in Milestone 4)"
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
        StatusText = destination == "Home"
            ? $"Selected {SelectedInstance.Name}."
            : $"{destination} is coming in a later milestone.";
    }
}

public partial class InstanceSlotViewModel : ObservableObject
{
    public InstanceSlotViewModel(int slotNumber, string name, string version, string loader, string details, bool isSelected, bool isEmpty = false)
    {
        SlotNumber = slotNumber;
        Name = name;
        Version = version;
        Loader = loader;
        Details = details;
        IsSelected = isSelected;
        IsEmpty = isEmpty;
    }

    public int SlotNumber { get; }
    public string Name { get; }
    public string Version { get; }
    public string Loader { get; }
    public string Details { get; }
    public bool IsEmpty { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string SlotLabel => SlotNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string DisplayName => IsEmpty ? "Empty" : Name;
    public string ShortName => IsEmpty ? "+" : (Name.Length > 8 ? Name[..8] : Name);
}
