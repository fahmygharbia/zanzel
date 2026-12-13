namespace Zanzel.Core.Services;

/// <summary>A browser on this machine that can load the unpacked extension.</summary>
public sealed record ExtensionBrowser(string Id, string Name, string? Path)
{
    /// <summary>True when this browser was found on the machine.</summary>
    public bool Found => !string.IsNullOrEmpty(Path);
}

/// <summary>
/// Everything the window needs to walk a person through installing the browser extension:
/// where the folder is, which browsers exist, and whether the extension has ever called home.
/// The extension proves it is installed by pinging the local service, so "connected" is a fact,
/// not a guess.
/// </summary>
public static class ExtensionHost
{
    /// <summary>Folder holding the unpacked extension that ships beside the app.</summary>
    public static string Folder => Path.Combine(AppPaths.AppDir, "extension");

    /// <summary>True when that folder really contains a manifest, not just exists.</summary>
    public static bool FolderReady => File.Exists(Path.Combine(Folder, "manifest.json"));

    private static string StateFile => Path.Combine(AppPaths.DataDir, "extension-state.txt");

    /// <summary>When the extension last called in, and which browser it was, if ever.</summary>
    public static (DateTimeOffset? LastSeen, string? Browser) ReadState()
    {
        try
        {
            if (!File.Exists(StateFile)) return (null, null);
            var lines = File.ReadAllLines(StateFile);
            if (lines.Length == 0) return (null, null);
            var browser = lines.Length > 1 && !string.IsNullOrWhiteSpace(lines[1]) ? lines[1].Trim() : null;
            return DateTimeOffset.TryParse(lines[0], out var seen) ? (seen, browser) : (null, browser);
        }
        catch
        {
            return (null, null);
        }
    }

    /// <summary>Records that the extension is installed here and alive.</summary>
    public static void RecordPing(string? browser)
    {
        try
        {
            AppPaths.EnsureDataDir();
            var name = string.IsNullOrWhiteSpace(browser) ? "browser" : browser!.Trim();
            File.WriteAllLines(StateFile, new[] { DateTimeOffset.UtcNow.ToString("O"), name });
        }
        catch
        {
            // A missing state file only costs the "connected" line in the window.
        }
    }

    /// <summary>The browsers on this machine that can load the extension, and whether each was found.</summary>
    public static IReadOnlyList<ExtensionBrowser> Browsers()
    {
        var list = new List<ExtensionBrowser>();
        foreach (var (id, name, candidates) in Known())
        {
            string? found = null;
            foreach (var candidate in candidates)
            {
                var expanded = Environment.ExpandEnvironmentVariables(candidate);
                if (File.Exists(expanded)) { found = expanded; break; }
            }
            list.Add(new ExtensionBrowser(id, name, found));
        }
        return list;
    }

    /// <summary>Opens the browser's own extensions page, where "Load unpacked" lives.</summary>
    public static bool OpenExtensionsPage(string id)
    {
        var browser = Browsers().FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
        if (browser?.Path is null) return false;
        try
        {
            var url = id.ToLowerInvariant() switch
            {
                "chrome" => "chrome://extensions/",
                "edge" => "edge://extensions/",
                "brave" => "brave://extensions/",
                _ => "chrome://extensions/"
            };
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = browser.Path,
                Arguments = url,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static IEnumerable<(string Id, string Name, string[] Candidates)> Known()
    {
        if (!OperatingSystem.IsWindows())
        {
            yield break;
        }

        yield return ("chrome", "Chrome", new[]
        {
            @"%ProgramFiles%\Google\Chrome\Application\chrome.exe",
            @"%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe",
            @"%LocalAppData%\Google\Chrome\Application\chrome.exe"
        });
        yield return ("edge", "Edge", new[]
        {
            @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe",
            @"%ProgramFiles%\Microsoft\Edge\Application\msedge.exe"
        });
        yield return ("brave", "Brave", new[]
        {
            @"%ProgramFiles%\BraveSoftware\Brave-Browser\Application\brave.exe",
            @"%ProgramFiles(x86)%\BraveSoftware\Brave-Browser\Application\brave.exe",
            @"%LocalAppData%\BraveSoftware\Brave-Browser\Application\brave.exe"
        });
    }
}
