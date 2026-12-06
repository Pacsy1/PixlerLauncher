using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace Pixler.App.Services;

public interface IShellService
{
    Task CopyTextAsync(string text);
    void OpenPath(string path);
    void OpenUrl(string url);
    Task<string?> PickImageAsync(string title = "Choose an image");
}

public sealed class ShellService : IShellService
{
    public async Task CopyTextAsync(string text)
    {
        try
        {
            var window = GetWindow();
            var clipboard = window?.Clipboard ?? TopLevel.GetTopLevel(window)?.Clipboard;
            if (clipboard is not null)
            {
                var data = new DataTransfer();
                data.Add(DataTransferItem.CreateText(text));
                await clipboard.SetDataAsync(data);
            }
        }
        catch
        {
            // Clipboard access can fail on some Linux setups; never crash the app for it.
        }
    }

    public void OpenPath(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo("open", $"\"{path}\"") { UseShellExecute = false });
            }
            else
            {
                Process.Start(new ProcessStartInfo("xdg-open", $"\"{path}\"") { UseShellExecute = false });
            }
        }
        catch
        {
            // Opening a folder is best effort.
        }
    }

    public void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo("open", $"\"{url}\"") { UseShellExecute = false });
            }
            else
            {
                Process.Start(new ProcessStartInfo("xdg-open", $"\"{url}\"") { UseShellExecute = false });
            }
        }
        catch
        {
            // best effort
        }
    }

    public async Task<string?> PickImageAsync(string title = "Choose an image")
    {
        var window = GetWindow();
        if (window?.StorageProvider is null)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("PNG images") { Patterns = ["*.png"], MimeTypes = ["image/png"] },
                new FilePickerFileType("All files") { Patterns = ["*"] },
            ],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private static Window? GetWindow()
    {
        return (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
    }
}
