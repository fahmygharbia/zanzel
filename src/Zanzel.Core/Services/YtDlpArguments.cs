using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>
/// Builds yt-dlp command lines. This is the only place that knows which flags Zanzel passes, so a
/// change to the download behaviour is one edit here rather than a hunt through the runner.
/// </summary>
public sealed class YtDlpArguments
{
    private readonly ToolLocator _tools;
    private readonly InspectCache _cache;

    public YtDlpArguments(ToolLocator tools, InspectCache cache)
    {
        _tools = tools;
        _cache = cache;
    }

    /// <summary>The progress template yt-dlp fills in; the runner parses these lines.</summary>
    public const string ProgressTemplate =
        "download:ZANZEL_PROG|%(progress.downloaded_bytes)s|%(progress.total_bytes_estimate)s|" +
        "%(progress.total_bytes)s|%(progress.speed)s|%(progress.eta)s|" +
        "%(progress.fragment_index)s|%(progress.fragment_count)s";

    /// <summary>yt-dlp prints this marker in front of the finished file's path.</summary>
    public const string FileMarker = "ZANZEL_FILE:";

    /// <summary>Ignore the section and fetch the whole file, used when a site refuses a ranged download.</summary>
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

    /// <summary>Seconds as hh:mm:ss(.mmm), the form ffmpeg and yt-dlp both accept.</summary>
    public static string Hms(double seconds)
    {
        if (seconds < 0) seconds = 0;
        var span = TimeSpan.FromSeconds(Math.Round(seconds));
        return $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}";
    }

    /// <summary>The yt-dlp format expression for this job: a chosen format, a height ceiling, or the best there is.</summary>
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

        /// <summary>Adds proxy, cookie and rate options that apply to every yt-dlp call.</summary>
        public static void AddNetworkArgs(List<string> args, AppSettingsModel s)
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
}
