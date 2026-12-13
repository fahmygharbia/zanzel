using System.Text;
using System.Text.Json;
using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>An error with a stable code the UI can translate.</summary>
public sealed class ZanzelException : Exception
{
    public ZanzelException(JobErrorCode code, string message, string? detail = null) : base(message)
    {
        Code = code;
        Detail = detail;
    }

    /// <summary>The reason, as a value.</summary>
    public JobErrorCode Code { get; }

    /// <summary>The same reason as the name that travels over the API.</summary>
    public string CodeName => Code.ToString();
    public string? Detail { get; }
}

/// <summary>Caches inspect results so a format id can be resolved later without a second network call.</summary>
public sealed class InspectCache
{
    private readonly Dictionary<string, (DateTimeOffset At, MediaInfo Info)> _map = new();
    private readonly object _gate = new();
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    public MediaInfo? Get(string url)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(url, out var hit) && DateTimeOffset.Now - hit.At < Ttl) return hit.Info;
            return null;
        }
    }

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
    public const string ProgressTemplate =
        "download:ZANZEL_PROG|%(progress.downloaded_bytes)s|%(progress.total_bytes_estimate)s|" +
        "%(progress.total_bytes)s|%(progress.speed)s|%(progress.eta)s|" +
        "%(progress.fragment_index)s|%(progress.fragment_count)s";

    public const string FileMarker = "ZANZEL_FILE:";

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
        AddNetworkArgs(args, _settings.Current);
        args.Add(url);

        var result = await ProcessRunner.RunAsync(_tools.YtDlp!, args, null, null, null, ct);
        if (result.ExitCode != 0)
        {
            var (code, message) = MapError(result.StdErr + "\n" + result.StdOut);
            throw new ZanzelException(code, message, result.ErrorTail());
        }

        MediaInfo info;
        try
        {
            info = ParseJson(result.StdOut, url);
        }
        catch (JsonException ex)
        {
            throw new ZanzelException(JobErrorCode.parse_failed, "Could not read the site's metadata.", ex.Message);
        }

        _cache.Set(url, info);
        return info;
    }

    private static void AddNetworkArgs(List<string> args, AppSettingsModel s)
    {
        if (!string.IsNullOrWhiteSpace(s.Proxy))
        {
            args.Add("--proxy");
            args.Add(s.Proxy.Trim());
        }
        if (!string.IsNullOrWhiteSpace(s.CookiesFromBrowser))
        {
            args.Add("--cookies-from-browser");
            args.Add(s.CookiesFromBrowser);
        }
    }

    public static MediaInfo ParseJson(string json, string url)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var type = root.TryGetProperty("_type", out var t) ? t.GetString() ?? "video" : "video";

        if (type == "playlist" || type == "multi_video")
            return ParsePlaylist(root, url);

        return ParseVideo(root, url);
    }

    private static MediaInfo ParsePlaylist(JsonElement root, string url)
    {
        var info = new MediaInfo
        {
            Kind = "playlist",
            Source = "ytdlp",
            Url = url,
            Title = Str(root, "title") ?? Str(root, "id") ?? "Playlist",
            Uploader = Str(root, "uploader") ?? Str(root, "channel"),
            Description = Trim(Str(root, "description"), 400)
        };

        var entries = new List<PlaylistEntry>();
        var index = 0;
        if (root.TryGetProperty("entries", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in arr.EnumerateArray())
            {
                index++;
                if (entries.Count >= 500)
                {
                    info.Truncated = true;
                    break;
                }
                var entryUrl = Str(e, "webpage_url") ?? Str(e, "url") ?? "";
                if (entryUrl.Length > 0 && !entryUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    // Some extractors give only an id in flat mode; the parent URL plus
                    // --playlist-items handles those.
                    entryUrl = "";
                }
                var title = Str(e, "title") ?? Str(e, "id") ?? $"#{index}";
                entries.Add(new PlaylistEntry
                {
                    Index = index,
                    Id = Str(e, "id") ?? "",
                    Title = title,
                    DurationSeconds = Num(e, "duration"),
                    Url = entryUrl,
                    Thumbnail = Thumbnail(e)
                });
            }
        }

        info.Entries = entries;
        info.EntryCount = root.TryGetProperty("playlist_count", out var pc) && pc.ValueKind == JsonValueKind.Number
            ? pc.GetInt32()
            : entries.Count;
        info.AudioOnly = false;
        return info;
    }

    private static MediaInfo ParseVideo(JsonElement root, string url)
    {
        var info = new MediaInfo
        {
            Kind = "video",
            Source = "ytdlp",
            Url = url,
            Title = Str(root, "title") ?? Str(root, "id") ?? "video",
            Description = Trim(Str(root, "description"), 400),
            DurationSeconds = Num(root, "duration"),
            Thumbnail = Thumbnail(root),
            Uploader = Str(root, "uploader") ?? Str(root, "channel"),
            IsLive = root.TryGetProperty("is_live", out var live) && live.ValueKind == JsonValueKind.True
        };

        var video = new Dictionary<int, MediaFormat>();
        var audio = new List<MediaFormat>();

        if (root.TryGetProperty("formats", out var formats) && formats.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in formats.EnumerateArray())
            {
                var vcodec = Str(f, "vcodec") ?? "none";
                var acodec = Str(f, "acodec") ?? "none";
                var hasVideo = vcodec != "none";
                var hasAudio = acodec != "none";
                if (!hasVideo && !hasAudio) continue;

                var height = (int?)Num(f, "height");
                var bytes = (long?)Num(f, "filesize") ?? (long?)Num(f, "filesize_approx");
                var tbr = Num(f, "tbr");
                var ext = Str(f, "ext") ?? "";

                var fmt = new MediaFormat
                {
                    FormatId = Str(f, "format_id") ?? "",
                    Kind = hasVideo ? "video" : "audio",
                    Height = height,
                    Width = (int?)Num(f, "width"),
                    Fps = Num(f, "fps"),
                    Ext = ext,
                    VideoCodec = hasVideo ? vcodec : null,
                    AudioCodec = hasAudio ? acodec : null,
                    Bytes = bytes,
                    BitrateKbps = tbr
                };

                if (hasVideo && height is > 0)
                {
                    fmt.Label = Label(fmt);
                    if (!video.TryGetValue(height.Value, out var existing) || (tbr ?? 0) > (existing.BitrateKbps ?? 0))
                        video[height.Value] = fmt;
                }
                else if (!hasVideo && hasAudio)
                {
                    var abr = Num(f, "abr");
                    fmt.BitrateKbps = abr ?? tbr;
                    fmt.Label = abr is > 0 ? $"{Math.Round(abr.Value)} kbps · {ext}" : $"audio · {ext}";
                    audio.Add(fmt);
                }
            }
        }

        info.Formats = video.Values.OrderByDescending(f => f.Height).ToList();
        info.AudioFormats = audio
            .GroupBy(f => Math.Round(f.BitrateKbps ?? 0))
            .Select(g => g.OrderBy(f => f.Ext).First())
            .OrderByDescending(f => f.BitrateKbps)
            .Take(6)
            .ToList();

        info.AudioOnly = info.Formats.Count == 0 && info.AudioFormats.Count > 0;
        return info;
    }

    private static string Label(MediaFormat f)
    {
        var sb = new StringBuilder($"{f.Height}p");
        if (f.Fps is > 50) sb.Append(" · 60fps");
        if (!string.IsNullOrEmpty(f.Ext)) sb.Append(" · ").Append(f.Ext);
        if (f.Bytes is > 0) sb.Append(" · ").Append(FormatBytes(f.Bytes.Value));
        return sb.ToString();
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return value >= 100 || unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.#} {units[unit]}";
    }

    private static string? Thumbnail(JsonElement e)
    {
        var direct = Str(e, "thumbnail");
        if (!string.IsNullOrEmpty(direct)) return direct;
        if (e.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array && thumbs.GetArrayLength() > 0)
        {
            var last = thumbs[thumbs.GetArrayLength() - 1];
            return Str(last, "url");
        }
        return null;
    }

    private static string? Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Num(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static string? Trim(string? value, int max)
        => string.IsNullOrWhiteSpace(value) ? null : value.Length <= max ? value : value[..max] + "…";

    /// <summary>Turns yt-dlp's stderr into a code the UI can translate plus a readable line.</summary>
    public static (JobErrorCode Code, string Message) MapError(string output)
    {
        var text = output ?? "";
        bool Has(params string[] needles) => needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));

        if (Has("Sign in to confirm", "not a bot", "confirm you’re not a bot", "confirm you're not a bot"))
            return (JobErrorCode.bot_check, "The site asked for a human check (bot verification). Use the browser-cookies option in settings, or try again later.");
        if (Has("impersonat"))
            return (JobErrorCode.impersonation, "This site needs yt-dlp's impersonation support (the curl_cffi extra) to answer.");
        if (Has("Private video", "login required", "Sign in to confirm your age", "This video is private"))
            return (JobErrorCode.@private, "This item is private or needs a signed-in account.");
        if (Has("Unsupported URL"))
            return (JobErrorCode.unsupported_url, "This link is not something yt-dlp can download.");
        if (Has("Video unavailable", "This video is unavailable", "removed by the uploader", "does not exist"))
            return (JobErrorCode.unavailable, "The item is unavailable, removed, or blocked in this region.");
        if (Has("HTTP Error 403", "403 Forbidden"))
            return (JobErrorCode.forbidden, "The site refused the download (403). Cookies from the browser often fix this.");
        if (Has("HTTP Error 404", "404 Not Found"))
            return (JobErrorCode.not_found, "The page or file was not found (404).");
        if (Has("ffmpeg", "not found") || Has("ffprobe", "not found"))
            return (JobErrorCode.ffmpeg_missing, "ffmpeg was not found, so the download could not be finished.");
        if (Has("timed out", "getaddrinfo", "Connection refused", "Temporary failure in name resolution", "Failed to resolve"))
            return (JobErrorCode.network, "The network request failed. Check the connection, or set a proxy in settings.");
        if (Has("Requested format is not available"))
            return (JobErrorCode.format_unavailable, "That quality is not available for this item. Pick another one.");
        return (JobErrorCode.download_failed, "The download failed.");
    }

    /// <summary>Full yt-dlp command line for one job.</summary>
    public List<string> BuildDownloadArgs(DownloadJob job, AppSettingsModel s, string outputDir, bool forceFullDownload = false)
    {
        var a = new List<string>
        {
            "--no-warnings",
            "--newline",
            "--no-simulate",
            "--progress",
            "--progress-template", ProgressTemplate,
            "--print", "after_move:" + FileMarker + "%(filepath)s",
            "--windows-filenames",
            "--no-mtime",
            // Resume instead of starting over: partial files stay on disk and a retry,
            // a resume after a pause, or a restart of the app continues from there.
            "--continue",
            "--part",
            "--retries", "5",
            "--fragment-retries", "10",
            "--socket-timeout", "20",
            "--concurrent-fragments", Math.Clamp(s.FragmentConcurrency, 1, 16).ToString(),
            "--paths", outputDir,
            "--output", OutputTemplate(job, s)
        };

        AddNetworkArgs(a, s);

        if (s.SpeedLimitKbps > 0)
        {
            a.Add("--limit-rate");
            a.Add($"{s.SpeedLimitKbps}K");
        }

        if (!string.IsNullOrWhiteSpace(s.SubtitleLanguage))
        {
            a.Add("--write-subs");
            a.Add("--write-auto-subs");
            a.Add("--sub-langs");
            a.Add(s.SubtitleLanguage);
            a.Add("--sub-format");
            a.Add("srt/best");
            if (s.EmbedSubtitles) a.Add("--embed-subs");
        }

        if (!string.IsNullOrEmpty(_tools.Ffmpeg))
        {
            a.Add("--ffmpeg-location");
            a.Add(Path.GetDirectoryName(_tools.Ffmpeg)!);
        }

        if (job.PlaylistIndex is > 0)
        {
            a.Add("--playlist-items");
            a.Add(job.PlaylistIndex.Value.ToString());
        }
        else
        {
            // A video that lives inside a playlist must not pull the whole playlist.
            a.Add("--no-playlist");
        }

        if (job.Kind == JobKind.audio)
        {
            a.Add("--format");
            a.Add("ba/b");
            a.Add("--extract-audio");
            a.Add("--audio-format");
            a.Add(job.AudioFormat.ToString());
            a.Add("--audio-quality");
            a.Add("0");
        }
        else
        {
            a.Add("--format");
            a.Add(VideoSelector(job));
            a.Add("--merge-output-format");
            a.Add("mp4");
        }

        if (!forceFullDownload && job.Segment is { IsValid: true } seg)
        {
            a.Add("--download-sections");
            a.Add($"*{Hms(seg.Start)}-{Hms(seg.End)}");
            if (job.PreciseCut) a.Add("--force-keyframes-at-cuts");
        }

        a.Add(job.Url);
        return a;
    }

    public static string Hms(double seconds)
    {
        if (seconds < 0) seconds = 0;
        var span = TimeSpan.FromSeconds(Math.Round(seconds));
        return $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}";
    }

    public string VideoSelector(DownloadJob job)
    {
        if (!string.IsNullOrEmpty(job.FormatId))
        {
            var cached = _cache.Get(job.Url);
            var exact = cached?.Formats.FirstOrDefault(f => f.FormatId == job.FormatId);
            // A video-only stream needs an audio stream merged in; a muxed one does not.
            return exact is { HasAudio: false }
                ? $"{job.FormatId}+ba/{job.FormatId}/b"
                : $"{job.FormatId}/b";
        }

        if (job.MaxHeight is > 0)
        {
            var h = job.MaxHeight.Value;
            return $"bv*[height<={h}]+ba/b[height<={h}]/bv*+ba/b";
        }

        return "bv*+ba/b";
    }

    private static string OutputTemplate(DownloadJob job, AppSettingsModel settings)
    {
        // The start time goes into the name so two clips of the same video never collide.
        var suffix = job.Segment is { IsValid: true } seg ? $" [clip {Hms(seg.Start).Replace(':', '-')}]" : "";

        // A feed or a playlist gives us a real title, so use it instead of whatever the
        // site's page title happens to be. "%" is a template escape, so it is stripped.
        if (!string.IsNullOrWhiteSpace(job.OutputName))
            return job.OutputName!.Replace("%", "_") + suffix + ".%(ext)s";

        // The chosen quality belongs in the name: the same video at 240p and at 720p must
        // not share a file, or the second download would be skipped as already present.
        var quality = job.MaxHeight is > 0 ? $" {job.MaxHeight}p"
            : !string.IsNullOrEmpty(job.FormatId) ? $" {job.FormatId}"
            : "";

        // Folder organisation: one subfolder per site, or per playlist when there is one.
        var folder = !settings.OrganizeFolders ? ""
            : job.PlaylistIndex is > 0 && job.PlaylistTitle is not null ? "%(playlist_title).60B/"
            : "%(extractor_key)s/";

        if (job.PlaylistIndex is > 0 && job.PlaylistTitle is not null)
            return folder + "%(playlist_index)03d - %(title).100B [%(id)s]" + quality + suffix + ".%(ext)s";
        return folder + "%(title).120B [%(id)s]" + quality + suffix + ".%(ext)s";
    }
}
