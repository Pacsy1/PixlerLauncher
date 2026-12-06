using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.App.Services;
using Pixler.Content;

namespace Pixler.App.ViewModels;

public partial class DiscoverPageViewModel : PageViewModel
{
    private readonly IShell _shell;
    private readonly ModrinthClient _modrinth;
    private readonly CurseForgeClient _curseForge;
    private readonly IContentInstaller _installer;
    private readonly IShellService _shellService;

    private int _page;

    public DiscoverPageViewModel(IShell shell, ModrinthClient modrinth, CurseForgeClient curseForge, IContentInstaller installer, IShellService shellService)
    {
        _shell = shell;
        _modrinth = modrinth;
        _curseForge = curseForge;
        _installer = installer;
        _shellService = shellService;

        Results = [];
        Versions = [];
        SelectedSource = "Modrinth";
        SelectedKind = "Mods";
        SelectedSort = "Relevance";
        StatusText = "Search Modrinth for mods, modpacks, resource packs, and shaders.";
        _shell.StateChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(RefreshTarget);
    }

    public override string Key => "Discover";
    public override string Title => "Discover";
    public override string Description => "Find something new for your worlds.";

    public ObservableCollection<ContentProjectViewModel> Results { get; }
    public ObservableCollection<ContentVersionViewModel> Versions { get; }

    public IReadOnlyList<string> Sources { get; } = ["Modrinth", "CurseForge"];
    public IReadOnlyList<string> Kinds { get; } = ["Mods", "Modpacks", "Resource packs", "Shaders"];
    public IReadOnlyList<string> Sorts { get; } = ["Relevance", "Downloads", "Newest", "Updated"];

    [ObservableProperty]
    public partial string SelectedSource { get; set; }

    [ObservableProperty]
    public partial string SelectedKind { get; set; }

