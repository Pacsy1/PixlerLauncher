using System.Net.Http.Headers;
using System.Text;
using Pixler.Core.Services;

namespace Pixler.Core.Skins;

public sealed record SkinLibraryEntry(string Path, string Name, DateTimeOffset AddedAt);

public interface ISkinService
{
    Task<byte[]?> DownloadAsync(string? url, CancellationToken cancellationToken = default);
    Task<SkinLibraryEntry> ImportAsync(string sourcePath, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SkinLibraryEntry>> ListAsync(CancellationToken cancellationToken = default);
    Task DeleteAsync(SkinLibraryEntry entry, CancellationToken cancellationToken = default);
    Task ApplyAsync(string minecraftAccessToken, byte[] png, string variant, CancellationToken cancellationToken = default);
}

public sealed class SkinService : ISkinService
{
    private readonly HttpClient _http;
    private readonly string _skinDirectory;

    public SkinService(HttpClient http, IAppPaths paths)
    {
        _http = http;
        _skinDirectory = Path.Combine(paths.DataRoot, "skins");
    }

    public async Task<byte[]?> DownloadAsync(string? url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        try
        {
            return await _http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    public async Task<SkinLibraryEntry> ImportAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        var bytes = await File.ReadAllBytesAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        if (ValidateSkin(bytes) is null)
        {
            throw new InvalidOperationException("That file is not a valid Minecraft skin (expected a 64x64 or 64x32 PNG).");
        }

        Directory.CreateDirectory(_skinDirectory);
        var name = Path.GetFileNameWithoutExtension(sourcePath);
        var destination = Path.Combine(_skinDirectory, Sanitize(name) + ".png");
        var suffix = 1;
        while (File.Exists(destination))
        {
            destination = Path.Combine(_skinDirectory, $"{Sanitize(name)}-{suffix++}.png");
        }

        await File.WriteAllBytesAsync(destination, bytes, cancellationToken).ConfigureAwait(false);
        return new SkinLibraryEntry(destination, Path.GetFileNameWithoutExtension(destination), DateTimeOffset.UtcNow);
    }

    public Task<IReadOnlyList<SkinLibraryEntry>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_skinDirectory))
        {
            return Task.FromResult<IReadOnlyList<SkinLibraryEntry>>([]);
        }

        var entries = Directory.EnumerateFiles(_skinDirectory, "*.png")
            .Select(path => new SkinLibraryEntry(path, Path.GetFileNameWithoutExtension(path), File.GetCreationTimeUtc(path)))
            .OrderByDescending(e => e.AddedAt)
            .ToList();
        return Task.FromResult<IReadOnlyList<SkinLibraryEntry>>(entries);
    }

    public Task DeleteAsync(SkinLibraryEntry entry, CancellationToken cancellationToken = default)
    {
        if (File.Exists(entry.Path))
        {
            File.Delete(entry.Path);
        }

        return Task.CompletedTask;
    }

    public async Task ApplyAsync(string minecraftAccessToken, byte[] png, string variant, CancellationToken cancellationToken = default)
    {
        if (ValidateSkin(png) is null)
        {
            throw new InvalidOperationException("The skin file must be a 64x64 or 64x32 PNG.");
        }

        using var form = new MultipartFormDataContent();
        using var variantContent = new StringContent(variant is "slim" ? "slim" : "classic", Encoding.UTF8);
        variantContent.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"variant\"" };
        form.Add(variantContent);

        using var fileContent = new ByteArrayContent(png);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        fileContent.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data")
        {
            Name = "\"file\"",
            FileName = "\"skin.png\"",
        };
        form.Add(fileContent);

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.minecraftservices.com/minecraft/profile/skins")
        {
            Content = form,
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", minecraftAccessToken);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException($"Minecraft rejected the skin change ({(int)response.StatusCode}). Try again later. {body}");
        }
    }

    public static (int Width, int Height)? ValidateSkin(byte[]? png)
    {
        if (png is null || png.Length < 24)
        {
            return null;
        }

        // PNG signature
        if (png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47)
        {
            return null;
        }

        var width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        var height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        if (width != 64 || (height != 64 && height != 32))
        {
            return null;
        }

        return (width, height);
    }

    private static string Sanitize(string value)
    {
        var name = string.IsNullOrWhiteSpace(value) ? "skin" : value.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        return name;
    }
}
