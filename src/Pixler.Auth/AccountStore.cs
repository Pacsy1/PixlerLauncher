using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Diagnostics.CodeAnalysis;
using Pixler.Core.Services;

namespace Pixler.Auth;

public sealed class MinecraftAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>microsoft or offline.</summary>
    public string Type { get; set; } = "offline";

    public string Username { get; set; } = "Player";

    /// <summary>Undashed UUID.</summary>
    public string Uuid { get; set; } = "";

    /// <summary>Minecraft access token (not the Microsoft token).</summary>
    public string? AccessToken { get; set; }

    /// <summary>Microsoft refresh token, used to renew the Minecraft access token.</summary>
    public string? RefreshToken { get; set; }

    public DateTimeOffset? AccessTokenExpiresAt { get; set; }

    public string? SkinUrl { get; set; }
    public string? CapeUrl { get; set; }
    public string? Xuid { get; set; }

    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastUsedAt { get; set; }

    public bool IsMicrosoft => string.Equals(Type, "microsoft", StringComparison.OrdinalIgnoreCase);

    public string Initial => string.IsNullOrWhiteSpace(Username) ? "?" : Username[..1].ToUpperInvariant();

    [SuppressMessage("Design", "CA5351", Justification = "Minecraft offline player UUIDs are defined as an MD5 hash of the player name by the game protocol.")]
    public static string OfflineUuid(string username)
    {
        var bytes = Encoding.UTF8.GetBytes("OfflinePlayer:" + username);
        var hash = MD5.HashData(bytes);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return Convert.ToHexStringLower(hash);
    }
}

public sealed class AccountFile
{
    public string? ActiveAccountId { get; set; }
    public List<MinecraftAccount> Accounts { get; set; } = [];
}

public interface IAccountStore
{
    Task<AccountFile> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AccountFile file, CancellationToken cancellationToken = default);
}

public sealed class AccountStore : IAccountStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IAppPaths _paths;

    public AccountStore(IAppPaths paths)
    {
        _paths = paths;
    }

    private string AccountPath => Path.Combine(_paths.ConfigDirectory, "accounts.json");

    public async Task<AccountFile> LoadAsync(CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();
        if (!File.Exists(AccountPath))
        {
            return new AccountFile();
        }

        try
        {
            await using var stream = File.OpenRead(AccountPath);
            return await JsonSerializer.DeserializeAsync<AccountFile>(stream, JsonOptions, cancellationToken).ConfigureAwait(false)
                   ?? new AccountFile();
        }
        catch (JsonException)
        {
            return new AccountFile();
        }
    }

    public async Task SaveAsync(AccountFile file, CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();
        var temp = AccountPath + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, file, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temp, AccountPath, overwrite: true);
        RestrictPermissions(AccountPath);
    }

    private static void RestrictPermissions(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch
        {
            // best effort
        }
    }
}
