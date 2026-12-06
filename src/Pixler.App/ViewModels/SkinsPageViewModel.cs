using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.App.Services;
using Pixler.Auth;
using Pixler.Core.Skins;

namespace Pixler.App.ViewModels;

public partial class SkinsPageViewModel : PageViewModel
{
    private readonly IShell _shell;
    private readonly ISkinService _skins;
    private readonly IAccountManager _accounts;
    private readonly IShellService _shellService;

    public SkinsPageViewModel(IShell shell, ISkinService skins, IAccountManager accounts, IShellService shellService)
    {
        _shell = shell;
        _skins = skins;
        _accounts = accounts;
        _shellService = shellService;
        Library = [];
        Variants = ["classic", "slim"];
        SelectedVariant = "classic";
        _accounts.Changed += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
    }

    public override string Key => "Skins";
    public override string Title => "Skins";
    public override string Description => "Your look, previewed.";

    public ObservableCollection<SkinItemViewModel> Library { get; }
    public IReadOnlyList<string> Variants { get; }

    [ObservableProperty]
    public partial SkinItemViewModel? SelectedSkin { get; set; }

    [ObservableProperty]
    public partial string SelectedVariant { get; set; }

    [ObservableProperty]
    public partial Bitmap? CurrentSkin { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Import a 64x64 PNG skin to get started.";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public bool HasCurrentSkin => CurrentSkin is not null;
    public bool HasLibrary => Library.Count > 0;
    public bool HasNoLibrary => Library.Count == 0;
    public bool HasSelection => SelectedSkin is not null;
    public bool HasAccount => _accounts.ActiveAccount is not null;
    public bool IsMicrosoftAccount => _accounts.ActiveAccount?.IsMicrosoft == true;
    public string AccountName => _accounts.ActiveAccount?.Username ?? "No account selected";
    public string AccountLine => _accounts.ActiveAccount is { } account
        ? account.IsMicrosoft ? "Microsoft account" : "Offline profile (skin changes need Microsoft)"
        : "Sign in to apply skins.";
    public bool CanApply => HasSelection && IsMicrosoftAccount && !IsBusy;

    public override async Task OnActivatedAsync()
    {
        await ReloadAsync().ConfigureAwait(true);
        await LoadAccountSkinAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        var path = await _shellService.PickImageAsync("Choose a Minecraft skin").ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var entry = await _skins.ImportAsync(path).ConfigureAwait(true);
            await ReloadAsync(entry.Path).ConfigureAwait(true);
            StatusMessage = $"Imported {entry.Name}.";
            _shell.ShowToast("Skin imported.", ToastKind.Success);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            _shell.ShowToast(ex.Message, ToastKind.Warning);
        }
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (SelectedSkin is null)
        {
            StatusMessage = "Choose a skin from your library first.";
            return;
        }

        var account = _accounts.ActiveAccount;
        if (account?.IsMicrosoft != true || string.IsNullOrWhiteSpace(account.AccessToken))
        {
            _shell.ShowToast("Sign in with Microsoft to change your skin.", ToastKind.Warning);
            _shell.Navigate("Accounts");
            return;
        }

        IsBusy = true;
        StatusMessage = "Uploading skin...";
        try
        {
            await _accounts.RefreshActiveAsync(ResolveClientId()).ConfigureAwait(true);
            account = _accounts.ActiveAccount;
            if (account?.AccessToken is null)
            {
                StatusMessage = "Your session expired. Sign in again.";
                _shell.Navigate("Accounts");
                return;
            }

            var bytes = await File.ReadAllBytesAsync(SelectedSkin.Path).ConfigureAwait(true);
            await _skins.ApplyAsync(account.AccessToken, bytes, SelectedVariant).ConfigureAwait(true);
            StatusMessage = "Skin applied.";
            _shell.ShowToast("Skin applied to your account.", ToastKind.Success);
            await _accounts.UpdateProfileAsync(account).ConfigureAwait(true);
            await LoadAccountSkinAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            _shell.ShowToast(ex.Message, ToastKind.Danger);
        }
        finally
        {
            IsBusy = false;
            RaiseFlags();
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(SkinItemViewModel? skin)
    {
        var target = skin ?? SelectedSkin;
        if (target is null)
        {
            return;
        }

        var confirmed = await _shell.ConfirmAsync(
            $"Delete {target.Name}?",
            "The skin is removed from your local Pixler library.",
            "Delete skin",
            danger: true).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        await _skins.DeleteAsync(target.Entry).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
        _shell.ShowToast("Skin deleted.", ToastKind.Success);
    }

    [RelayCommand]
    private async Task RefreshAccountSkinAsync()
    {
        await LoadAccountSkinAsync().ConfigureAwait(true);
    }

    private async Task ReloadAsync(string? selectPath = null)
    {
        var entries = await _skins.ListAsync().ConfigureAwait(true);
        var selected = selectPath ?? SelectedSkin?.Path;
        Library.Clear();
        SkinItemViewModel? toSelect = null;
        foreach (var entry in entries)
        {
            var item = new SkinItemViewModel(entry);
            Library.Add(item);
            if (selected is not null && string.Equals(entry.Path, selected, StringComparison.OrdinalIgnoreCase))
            {
                toSelect = item;
            }
        }

        SelectedSkin = toSelect ?? Library.FirstOrDefault();
        RaiseFlags();
    }

    private async Task LoadAccountSkinAsync()
    {
        var account = _accounts.ActiveAccount;
        if (account?.SkinUrl is null)
        {
            CurrentSkin = null;
            OnPropertyChanged(nameof(HasCurrentSkin));
            return;
        }

        try
        {
            var bytes = await _skins.DownloadAsync(account.SkinUrl).ConfigureAwait(true);
            if (bytes is null)
            {
                return;
            }

            using var stream = new MemoryStream(bytes);
            CurrentSkin = new Bitmap(stream);
            OnPropertyChanged(nameof(HasCurrentSkin));
        }
        catch
        {
            // Preview failure is non-fatal.
        }
    }

    partial void OnSelectedSkinChanged(SkinItemViewModel? value) => RaiseFlags();

    private void RaiseFlags()
    {
        OnPropertyChanged(nameof(HasLibrary));
        OnPropertyChanged(nameof(HasNoLibrary));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(IsMicrosoftAccount));
        OnPropertyChanged(nameof(AccountName));
        OnPropertyChanged(nameof(AccountLine));
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(HasCurrentSkin));
    }

    private void Refresh() => _ = ReloadAsync();

    private string ResolveClientId()
    {
        var configured = _shell.Config.Current.Auth.MicrosoftClientId;
        var env = Environment.GetEnvironmentVariable("PIXLER_MS_CLIENT_ID");
        return !string.IsNullOrWhiteSpace(configured) ? configured!.Trim() : env?.Trim() ?? string.Empty;
    }
}

public sealed class SkinItemViewModel
{
    public SkinItemViewModel(SkinLibraryEntry entry)
    {
        Entry = entry;
        Preview = LoadPreview(entry.Path);
    }

    public SkinLibraryEntry Entry { get; }
    public string Name => Entry.Name;
    public string Path => Entry.Path;
    public Bitmap? Preview { get; }
    public bool HasPreview => Preview is not null;
    public string AddedText => Entry.AddedAt.LocalDateTime.ToString("MMM d", CultureInfo.InvariantCulture);

    private static Bitmap? LoadPreview(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }
}
