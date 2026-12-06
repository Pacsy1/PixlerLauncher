using Microsoft.Extensions.Logging;

namespace Pixler.Auth;

public interface IAccountManager
{
    IReadOnlyList<MinecraftAccount> Accounts { get; }
    MinecraftAccount? ActiveAccount { get; }
    event EventHandler? Changed;

    Task LoadAsync(CancellationToken cancellationToken = default);
    Task<DeviceCodeInfo> BeginMicrosoftSignInAsync(string clientId, CancellationToken cancellationToken = default);
    Task<MinecraftAccount> CompleteMicrosoftSignInAsync(string clientId, DeviceCodeInfo deviceCode, IProgress<string>? progress, CancellationToken cancellationToken = default);
    Task<MinecraftAccount> AddOfflineAccountAsync(string username, CancellationToken cancellationToken = default);
    Task SetActiveAsync(string accountId, CancellationToken cancellationToken = default);
    Task RemoveAsync(string accountId, CancellationToken cancellationToken = default);
    Task RefreshActiveAsync(string clientId, CancellationToken cancellationToken = default);
    Task UpdateProfileAsync(MinecraftAccount account, CancellationToken cancellationToken = default);
}

public sealed class AccountManager : IAccountManager
{
    private readonly IAccountStore _store;
    private readonly IMicrosoftAuthService _auth;
    private readonly ILogger<AccountManager>? _logger;
    private readonly List<MinecraftAccount> _accounts = [];
    private AccountFile _file = new();

    public AccountManager(IAccountStore store, IMicrosoftAuthService auth, ILogger<AccountManager>? logger = null)
    {
        _store = store;
        _auth = auth;
        _logger = logger;
    }

    public IReadOnlyList<MinecraftAccount> Accounts => _accounts;
    public MinecraftAccount? ActiveAccount =>
        _file.ActiveAccountId is null ? null : _accounts.FirstOrDefault(a => a.Id == _file.ActiveAccountId);

    public event EventHandler? Changed;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        _file = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        _accounts.Clear();
        _accounts.AddRange(_file.Accounts);
        if (_file.ActiveAccountId is not null && _accounts.All(a => a.Id != _file.ActiveAccountId))
        {
            _file.ActiveAccountId = _accounts.FirstOrDefault()?.Id;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task<DeviceCodeInfo> BeginMicrosoftSignInAsync(string clientId, CancellationToken cancellationToken = default)
    {
        return _auth.BeginDeviceCodeAsync(clientId, cancellationToken);
    }

    public async Task<MinecraftAccount> CompleteMicrosoftSignInAsync(
        string clientId,
        DeviceCodeInfo deviceCode,
        IProgress<string>? progress,
        CancellationToken cancellationToken = default)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, deviceCode.ExpiresInSeconds));
        var interval = TimeSpan.FromSeconds(Math.Max(1, deviceCode.IntervalSeconds));

        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Waiting for you to finish signing in...");
            var token = await _auth.PollTokenAsync(clientId, deviceCode.DeviceCode, cancellationToken).ConfigureAwait(false);
            if (token is not null)
            {
                progress?.Report("Loading your Minecraft profile...");
                var account = await _auth.CompleteSignInAsync(clientId, token, cancellationToken).ConfigureAwait(false);
                await UpsertAsync(account, cancellationToken).ConfigureAwait(false);
                return account;
            }

            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
        }

        throw new MicrosoftAuthException("The Microsoft sign-in code expired. Start sign-in again.");
    }

    public async Task<MinecraftAccount> AddOfflineAccountAsync(string username, CancellationToken cancellationToken = default)
    {
        var name = (username ?? string.Empty).Trim();
        if (name.Length is < 1 or > 16)
        {
            throw new ArgumentException("An offline username must be 1-16 characters.", nameof(username));
        }

        if (name.Any(c => !(char.IsLetterOrDigit(c) || c == '_')))
        {
            throw new ArgumentException("Offline usernames can only contain letters, numbers, and underscores.", nameof(username));
        }

        var account = new MinecraftAccount
        {
            Id = Guid.NewGuid().ToString("N"),
            Type = "offline",
            Username = name,
            Uuid = MinecraftAccount.OfflineUuid(name),
            AccessToken = "0",
            AddedAt = DateTimeOffset.UtcNow,
            LastUsedAt = DateTimeOffset.UtcNow,
        };

        _accounts.RemoveAll(a => !a.IsMicrosoft && string.Equals(a.Username, name, StringComparison.OrdinalIgnoreCase));
        _accounts.Add(account);
        _file.ActiveAccountId = account.Id;
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
        return account;
    }

    public async Task SetActiveAsync(string accountId, CancellationToken cancellationToken = default)
    {
        if (_accounts.All(a => a.Id != accountId))
        {
            return;
        }

        _file.ActiveAccountId = accountId;
        var account = _accounts.First(a => a.Id == accountId);
        account.LastUsedAt = DateTimeOffset.UtcNow;
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task RemoveAsync(string accountId, CancellationToken cancellationToken = default)
    {
        var removed = _accounts.RemoveAll(a => a.Id == accountId);
        if (removed == 0)
        {
            return;
        }

        if (_file.ActiveAccountId == accountId)
        {
            _file.ActiveAccountId = _accounts.FirstOrDefault()?.Id;
        }

        await SaveAsync(cancellationToken).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task RefreshActiveAsync(string clientId, CancellationToken cancellationToken = default)
    {
        var account = ActiveAccount;
        if (account is null || !account.IsMicrosoft)
        {
            return;
        }

        if (account.AccessTokenExpiresAt is { } expiry && expiry > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            return;
        }

        try
        {
            var refreshed = await _auth.RefreshAsync(account, clientId, cancellationToken).ConfigureAwait(false);
            await UpsertAsync(refreshed, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is MicrosoftAuthException or HttpRequestException)
        {
            _logger?.LogWarning(ex, "Could not refresh the active Microsoft account");
        }
    }

    public async Task UpdateProfileAsync(MinecraftAccount account, CancellationToken cancellationToken = default)
    {
        if (!account.IsMicrosoft || string.IsNullOrWhiteSpace(account.AccessToken))
        {
            return;
        }

        var profile = await _auth.GetProfileAsync(account.AccessToken, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            return;
        }

        account.Username = profile.Name;
        account.Uuid = profile.Id.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        account.SkinUrl = profile.SkinUrl;
        account.CapeUrl = profile.CapeUrl;
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task UpsertAsync(MinecraftAccount account, CancellationToken cancellationToken)
    {
        var existingIndex = _accounts.FindIndex(a => a.IsMicrosoft && a.Uuid == account.Uuid);
        if (existingIndex >= 0)
        {
            var existing = _accounts[existingIndex];
            account.Id = existing.Id;
            account.AddedAt = existing.AddedAt;
            _accounts[existingIndex] = account;
        }
        else
        {
            _accounts.Add(account);
        }

        _file.ActiveAccountId = account.Id;
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        _file.Accounts = [.. _accounts];
        await _store.SaveAsync(_file, cancellationToken).ConfigureAwait(false);
    }
}
