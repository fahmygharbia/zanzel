using System.Diagnostics;

namespace Zanzel.Core.Services;

/// <summary>
/// Finds yt-dlp, ffmpeg and ffprobe on this machine. Looks at an explicit path from
/// settings first, then a "bin" folder next to the app, then PATH and the usual
/// install locations for each platform.
/// </summary>
public sealed class ToolLocator
{
    private readonly SettingsStore _settings;

    public ToolLocator(SettingsStore settings)
    {
        _settings = settings;
        _settings.Changed += _ => Refresh();
        Refresh();
    }

    /// <summary>Path to the yt-dlp that will be used, or null when none was found.</summary>
    public string? YtDlp { get; private set; }
    /// <summary>Path to the ffmpeg that will be used, or null when none was found.</summary>
    public string? Ffmpeg { get; private set; }
    /// <summary>Path to the ffprobe that will be used, or null when none was found.</summary>
    public string? Ffprobe { get; private set; }

    /// <summary>True when yt-dlp was found and can be run.</summary>
    public bool YtDlpReady => !string.IsNullOrEmpty(YtDlp);
    /// <summary>True when both ffmpeg and ffprobe were found.</summary>
    public bool FfmpegReady => !string.IsNullOrEmpty(Ffmpeg) && !string.IsNullOrEmpty(Ffprobe);

    /// <summary>Looks for the tools again, after the person changed a path in settings.</summary>
    public void Refresh()
    {
        var s = _settings.Current;
        YtDlp = Resolve(s.YtDlpPath, "yt-dlp");
        Ffmpeg = Resolve(s.FfmpegPath, "ffmpeg");
        Ffprobe = Resolve(s.FfprobePath, "ffprobe");
        JsRuntime = Resolve(null, "deno") ?? Resolve(null, "node");
        // ffprobe normally ships beside ffmpeg; use it when PATH does not have it.
        if (Ffprobe is null && Ffmpeg is not null)
        {
            var sibling = Path.Combine(Path.GetDirectoryName(Ffmpeg) ?? "", ExecutableName("ffprobe"));
            if (File.Exists(sibling)) Ffprobe = sibling;
        }
    }

    /// <summary>yt-dlp needs a JavaScript runtime to work out YouTube's formats.</summary>
    public string? JsRuntime { get; private set; }

    /// <summary>Tools the app could not find; empty means everything it needs is there.</summary>
    public List<string> MissingTools()
    {
        var missing = new List<string>();
        if (!YtDlpReady) missing.Add("yt-dlp");
        if (!FfmpegReady) missing.Add("ffmpeg");
        return missing;
    }

    /// <summary>Adds the platform's extension to a tool name.</summary>
    public static string ExecutableName(string name)
        => OperatingSystem.IsWindows() ? name + ".exe" : name;

    /// <summary>Finds a tool: the configured path first, then the copy shipped with the app, then the system.</summary>
    public static string? Resolve(string? configured, string name)
    {
        var exe = ExecutableName(name);

        if (!string.IsNullOrWhiteSpace(configured))
        {
            var candidate = configured.Trim().Trim('"');
            if (Directory.Exists(candidate))
            {
                var inside = Path.Combine(candidate, exe);
                if (File.Exists(inside)) return inside;
            }
            if (File.Exists(candidate)) return candidate;
        }

        var dirs = new List<string> { AppPaths.BinDir, AppPaths.AppDir };
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        foreach (var dir in ExtraDirs())
            dirs.Add(dir);

        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var full = Path.Combine(dir, exe);
                if (File.Exists(full)) return full;
            }
            catch
            {
                // A malformed PATH entry must never stop the search.
            }
        }

        return null;
    }

    private static IEnumerable<string> ExtraDirs()
    {
        var list = new List<string>();

        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            list.Add(Path.Combine(local, "Microsoft", "WinGet", "Links"));
            list.Add(Path.Combine(profile, "scoop", "shims"));
            list.Add(Path.Combine(local, "Programs", "ffmpeg", "bin"));
            list.Add(Path.Combine(programFiles, "ffmpeg", "bin"));
            list.Add(@"C:\ffmpeg\bin");
            list.Add(Path.Combine(roaming, "Python", "Scripts"));

            // pip --user puts yt-dlp under AppData\Roaming\Python\Python3xx\Scripts
            foreach (var dir in SafeDirectories(Path.Combine(roaming, "Python"), "Python3*"))
                list.Add(Path.Combine(dir, "Scripts"));
        }
        else
        {
            list.Add("/usr/local/bin");
            list.Add("/opt/homebrew/bin");
            list.Add("/usr/bin");
            list.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin"));
        }

        return list;
    }

    private static IEnumerable<string> SafeDirectories(string root, string pattern)
    {
        try
        {
            return Directory.Exists(root) ? Directory.GetDirectories(root, pattern) : Array.Empty<string>();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>Runs "&lt;tool&gt; --version" and returns the first line, or null.</summary>
    public async Task<string?> VersionAsync(string? toolPath, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(toolPath)) return null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            var flag = Path.GetFileNameWithoutExtension(toolPath)
                .Contains("yt-dlp", StringComparison.OrdinalIgnoreCase) ? "--version" : "-version";

            var result = await ProcessRunner.RunAsync(toolPath, new[] { flag }, null, null, null, cts.Token);
            if (result.ExitCode != 0 && string.IsNullOrWhiteSpace(result.StdOut + result.StdErr)) return null;

            // yt-dlp prints to stdout; ffmpeg prints its banner to stderr. Debug lines are
            // not a version.
            var line = (result.StdOut + "\n" + result.StdErr)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault(l => !l.StartsWith("[", StringComparison.Ordinal));
            return line;
        }
        catch
        {
            return null;
        }
    }
}
