using System.Text;
using System.Text.Json;
using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>An error with a stable code the UI can translate.</summary>
public sealed class ZanzelException : Exception
{
    /// <summary>Builds the error payload the window reads: a code it can translate and a sentence it can show.</summary>
    public ZanzelException(JobErrorCode code, string message, string? detail = null) : base(message)
    {
        Code = code;
        Detail = detail;
    }

    /// <summary>The reason, as a value.</summary>
    public JobErrorCode Code { get; }

    /// <summary>The same reason as the name that travels over the API.</summary>
    public string CodeName => Code.ToString();
    /// <summary>Tool output behind the error, when there is any.</summary>
    public string? Detail { get; }
}

/// <summary>Caches inspect results so a format id can be resolved later without a second network call.</summary>
public sealed class InspectCache
{
    private readonly Dictionary<string, (DateTimeOffset At, MediaInfo Info)> _map = new();
    private readonly object _gate = new();
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    /// <summary>One job by id, or null when it is gone.</summary>
    public MediaInfo? Get(string url)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(url, out var hit) && DateTimeOffset.Now - hit.At < Ttl) return hit.Info;
            return null;
        }
    }

    /// <summary>Remembers an inspect result so a later request does not hit the network again.</summary>
    public void Set(string url, MediaInfo info)
    {
        lock (_gate)
        {
            _map[url] = (DateTimeOffset.Now, info);
            if (_map.Count > 40)
            {
                var oldest = _map.OrderBy(kv => kv.Value.At).First().Key;
                _map.Remove(oldest);
            }
        }
    }
}

/// <summary>Inspects URLs and builds yt-dlp command lines.</summary>
public sealed class YtDlpService
{
    /// <summary>The line format the runner parses; kept next to the parser so the two cannot drift.</summary>
    public const string ProgressTemplate = YtDlpArguments.ProgressTemplate;

    /// <summary>Prefix yt-dlp prints in front of the finished file's path.</summary>
    public const string FileMarker = YtDlpArguments.FileMarker;

    private readonly ToolLocator _tools;
    private readonly SettingsStore _settings;
    private readonly FeedReader _feeds;
    private readonly InspectCache _cache;
    private readonly DirectDownloader _direct;

    public YtDlpService(ToolLocator tools, SettingsStore settings, FeedReader feeds, InspectCache cache, DirectDownloader direct)
    {
        _tools = tools;
        _settings = settings;
        _feeds = feeds;
        _cache = cache;
        _direct = direct;
    }

    /// <summary>Runs yt-dlp's metadata probe and returns what the window shows for a link.</summary>
    public async Task<MediaInfo> InspectAsync(string url, CancellationToken ct)
    {
        url = (url ?? "").Trim();
        if (url.Length == 0) throw new ZanzelException(JobErrorCode.bad_url, "No URL was given.");
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(url)) throw new ZanzelException(JobErrorCode.bad_url, "Only http and https URLs are supported.");
        }

        var cached = _cache.Get(url);
        if (cached is not null) return cached;

        // A link that points straight at a file (image, PDF, zip, installer) is not a page
        // with a player, so it is handled by the plain downloader.
        if (Categories.LooksLikeDirectFile(url))
        {
            var direct = await _direct.ProbeAsync(url, ct);

            // Some servers refuse HEAD. The extension already says this is a file, so take
            // the name and the category from the link itself.
            if (direct is null)
            {
                var name = Path.GetFileName(new Uri(url).AbsolutePath);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    direct = new DirectFileInfo(
                        url,
                        FileNameSanitizer.Sanitize(Uri.UnescapeDataString(name), 120),
                        null,
                        null,
                        Categories.FromFileName(name));
                }
            }

            if (direct is not null && (direct.ContentType is null ||
                !direct.ContentType.Contains("html", StringComparison.OrdinalIgnoreCase)))
            {
                var fileInfo = new MediaInfo
                {
                    Kind = "file",
                    Source = "direct",
                    Url = url,
                    Title = direct.FileName,
                    FileName = direct.FileName,
                    Bytes = direct.SizeBytes,
                    ContentType = direct.ContentType,
                    Category = direct.Category
                };
                _cache.Set(url, fileInfo);
                return fileInfo;
            }
        }

        // Podcast and RSS feeds are not yt-dlp's job; read them directly.
        var feed = await _feeds.TryReadAsync(url, ct);
        if (feed is not null)
        {
            _cache.Set(url, feed);
            return feed;
        }

        if (!_tools.YtDlpReady)
            throw new ZanzelException(JobErrorCode.tool_missing, "yt-dlp was not found on this computer.");

        var args = new List<string> { "--dump-single-json", "--flat-playlist", "--no-warnings", "--socket-timeout", "20", "--retries", "3" };
        YtDlpArguments.AddNetworkArgs(args, _settings.Current);
        args.Add(url);

        var result = await ProcessRunner.RunAsync(_tools.YtDlp!, args, null, null, null, ct);
        if (result.ExitCode != 0)
        {
            var (code, message) = YtDlpOutput.MapError(result.StdErr + "\n" + result.StdOut);
            throw new ZanzelException(code, message, result.ErrorTail());
        }

        MediaInfo info;
        try
        {
            info = YtDlpOutput.ParseJson(result.StdOut, url);
        }
        catch (JsonException ex)
        {
            throw new ZanzelException(JobErrorCode.parse_failed, "Could not read the site's metadata.", ex.Message);
        }

        _cache.Set(url, info);
        return info;
    }

}
