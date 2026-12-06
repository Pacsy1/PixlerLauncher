using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.App.Services;
using Pixler.Auth;
using Pixler.Core.Config;

namespace Pixler.App.ViewModels;

public partial class AccountsPageViewModel : PageViewModel, IDisposable
{
    private readonly IShell _shell;
    private readonly IAccountManager _accounts;
    private readonly IMicrosoftAuthService _microsoft;
    private readonly IConfigService _config;
    private readonly IShellService _shellService;
    private CancellationTokenSource? _deviceCts;

    public AccountsPageViewModel(
        IShell shell,
        IAccountManager accounts,
        IMicrosoftAuthService microsoft,
        IConfigService config,
        IShellService shellService,
        Pixler.Core.Launch.ILauncherService launcher)
    {
        _shell = shell;
        _accounts = accounts;
        _microsoft = microsoft;
        _config = config;
        _shellService = shellService;
        _ = launcher;

        Profiles = [];
        _accounts.Changed += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
        ClientId = ResolveConfiguredClientId();
        Refresh();
    }

    public override string Key => "Accounts";
    public override string Title => "Accounts";
    public override string Description => "Microsoft accounts and offline profiles.";

    public ObservableCollection<AccountViewModel> Profiles { get; }

    [ObservableProperty]
    public partial string ClientId { get; set; }

