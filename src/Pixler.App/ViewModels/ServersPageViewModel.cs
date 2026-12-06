using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pixler.App.Services;
using Pixler.Auth;
using Pixler.Core.Launch;
using Pixler.Core.Servers;

namespace Pixler.App.ViewModels;

public partial class ServersPageViewModel : PageViewModel
{
    private readonly IShell _shell;
    private readonly IServerStore _store;
    private readonly IServerPingService _ping;
    private readonly ILauncherService _launcher;
    private readonly IAccountManager _accounts;
    private readonly IShellService _shellService;

    public ServersPageViewModel(IShell shell, IServerStore store, IServerPingService ping, ILauncherService launcher, IAccountManager accounts, IShellService shellService)
    {
        _shell = shell;
        _store = store;
        _ping = ping;
        _launcher = launcher;
        _accounts = accounts;
        _shellService = shellService;
        Servers = [];
        NewName = "My server";
        NewAddress = string.Empty;
    }

    public override string Key => "Servers";
    public override string Title => "Servers";
    public override string Description => "Saved worlds, one click away.";

    public ObservableCollection<ServerViewModel> Servers { get; }

    [ObservableProperty]
    public partial string NewName { get; set; }

    [ObservableProperty]
    public partial string NewAddress { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Add a server to ping it and quick-join.";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public bool HasServers => Servers.Count > 0;
    public bool HasNoServers => Servers.Count == 0;

    public override async Task OnActivatedAsync()
    {
        await LoadAsync().ConfigureAwait(true);
    }

    private async Task LoadAsync()
    {
        try
        {
            var entries = await _store.LoadAsync().ConfigureAwait(true);
            Servers.Clear();
            foreach (var entry in entries)
            {
                Servers.Add(new ServerViewModel(entry));
            }

            RaiseListFlags();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not load servers: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task AddServerAsync()
    {
        var address = NewAddress?.Trim() ?? string.Empty;
        if (address.Length == 0)
        {
            StatusMessage = "Enter a server address, for example play.example.net.";
            return;
        }

        var (host, port) = ServerPingService.ParseAddress(address);
        if (host.Length == 0)
        {
            StatusMessage = "That server address is not valid.";
            return;
        }

        var entry = new ServerEntry
        {
            Name = string.IsNullOrWhiteSpace(NewName) ? host : NewName.Trim(),
            Address = address,
        };

        var model = new ServerViewModel(entry);
        Servers.Add(model);
        await PersistAsync().ConfigureAwait(true);
        NewAddress = string.Empty;
        StatusMessage = $"Added {entry.Name}.";
        RaiseListFlags();
        await PingAsync(model).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RemoveServerAsync(ServerViewModel? server)
    {
        if (server is null)
        {
            return;
        }

        Servers.Remove(server);
        await PersistAsync().ConfigureAwait(true);
        StatusMessage = $"Removed {server.Name}.";
        RaiseListFlags();
    }

    [RelayCommand]
    private async Task PingAllAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = "Pinging servers...";
        try
        {
            await Task.WhenAll(Servers.Select(s => PingAsync(s))).ConfigureAwait(true);
            StatusMessage = "Server list refreshed.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PingServerAsync(ServerViewModel? server)
    {
        if (server is not null)
        {
            await PingAsync(server).ConfigureAwait(true);
        }
    }

    private async Task PingAsync(ServerViewModel server)
    {
        server.IsPinging = true;
        try
        {
            var status = await _ping.PingAsync(server.Address).ConfigureAwait(true);
            server.Update(status);
        }
        catch (Exception ex)
        {
            server.Update(new ServerStatus(false, null, 0, 0, string.Empty, 0, null, ex.Message));
        }
        finally
        {
            server.IsPinging = false;
        }
    }

    [RelayCommand]
    private async Task JoinServerAsync(ServerViewModel? server)
    {
        if (server is null)
        {
            return;
        }

        if (_launcher.IsRunning)
        {
            _shell.ShowToast("A game is already running. Stop it first.", ToastKind.Warning);
            return;
        }

        var instance = _shell.SelectedInstance;
        if (instance is null)
        {
            instance = await _shell.PromptCreateInstanceAsync().ConfigureAwait(true);
            if (instance is null)
            {
                return;
            }
        }

        var account = _accounts.ActiveAccount;
        if (account is null)
        {
            _shell.ShowToast("Sign in or add an offline profile to join a server.", ToastKind.Warning);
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

            IsBusy = true;
            StatusMessage = $"Joining {server.Name}...";
            var identity = new LaunchIdentity(
                account!.Username,
                account.Uuid,
                account.AccessToken ?? "0",
                account.IsMicrosoft ? "msa" : "legacy",
                account.Xuid);

            var progress = new Progress<LaunchProgress>(p =>
            {
                StatusMessage = p.Message;
            });

            await _launcher.LaunchAsync(
                instance.Model,
                identity,
                _shell.Config.Current.Java,
                _shell.Config.Current.Network,
                new LaunchOptions(ServerAddress: server.Address),
                progress).ConfigureAwait(true);

            _shell.ShowToast($"Joining {server.Name}.", ToastKind.Success);
        }
        catch (Exception ex)
        {
            _shell.ShowToast(ex.Message, ToastKind.Danger);
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CopyAddressAsync(ServerViewModel? server)
    {
        if (server is not null)
        {
            await _shellService.CopyTextAsync(server.Address).ConfigureAwait(true);
            _shell.ShowToast("Server address copied.", ToastKind.Success);
        }
    }

    private async Task PersistAsync()
    {
        var entries = Servers.Select(s => s.Entry).ToList();
        await _store.SaveAsync(entries).ConfigureAwait(true);
    }

    private void RaiseListFlags()
    {
        OnPropertyChanged(nameof(HasServers));
        OnPropertyChanged(nameof(HasNoServers));
    }

    private string ResolveClientId()
    {
        var configured = _shell.Config.Current.Auth.MicrosoftClientId;
        var env = Environment.GetEnvironmentVariable("PIXLER_MS_CLIENT_ID");
        return !string.IsNullOrWhiteSpace(configured) ? configured!.Trim() : env?.Trim() ?? string.Empty;
    }
}

public partial class ServerViewModel : ObservableObject
{
    public ServerViewModel(ServerEntry entry)
    {
        Entry = entry;
    }

    public ServerEntry Entry { get; }
    public string Name => Entry.Name;
    public string Address => Entry.Address;
    public string Initial => string.IsNullOrWhiteSpace(Entry.Name) ? "?" : Entry.Name[..1].ToUpperInvariant();

    [ObservableProperty]
    public partial bool IsPinging { get; set; }

    [ObservableProperty]
    public partial bool IsOnline { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Not pinged yet";

    [ObservableProperty]
    public partial string PlayersText { get; set; } = "—";

    [ObservableProperty]
    public partial string VersionText { get; set; } = "—";

    [ObservableProperty]
    public partial string MotdText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LatencyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Bitmap? Favicon { get; set; }

    public bool HasFavicon => Favicon is not null;

    public void Update(ServerStatus status)
    {
        IsOnline = status.Online;
        StatusText = status.Online ? "Online" : "Offline";
        PlayersText = status.Online ? $"{status.PlayersOnline}/{status.PlayersMax}" : "—";
        VersionText = status.VersionName ?? "—";
        MotdText = status.Online ? status.Motd : status.Error ?? "Could not reach the server.";
        LatencyText = status.Online ? $"{status.LatencyMs} ms" : string.Empty;
        Favicon = DecodeFavicon(status.FaviconDataUri);
        OnPropertyChanged(nameof(HasFavicon));
    }

    private static Bitmap? DecodeFavicon(string? dataUri)
    {
        if (string.IsNullOrWhiteSpace(dataUri))
        {
            return null;
        }

        try
        {
            var comma = dataUri.IndexOf(',');
            if (comma < 0)
            {
                return null;
            }

            var bytes = Convert.FromBase64String(dataUri[(comma + 1)..]);
            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }
}
