using System.Diagnostics;

namespace Zanzel.Core.Services;

/// <summary>Small OS helpers: open a folder, show a file, open a URL.</summary>
public static class Shell
{
    /// <summary>Opens the download folder, with the file selected when the OS supports it.</summary>
    public static void OpenFolder(string folder, string? selectFile = null)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (!string.IsNullOrEmpty(selectFile) && File.Exists(selectFile))
                    Start("explorer.exe", $"/select,\"{selectFile}\"");
                else
                    Start("explorer.exe", $"\"{folder}\"");
            }
            else if (OperatingSystem.IsMacOS())
            {
                if (!string.IsNullOrEmpty(selectFile) && File.Exists(selectFile))
                    Start("open", $"-R \"{selectFile}\"");
                else
                    Start("open", $"\"{folder}\"");
            }
            else
            {
                Start("xdg-open", $"\"{folder}\"");
            }
        }
        catch
        {
            // A missing file manager is not worth failing a download over.
        }
    }

    /// <summary>Opens a link in the person's default browser.</summary>
    public static void OpenUrl(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows()) Start("cmd.exe", $"/c start \"\" \"{url}\"");
            else if (OperatingSystem.IsMacOS()) Start("open", $"\"{url}\"");
            else Start("xdg-open", $"\"{url}\"");
        }
        catch { }
    }

    private static void Start(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = true,
            CreateNoWindow = true
        };
        Process.Start(psi)?.Dispose();
    }
}