    [ObservableProperty]
    public partial string SelectedSort { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string GameVersion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Loader { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial string TotalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ContentProjectViewModel? SelectedProject { get; set; }

    [ObservableProperty]
    public partial ContentVersionViewModel? SelectedVersion { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingVersions { get; set; }

    [ObservableProperty]
    public partial string VersionStatus { get; set; } = "Choose a project to see versions.";

    [ObservableProperty]
    public partial string CurseForgeKeyInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    public partial string InstallMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double InstallPercent { get; set; }

    public bool IsCurseForge => SelectedSource == "CurseForge";
    public bool NeedsCurseForgeKey => IsCurseForge && !HasCurseForgeKey;
    public bool HasCurseForgeKey => CurseForgeClient.HasKey(_shell.Config);
    public bool HasResults => Results.Count > 0;
    public bool HasProject => SelectedProject is not null;
    public bool HasVersions => Versions.Count > 0;
    public bool CanGoPrevious => _page > 0 && !IsBusy;
    public bool CanGoNext => Results.Count > 0 && (_page + 1) * PageSize < TotalResults && !IsBusy;
    public bool ShowSearchEmpty => !IsBusy && Results.Count == 0;
    public bool ShowKeyWarning => NeedsCurseForgeKey;
    public static int PageSize => 20;

    private int TotalResults { get; set; }

    public string TargetLine => _shell.SelectedInstance is { } instance
        ? $"Installs into {instance.Name} · Minecraft {instance.MinecraftVersion}"
        : "Select or create an instance before installing.";

    public bool HasTarget => _shell.SelectedInstance is not null;

    partial void OnSelectedSourceChanged(string value)
    {
        OnPropertyChanged(nameof(IsCurseForge));
        OnPropertyChanged(nameof(NeedsCurseForgeKey));
        OnPropertyChanged(nameof(HasCurseForgeKey));
        OnPropertyChanged(nameof(ShowKeyWarning));
        _page = 0;
        Results.Clear();
        SelectedProject = null;
        Versions.Clear();
        StatusText = value == "CurseForge" && !HasCurseForgeKey
            ? "CurseForge needs a free API key. Add one below or in Settings."
            : $"Search {value}.";
    }

    partial void OnSearchTextChanged(string value) => _ = DebouncedSearchAsync();

    private CancellationTokenSource? _searchCts;

    private async Task DebouncedSearchAsync()
    {
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        try
        {
            await Task.Delay(450, cts.Token).ConfigureAwait(true);
            if (!cts.IsCancellationRequested)
            {
                await SearchAsync(resetPage: true).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
            // typing continues
        }
    }

    public override async Task OnActivatedAsync()
    {
        RefreshTarget();
        var instance = _shell.SelectedInstance;
        if (instance is not null)
        {
            if (string.IsNullOrWhiteSpace(GameVersion))
            {
                GameVersion = instance.MinecraftVersion;
            }

            if (string.IsNullOrWhiteSpace(Loader) && instance.Loader is "Fabric" or "Quilt")
            {
                Loader = instance.Loader.ToLowerInvariant();
            }
        }

        if (Results.Count == 0 && !NeedsCurseForgeKey && !IsBusy)
        {
            _ = SearchAsync(resetPage: true);
        }

        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task SearchAsync() => await SearchAsync(resetPage: true).ConfigureAwait(true);

    private async Task SearchAsync(bool resetPage)
    {
        if (NeedsCurseForgeKey)
        {
            StatusText = "Add a CurseForge API key first.";
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        if (resetPage)
        {
            _page = 0;
        }

        try
        {
            var query = new ContentSearchQuery(
                SearchText?.Trim() ?? string.Empty,
                MapKind(SelectedKind),
                string.IsNullOrWhiteSpace(GameVersion) ? null : GameVersion.Trim(),
                string.IsNullOrWhiteSpace(Loader) ? null : Loader.Trim(),
                _page * PageSize,
                PageSize,
                MapSort(SelectedSort));

            var client = IsCurseForge ? (IContentClient)_curseForge : _modrinth;
            var result = await client.SearchAsync(query).ConfigureAwait(true);

            Results.Clear();
            foreach (var project in result.Items)
            {
                Results.Add(new ContentProjectViewModel(project));
            }

            TotalResults = result.Total;
            SelectedProject = Results.FirstOrDefault();
            Serilog.Log.Information("Search {Source} '{Query}' -> {Count} of {Total}", SelectedSource, SearchText, Results.Count, TotalResults);
            StatusText = Results.Count == 0
                ? "No projects matched. Try a broader search."
                : $"Showing {Results.Count} of {TotalResults} results.";
            TotalText = TotalResults > 0 ? $"{TotalResults:N0} projects" : string.Empty;
        }
        catch (CurseForgeApiKeyException ex)
        {
            StatusText = ex.Message;
            _shell.ShowToast(ex.Message, ToastKind.Warning);
        }
        catch (Exception ex)
        {
            StatusText = $"Search failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            RaiseResultFlags();
        }
    }

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!CanGoNext)
        {
            return;
        }

        _page++;
        await SearchAsync(resetPage: false).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task PreviousPageAsync()
    {
        if (!CanGoPrevious)
        {
            return;
        }

        _page--;
        await SearchAsync(resetPage: false).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task SaveCurseForgeKeyAsync()
    {
        if (string.IsNullOrWhiteSpace(CurseForgeKeyInput))
        {
            _shell.ShowToast("Paste a CurseForge API key first.", ToastKind.Warning);
            return;
        }

        _shell.Config.Current.Network.CurseForgeApiKey = CurseForgeKeyInput.Trim();
        await _shell.SaveConfigAsync().ConfigureAwait(true);
        CurseForgeKeyInput = string.Empty;
        OnPropertyChanged(nameof(NeedsCurseForgeKey));
        OnPropertyChanged(nameof(HasCurseForgeKey));
        OnPropertyChanged(nameof(ShowKeyWarning));
        _shell.ShowToast("CurseForge API key saved.", ToastKind.Success);
        if (IsCurseForge)
        {
            await SearchAsync(resetPage: true).ConfigureAwait(true);
        }
    }

    partial void OnSelectedProjectChanged(ContentProjectViewModel? value)
    {
        Versions.Clear();
        SelectedVersion = null;
        if (value is null)
        {
            VersionStatus = "Choose a project to see versions.";
            RaiseProjectFlags();
            return;
        }

        VersionStatus = "Loading versions...";
        RaiseProjectFlags();
        _ = LoadVersionsAsync(value);
    }

    private async Task LoadVersionsAsync(ContentProjectViewModel project)
    {
        IsLoadingVersions = true;
        try
        {
            var client = project.Project.Source == ContentSource.CurseForge ? (IContentClient)_curseForge : _modrinth;
            var versions = await client.GetVersionsAsync(
                project.Project,
                string.IsNullOrWhiteSpace(GameVersion) ? null : GameVersion.Trim(),
                string.IsNullOrWhiteSpace(Loader) ? null : Loader.Trim()).ConfigureAwait(true);

            Versions.Clear();
            foreach (var version in versions.OrderByDescending(v => v.Id).Take(60))
            {
                Versions.Add(new ContentVersionViewModel(version));
            }

            SelectedVersion = Versions.FirstOrDefault();
            VersionStatus = Versions.Count == 0
                ? "No compatible versions for this instance's version and loader."
                : $"{Versions.Count} compatible version{(Versions.Count == 1 ? string.Empty : "s")}.";
        }
        catch (CurseForgeApiKeyException ex)
        {
            VersionStatus = ex.Message;
        }
        catch (Exception ex)
        {
            VersionStatus = $"Could not load versions: {ex.Message}";
        }
        finally
        {
            IsLoadingVersions = false;
            RaiseProjectFlags();
        }
    }

    [RelayCommand]
    private async Task InstallAsync(ContentVersionViewModel? versionVm)
    {
        var version = (versionVm ?? SelectedVersion)?.Version;
        var project = SelectedProject?.Project;
        if (version is null || project is null)
        {
            _shell.ShowToast("Choose a project and version first.", ToastKind.Warning);
            return;
        }

        if (IsInstalling)
        {
            return;
        }

        IsInstalling = true;
        InstallPercent = 0;
        InstallMessage = "Preparing...";
        try
        {
            InstanceViewModel? target = null;
            if (version.Kind == ContentKind.Modpack)
            {
                InstallMessage = "Inspecting modpack...";
                var info = await _installer.ReadModpackInfoAsync(project, version).ConfigureAwait(true);
                if (info is not null && !string.IsNullOrWhiteSpace(info.MinecraftVersion))
                {
                    target = await _shell.AddInstanceAsync(
                        string.IsNullOrWhiteSpace(info.Name) ? project.Name : info.Name,
                        info.MinecraftVersion,
                        string.IsNullOrWhiteSpace(info.Loader) ? "Vanilla" : info.Loader,
                        info.LoaderVersion).ConfigureAwait(true);
                    _shell.ShowToast($"Created instance for {project.Name}.", ToastKind.Success);
                }
            }

            target ??= _shell.SelectedInstance;
            if (target is null)
            {
                target = await _shell.PromptCreateInstanceAsync(project.Name).ConfigureAwait(true);
            }

            if (target is null)
            {
                _shell.ShowToast("Pick an instance to install into.", ToastKind.Warning);
                return;
            }

            if (_shell.SelectedInstance?.Id != target.Id)
            {
                _shell.SelectInstance(target);
            }

            var progress = new Progress<ContentInstallProgress>(p =>
            {
                InstallMessage = p.Message;
                InstallPercent = p.Fraction;
            });

            await _installer.InstallAsync(project, version, target.Model, progress).ConfigureAwait(true);
            InstallMessage = "Installed.";
            InstallPercent = 1;
            _shell.ShowToast($"{project.Name} installed into {target.Name}.", ToastKind.Success);
            target.Refresh();
            await _shell.SaveInstancesAsync().ConfigureAwait(true);
        }
        catch (CurseForgeApiKeyException ex)
        {
            _shell.ShowToast(ex.Message, ToastKind.Warning);
            InstallMessage = ex.Message;
        }
        catch (Exception ex)
        {
            _shell.ShowToast($"Install failed: {ex.Message}", ToastKind.Danger);
            InstallMessage = ex.Message;
        }
        finally
        {
            IsInstalling = false;
        }
    }

    [RelayCommand]
    private void OpenProject(ContentProjectViewModel? projectVm)
    {
        var project = (projectVm ?? SelectedProject)?.Project;
        if (project is null)
        {
            return;
        }

        var url = project.Source == ContentSource.CurseForge
            ? $"https://www.curseforge.com/minecraft/{CurseForgePath(project.Kind)}/{project.Slug}"
            : $"https://modrinth.com/{ModrinthPath(project.Kind)}/{project.Slug}";
        _shellService.OpenUrl(url);
    }

    [RelayCommand]
    private void UseInstanceFilters()
    {
        var instance = _shell.SelectedInstance;
        if (instance is null)
        {
            return;
        }

        GameVersion = instance.MinecraftVersion;
        Loader = instance.Loader is "Fabric" or "Quilt" ? instance.Loader.ToLowerInvariant() : string.Empty;
        _ = SearchAsync(resetPage: true);
    }

    private void RefreshTarget()
    {
        OnPropertyChanged(nameof(TargetLine));
        OnPropertyChanged(nameof(HasTarget));
    }

    private void RaiseResultFlags()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ShowSearchEmpty));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoPrevious));
    }

    private void RaiseProjectFlags()
    {
        OnPropertyChanged(nameof(HasProject));
        OnPropertyChanged(nameof(HasVersions));
    }

    private static ContentKind MapKind(string? kind) => kind switch
    {
        "Modpacks" => ContentKind.Modpack,
        "Resource packs" => ContentKind.ResourcePack,
        "Shaders" => ContentKind.Shader,
        _ => ContentKind.Mod,
    };

    private static string MapSort(string? sort) => sort switch
    {
        "Downloads" => "downloads",
        "Newest" => "newest",
        "Updated" => "updated",
        _ => "relevance",
    };

    private static string ModrinthPath(ContentKind kind) => kind switch
    {
        ContentKind.Modpack => "modpack",
        ContentKind.ResourcePack => "resourcepack",
        ContentKind.Shader => "shader",
        ContentKind.DataPack => "datapack",
        _ => "mod",
    };

    private static string CurseForgePath(ContentKind kind) => kind switch
    {
        ContentKind.Modpack => "modpacks",
        ContentKind.ResourcePack => "texture-packs",
        ContentKind.Shader => "shaders",
        ContentKind.DataPack => "data-packs",
        _ => "mc-mods",
    };
}

public sealed partial class ContentProjectViewModel : ObservableObject
{
    private static readonly HttpClient IconHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    public ContentProjectViewModel(ContentProject project)
    {
        Project = project;
        if (!string.IsNullOrWhiteSpace(project.IconUrl))
        {
            _ = LoadIconAsync(project.IconUrl!);
        }
    }