    [ObservableProperty]
    public partial string OfflineUsername { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDeviceFlowVisible { get; set; }

    [ObservableProperty]
    public partial string DeviceCodeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DeviceVerificationUri { get; set; } = "https://microsoft.com/devicelogin";

    [ObservableProperty]
    public partial string DeviceStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsWaitingForSignIn { get; set; }

    [ObservableProperty]
    public partial string AccountError { get; set; } = string.Empty;

    public bool HasProfiles => Profiles.Count > 0;
    public bool HasNoProfiles => Profiles.Count == 0;
    public bool HasActiveAccount => _accounts.ActiveAccount is not null;
    public bool IsMicrosoftConfigured => MicrosoftAuthService.IsConfigured(ClientId);
    public bool IsDeviceFlowHidden => !IsDeviceFlowVisible;

    public string ActiveName => _accounts.ActiveAccount?.Username ?? "Not signed in";
    public string ActiveType => _accounts.ActiveAccount?.IsMicrosoft == true ? "Microsoft account" : "Offline profile";
    public string ActiveInitial => _accounts.ActiveAccount?.Initial ?? "?";
    public string ActiveUuid => string.IsNullOrWhiteSpace(_accounts.ActiveAccount?.Uuid) ? "—" : _accounts.ActiveAccount!.Uuid;
    public string ConfigHint => IsMicrosoftConfigured
        ? "Device code sign-in is ready."
        : "Add the Azure application client ID for your Pixler build, or set PIXLER_MS_CLIENT_ID.";

    public override Task OnActivatedAsync()
    {
        Refresh();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task SaveClientIdAsync()
    {
        var value = ClientId?.Trim() ?? string.Empty;
        if (value.Length > 0 && !Guid.TryParse(value, out _))
        {
            AccountError = "A Microsoft client ID is a GUID, for example 00000000-0000-0000-0000-000000000000.";
            return;
        }

        _config.Current.Auth.MicrosoftClientId = value.Length == 0 ? null : value;
        await _shell.SaveConfigAsync().ConfigureAwait(true);
        AccountError = string.Empty;
        OnPropertyChanged(nameof(IsMicrosoftConfigured));
        OnPropertyChanged(nameof(ConfigHint));
        _shell.ShowToast("Microsoft client ID saved.", ToastKind.Success);
    }

    [RelayCommand]
    private async Task BeginMicrosoftSignInAsync()
    {
        AccountError = string.Empty;
        if (!MicrosoftAuthService.IsConfigured(ClientId))
        {
            AccountError = "Set a Microsoft client ID first.";
            return;
        }

        try
        {
            IsWaitingForSignIn = true;
            var info = await _microsoft.BeginDeviceCodeAsync(ClientId.Trim()).ConfigureAwait(true);
            _deviceCts?.Cancel();
            _deviceCts = new CancellationTokenSource();

            DeviceCodeText = info.UserCode;
            DeviceVerificationUri = string.IsNullOrWhiteSpace(info.VerificationUriComplete)
                ? info.VerificationUri
                : info.VerificationUriComplete;
            DeviceStatus = "Enter the code on the Microsoft page, then come back here.";
            IsDeviceFlowVisible = true;
            OnPropertyChanged(nameof(IsDeviceFlowHidden));

            _ = PollDeviceCodeAsync(ClientId.Trim(), info, _deviceCts.Token);
        }
        catch (Exception ex)
        {
            AccountError = ex.Message;
            IsWaitingForSignIn = false;
        }
    }

    private async Task PollDeviceCodeAsync(string clientId, DeviceCodeInfo info, CancellationToken cancellationToken)
    {
        try
        {
            var progress = new Progress<string>(message =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() => DeviceStatus = message));
            var account = await _accounts.CompleteMicrosoftSignInAsync(clientId, info, progress, cancellationToken).ConfigureAwait(true);

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsWaitingForSignIn = false;
                IsDeviceFlowVisible = false;
                DeviceStatus = string.Empty;
                OnPropertyChanged(nameof(IsDeviceFlowHidden));
                _shell.ShowToast($"Signed in as {account.Username}.", ToastKind.Success);
                Refresh();
            });
        }
        catch (OperationCanceledException)
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsWaitingForSignIn = false;
                DeviceStatus = "Sign-in cancelled.";
            });
        }
        catch (Exception ex)
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsWaitingForSignIn = false;
                AccountError = ex.Message;
                DeviceStatus = ex.Message;
            });
        }
    }

    [RelayCommand]
    private void CancelDeviceSignIn()
    {
        _deviceCts?.Cancel();
        IsDeviceFlowVisible = false;
        IsWaitingForSignIn = false;
        DeviceStatus = string.Empty;
        OnPropertyChanged(nameof(IsDeviceFlowHidden));
    }

    [RelayCommand]
    private async Task CopyDeviceCodeAsync()
    {
        await _shellService.CopyTextAsync(DeviceCodeText).ConfigureAwait(true);
        _shell.ShowToast("Code copied.", ToastKind.Success);
    }

    [RelayCommand]
    private void OpenDevicePage()
    {
        _shellService.OpenUrl(DeviceVerificationUri);
    }

    [RelayCommand]
    private async Task AddOfflineAccountAsync()
    {
        AccountError = string.Empty;
        try
        {
            var account = await _accounts.AddOfflineAccountAsync(OfflineUsername).ConfigureAwait(true);
            OfflineUsername = string.Empty;
            _shell.ShowToast($"Added offline profile {account.Username}.", ToastKind.Success);
            Refresh();
        }
        catch (Exception ex)
        {
            AccountError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SetActiveAccountAsync(AccountViewModel? profile)
    {
        if (profile is null)
        {
            return;
        }

        await _accounts.SetActiveAsync(profile.AccountId).ConfigureAwait(true);
        _shell.ShowToast($"Active profile: {profile.Username}.", ToastKind.Success);
        Refresh();
    }

    [RelayCommand]
    private async Task RemoveAccountAsync(AccountViewModel? profile)
    {
        if (profile is null)
        {
            return;
        }

        var confirmed = await _shell.ConfirmAsync(
            $"Remove {profile.Username}?",
            "The account is removed from Pixler. Your Microsoft and Minecraft account itself is not changed.",
            "Remove account",
            danger: true).ConfigureAwait(true);

        if (!confirmed)
        {
            return;
        }

        await _accounts.RemoveAsync(profile.AccountId).ConfigureAwait(true);
        _shell.ShowToast($"Removed {profile.Username}.", ToastKind.Success);
        Refresh();
    }

    [RelayCommand]
    private async Task RefreshProfileAsync()
    {
        var account = _accounts.ActiveAccount;
        if (account is null)
        {
            return;
        }

        try
        {
            if (account.IsMicrosoft)
            {
                await _accounts.RefreshActiveAsync(ClientId?.Trim() ?? ResolveConfiguredClientId()).ConfigureAwait(true);
            }

            await _accounts.UpdateProfileAsync(account).ConfigureAwait(true);
            _shell.ShowToast("Profile refreshed.", ToastKind.Success);
            Refresh();
        }
        catch (Exception ex)
        {
            AccountError = ex.Message;
        }
    }

    private void Refresh()
    {
        Profiles.Clear();
        var activeId = _accounts.ActiveAccount?.Id;
        foreach (var account in _accounts.Accounts)
        {
            Profiles.Add(new AccountViewModel(account, account.Id == activeId));
        }

        OnPropertyChanged(nameof(HasProfiles));
        OnPropertyChanged(nameof(HasNoProfiles));
        OnPropertyChanged(nameof(HasActiveAccount));
        OnPropertyChanged(nameof(ActiveName));
        OnPropertyChanged(nameof(ActiveType));
        OnPropertyChanged(nameof(ActiveInitial));
        OnPropertyChanged(nameof(ActiveUuid));
        OnPropertyChanged(nameof(IsMicrosoftConfigured));
        OnPropertyChanged(nameof(ConfigHint));
    }

    private string ResolveConfiguredClientId()
    {
        var configured = _config.Current.Auth.MicrosoftClientId;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured!.Trim();
        }

        return Environment.GetEnvironmentVariable("PIXLER_MS_CLIENT_ID")?.Trim() ?? string.Empty;
    }

    public void Dispose()
    {
        _deviceCts?.Cancel();
        _deviceCts?.Dispose();
        _deviceCts = null;
        GC.SuppressFinalize(this);
    }
}
