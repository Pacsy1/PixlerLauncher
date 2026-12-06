using System.Security.Cryptography;
using System.Diagnostics.CodeAnalysis;

namespace Pixler.Core.Downloads;

public readonly record struct DownloadProgress(long DownloadedBytes, long? TotalBytes, string? CurrentFile = null)
{
    public double Fraction => TotalBytes is > 0 ? Math.Clamp((double)DownloadedBytes / TotalBytes.Value, 0, 1) : 0;
}

public static class DownloadUtil
{
    /// <summary>
    /// Downloads a file, verifying an optional SHA-1 hash. Existing valid files are reused.
    /// Writes through a temporary file so a cancelled or failed download never leaves a corrupt cache entry.
    /// </summary>
    public static async Task DownloadFileAsync(
        HttpClient http,
        string url,
        string destination,
        string? sha1 = null,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new ArgumentException("Download URL is empty.", nameof(url));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

        if (File.Exists(destination))
        {
            if (string.IsNullOrWhiteSpace(sha1) || await VerifySha1Async(destination, sha1, cancellationToken).ConfigureAwait(false))
            {
                progress?.Report(new DownloadProgress(new FileInfo(destination).Length, new FileInfo(destination).Length, Path.GetFileName(destination)));
                return;
            }

            File.Delete(destination);
        }

        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength;
        var temp = destination + ".part";
        try
        {
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var target = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    downloaded += read;
                    progress?.Report(new DownloadProgress(downloaded, total, Path.GetFileName(destination)));
                }
            }

            if (!string.IsNullOrWhiteSpace(sha1) && !await VerifySha1Async(temp, sha1, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidDataException($"The downloaded file failed its integrity check: {Path.GetFileName(destination)}");
            }

            File.Move(temp, destination, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch
            {
                // best effort
            }

            throw;
        }
    }

    [SuppressMessage("Design", "CA5350", Justification = "Mojang publishes version manifest artifact hashes using SHA-1; verification must use the same algorithm.")]
    public static async Task<bool> VerifySha1Async(string path, string expected, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA1.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        var actual = Convert.ToHexStringLower(hash);
        return string.Equals(actual, expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static async Task DownloadManyAsync(
        HttpClient http,
        IEnumerable<(string Url, string Destination, string? Sha1)> files,
        int maxParallel,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var list = files.ToList();
        var totalSize = list.Sum(f => File.Exists(f.Destination) ? new FileInfo(f.Destination).Length : 0);
        long completed = 0;
        var gate = new object();

        using var semaphore = new SemaphoreSlim(Math.Max(1, maxParallel));
        var tasks = list.Select(async file =>
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var before = File.Exists(file.Destination) ? new FileInfo(file.Destination).Length : 0;
                await DownloadFileAsync(http, file.Url, file.Destination, file.Sha1, null, cancellationToken).ConfigureAwait(false);
                var after = new FileInfo(file.Destination).Length;
                lock (gate)
                {
                    completed += after - before;
                    totalSize = Math.Max(totalSize, completed);
                    progress?.Report(new DownloadProgress(completed, totalSize, Path.GetFileName(file.Destination)));
                }
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }
}
