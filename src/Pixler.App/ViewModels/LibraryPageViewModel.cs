using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.App.Services;
using Pixler.Core.Instances;

namespace Pixler.App.ViewModels;

public partial class LibraryPageViewModel : PageViewModel
{
    private readonly IShell _shell;
    private readonly IInstanceStore _store;
    private readonly IShellService _shellService;
    private readonly Pixler.Core.Launch.ILauncherService _launcher;

    public LibraryPageViewModel(IShell shell, IInstanceStore store, IShellService shellService, Pixler.Core.Launch.ILauncherService launcher)
    {
        _shell = shell;
        _store = store;
        _shellService = shellService;
        _launcher = launcher;

        Filtered = [];
        _shell.StateChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
        _shell.Instances.CollectionChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
        IsGridView = !string.Equals(_shell.Config.Current.Ui.LibraryView, "list", StringComparison.OrdinalIgnoreCase);
        Refresh();
    }

    public override string Key => "Library";
    public override string Title => "Library";
    public override string Description => "Every instance, kept in its own world.";

    public ObservableCollection<InstanceViewModel> Filtered { get; }
    public bool IsGridView { get; private set; }
    public bool IsListMode => !IsGridView;

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    public bool HasInstances => Filtered.Count > 0;
    public bool IsEmpty => Filtered.Count == 0;
    public bool IsLibraryEmpty => _shell.Instances.Count == 0;
    public string CountText => _shell.Instances.Count switch
    {
        0 => "No instances",
        1 => "1 instance",
        _ => $"{_shell.Instances.Count} instances",
    };

    public string FilterText => string.IsNullOrWhiteSpace(SearchQuery)
        ? CountText
        : $"{Filtered.Count} of {_shell.Instances.Count} match";

    public InstanceViewModel? SelectedInstance => _shell.SelectedInstance;
    public bool HasSelection => SelectedInstance is not null;
    public string SelectedName => SelectedInstance?.Name ?? "Nothing selected";
    public string SelectedLine => SelectedInstance?.LoaderLine ?? "Select an instance to see details.";

    public override Task OnActivatedAsync()
    {
        Refresh();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task CreateInstanceAsync()
    {
        await _shell.PromptCreateInstanceAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private void ToggleView()
    {
        IsGridView = !IsGridView;
        _shell.Config.Current.Ui.LibraryView = IsGridView ? "grid" : "list";
        _ = _shell.SaveConfigAsync();
        OnPropertyChanged(nameof(IsGridView));
        OnPropertyChanged(nameof(IsListMode));
    }

    [RelayCommand]
    private void SelectInstance(InstanceViewModel? instance)
    {
        if (instance is not null)
        {
            _shell.SelectInstance(instance);
            Refresh();
        }
    }

    [RelayCommand]
    private void OpenInstance(InstanceViewModel? instance)
    {
        var target = instance ?? _shell.SelectedInstance;
        if (target is not null)
        {
            _shell.OpenInstance(target);
        }
    }

    [RelayCommand]
    private async Task PlayInstanceAsync(InstanceViewModel? instance)
    {
        if (_launcher.IsRunning)
        {
            _shell.ShowToast("A game is already running. Stop it first.", ToastKind.Warning);
            return;
        }

        var target = instance ?? _shell.SelectedInstance;
        if (target is null)
        {
            _shell.ShowToast("Select an instance to play.", ToastKind.Warning);
            return;
        }

        _shell.SelectInstance(target);
        await _shell.LaunchAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task DeleteInstanceAsync(InstanceViewModel? instance)
    {
        var target = instance ?? _shell.SelectedInstance;
        if (target is null)
        {
            return;
        }

        if (_launcher.IsRunning && _launcher.RunningInstanceId == target.Id)
        {
            _shell.ShowToast("Stop the game before deleting this instance.", ToastKind.Warning);
            return;
        }

        var confirmed = await _shell.ConfirmAsync(
            $"Delete {target.Name}?",
            "The instance and its game files will be removed from this computer. This cannot be undone.",
            "Delete instance",
            danger: true).ConfigureAwait(true);

        if (!confirmed)
        {
            return;
        }

        try
        {
            await _shell.DeleteInstanceAsync(target, deleteData: true).ConfigureAwait(true);
            _shell.ShowToast($"Deleted {target.Name}.", ToastKind.Success);
            Refresh();
        }
        catch (Exception ex)
        {
            _shell.ShowToast($"Could not delete instance: {ex.Message}", ToastKind.Danger);
        }
    }

    [RelayCommand]
    private async Task DuplicateInstanceAsync(InstanceViewModel? instance)
    {
        var target = instance ?? _shell.SelectedInstance;
        if (target is null)
        {
            return;
        }

        try
        {
            var copy = await _shell.AddInstanceAsync(
                $"{target.Name} copy",
                target.MinecraftVersion,
                target.Loader,
                target.LoaderVersion).ConfigureAwait(true);

            copy.Model.MinMemoryMb = target.Model.MinMemoryMb;
            copy.Model.MaxMemoryMb = target.Model.MaxMemoryMb;
            copy.Model.JvmArgs = target.Model.JvmArgs;
            copy.Model.Notes = target.Model.Notes;
            copy.Model.JavaPath = target.Model.JavaPath;
            copy.Refresh();
            await _shell.SaveInstancesAsync().ConfigureAwait(true);
            _shell.ShowToast($"Duplicated {target.Name}.", ToastKind.Success);
            Refresh();
        }
        catch (Exception ex)
        {
            _shell.ShowToast($"Could not duplicate instance: {ex.Message}", ToastKind.Danger);
        }
    }

    [RelayCommand]
    private async Task TogglePinAsync(InstanceViewModel? instance)
    {
        var target = instance ?? _shell.SelectedInstance;
        if (target is null)
        {
            return;
        }

        target.Model.IsPinned = !target.Model.IsPinned;
        await _shell.SaveInstancesAsync().ConfigureAwait(true);
        target.Refresh();
        _shell.ShowToast(target.Model.IsPinned ? $"Pinned {target.Name}." : $"Unpinned {target.Name}.", ToastKind.Success);
    }

    [RelayCommand]
    private void OpenFolder(InstanceViewModel? instance)
    {
        var target = instance ?? _shell.SelectedInstance;
        var path = target is null
            ? _shell.Paths.InstancesDirectory
            : Path.Combine(_shell.Paths.InstancesDirectory, target.Id);
        _shellService.OpenPath(path);
    }

    [RelayCommand]
    private void ClearSearch() => SearchQuery = string.Empty;

    [RelayCommand]
    private void ReloadList() => Refresh();

    public void Refresh()
    {
        ApplyFilter();
        OnPropertyChanged(nameof(SelectedInstance));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedName));
        OnPropertyChanged(nameof(SelectedLine));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsLibraryEmpty));
        OnPropertyChanged(nameof(IsGridView));
        OnPropertyChanged(nameof(IsListMode));
    }

    private void ApplyFilter()
    {
        var query = SearchQuery?.Trim() ?? string.Empty;
        var items = _shell.Instances.AsEnumerable();
        if (query.Length > 0)
        {
            items = items.Where(i =>
                i.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.MinecraftVersion.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.Loader.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        Filtered.Clear();
        foreach (var item in items)
        {
            Filtered.Add(item);
        }

        OnPropertyChanged(nameof(HasInstances));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(FilterText));
        OnPropertyChanged(nameof(IsLibraryEmpty));
    }
}
