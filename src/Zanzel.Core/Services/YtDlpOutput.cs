using System.Text;
using System.Text.Json;
using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>
/// Reads what yt-dlp prints and turns it into Zanzel's own shapes: the JSON it emits for a link,
/// the progress lines it writes while downloading, and its error text. Nothing here starts a
/// process, so every rule can be tested against a captured string.
/// </summary>
public static class YtDlpOutput
{
    /// <summary>Reads yt-dlp's JSON for one link into a MediaInfo: video, playlist or nothing usable.</summary>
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

    /// <summary>Bytes as a short human string such as "19.5 MB".</summary>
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


    /// <summary>Reads yt-dlp's failure text and returns the code the window translates plus a sentence.</summary>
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

}