    public ContentProject Project { get; }
    public string Name => Project.Name;
    public string Author => Project.Author;
    public string Description => Project.Description;
    public string? IconUrl => Project.IconUrl;
    public string Initial => string.IsNullOrWhiteSpace(Project.Name) ? "?" : Project.Name[..1].ToUpperInvariant();
    public string DownloadText => Project.DownloadText;
    public string SourceLabel => Project.Source == ContentSource.CurseForge ? "CurseForge" : "Modrinth";
    public string KindLabel => Project.Kind switch
    {
        ContentKind.Modpack => "Modpack",
        ContentKind.ResourcePack => "Resource pack",
        ContentKind.Shader => "Shader",
        ContentKind.DataPack => "Data pack",
        _ => "Mod",
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIcon))]
    public partial Bitmap? Icon { get; set; }

    public bool HasIcon => Icon is not null;

    public string CategoriesText => Project.Categories.Count == 0
        ? KindLabel
        : $"{KindLabel} · {string.Join(", ", Project.Categories.Take(3))}";

    private async Task LoadIconAsync(string url)
    {
        try
        {
            await using var stream = await IconHttp.GetStreamAsync(url).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer).ConfigureAwait(false);
            buffer.Position = 0;
            Icon = new Bitmap(buffer);
        }
        catch
        {
            // A missing icon is cosmetic; results stay usable without it.
        }
    }
}

public sealed class ContentVersionViewModel
{
    public ContentVersionViewModel(ContentVersion version)
    {
        Version = version;
    }

    public ContentVersion Version { get; }
    public string Name => Version.Name;
    public string Number => Version.VersionNumber;
    public string Display => $"{Version.VersionNumber} · {Version.Name}";
    public string GameVersionsText => Version.GameVersions.Count == 0
        ? "Any version"
        : string.Join(", ", Version.GameVersions.Take(4));
    public string LoadersText => Version.Loaders.Count == 0
        ? "Any loader"
        : string.Join(", ", Version.Loaders);
    public string FileSizeText => ContentMapping.FormatBytes(Version.FileSize);
}
