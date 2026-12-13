using System.Text.Json.Serialization;

namespace Zanzel.Core.Models;

// Lowercase member names are deliberate: these values travel over the JSON API as-is,
// and the UI, the extension and the tests all compare them to "video", "done", "paused".
public enum JobKind
{
    video,
    audio,
    /// <summary>A plain file behind a link: an image, a PDF, a zip, an installer.</summary>
    file
}

public enum JobStatus
{
    queued,
    running,
    done,
    error,
    canceled,
    paused,
    scheduled
}

public sealed class SegmentRange
{
    /// <summary>Start offset in seconds.</summary>
    public double Start { get; set; }
    /// <summary>End offset in seconds.</summary>
    public double End { get; set; }

    [JsonIgnore]
    /// <summary>True when the end is after the start and the start is not negative.</summary>
    public bool IsValid => End > Start && Start >= 0;
}

/// <summary>A single download task: one file, one set of options.</summary>
public sealed class DownloadJob
{
    /// <summary>Short identifier used in URLs, in the file name of nothing, and in the window.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("n")[..12];
    /// <summary>The link the person gave, exactly as it was given.</summary>
    public string Url { get; set; } = "";
    /// <summary>What the item is called, as the site reported it.</summary>
    public string Title { get; set; } = "";
    /// <summary>Name of the list this job came from, when it came from one.</summary>
    public string? PlaylistTitle { get; set; }
    /// <summary>Literal output file stem (already sanitized) when we know a better title than the site's.</summary>
    public string? OutputName { get; set; }
    /// <summary>Position inside the playlist, so the window can show "3 of 20".</summary>
    public int? PlaylistIndex { get; set; }
    /// <summary>Video, audio or a plain file: decides which tools run.</summary>
    public JobKind Kind { get; set; } = JobKind.video;
    /// <summary>What this download is, which decides its folder and its filter tab.</summary>
    public FileCategory Category { get; set; } = FileCategory.other;
    /// <summary>Content type the server reported for a plain file.</summary>
    public string? ContentType { get; set; }
    /// <summary>Exact yt-dlp format id to fetch, when the person picked one.</summary>
    public string? FormatId { get; set; }
    /// <summary>Ceiling for the video height, when the person picked a quality by height.</summary>
    public int? MaxHeight { get; set; }
    /// <summary>Part of the media to keep, when only a section was asked for.</summary>
    public SegmentRange? Segment { get; set; }
    /// <summary>Re-encode the cut instead of copying the stream, for a cut that lands exactly.</summary>
    public bool PreciseCut { get; set; }
    /// <summary>Re-encode the result after downloading.</summary>
    public bool Compress { get; set; }
    /// <summary>How hard the re-encode pushes: smaller file or better picture.</summary>
    public CompressQuality CompressQuality { get; set; } = CompressQuality.balanced;
    /// <summary>Cap the height while compressing.</summary>
    public int? CompressMaxHeight { get; set; }
    /// <summary>Container to extract when the job is audio only.</summary>
    public AudioFormat AudioFormat { get; set; } = AudioFormat.mp3;
    /// <summary>When the job should start. Null means now; a future time schedules it.</summary>
    public DateTimeOffset? StartAt { get; set; }
    /// <summary>Where the job is in the queue: queued, running, done, error, canceled, paused, scheduled.</summary>
    public JobStatus Status { get; set; } = JobStatus.queued;
    /// <summary>Which step of its own pipeline the job is on.</summary>
    public JobStage Stage { get; set; } = JobStage.queued;
    /// <summary>Progress from 0 to 100, as yt-dlp reported it.</summary>
    public double? Percent { get; set; }
    /// <summary>Bytes written so far.</summary>
    public long? DownloadedBytes { get; set; }
    /// <summary>Size the source announced, when it announced one.</summary>
    public long? TotalBytes { get; set; }
    /// <summary>Bytes per second at the last progress line.</summary>
    public double? SpeedBytes { get; set; }
    /// <summary>Seconds the tool estimated are left.</summary>
    public double? EtaSeconds { get; set; }
    /// <summary>Where the finished file is, once there is one.</summary>
    public string? FilePath { get; set; }
    /// <summary>Size of the finished file on disk.</summary>
    public long? FileSize { get; set; }
    /// <summary>What the tool said, in its own words, when the job failed.</summary>
    public string? Error { get; set; }
    /// <summary>The failure reason as a value, so the window can translate it.</summary>
    public JobErrorCode? ErrorCode { get; set; }
    /// <summary>When the person asked for this job.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    /// <summary>When it actually began, after any schedule or queue wait.</summary>
    public DateTimeOffset? StartedAt { get; set; }
    /// <summary>When it ended, however it ended.</summary>
    public DateTimeOffset? FinishedAt { get; set; }
    /// <summary>The last lines of tool output, kept for the window and for support.</summary>
    public List<string> Log { get; set; } = new();

    /// <summary>Set when a section download was refused and the clip is being cut locally.</summary>
    [JsonIgnore]
    public bool SegmentFallbackDone { get; set; }

    [JsonIgnore]
    /// <summary>Just the file name of the finished file.</summary>
    public string FileName => string.IsNullOrEmpty(FilePath) ? "" : Path.GetFileName(FilePath);

    [JsonIgnore]
    /// <summary>True while the job is queued or running, which is what the concurrency limit counts.</summary>
    public bool IsActive => Status is JobStatus.queued or JobStatus.running;

    /// <summary>How many log lines to keep; the oldest are dropped first.</summary>
    public void AddLog(string line, int keep = 60)
    {
        Log.Add(line.Length > 400 ? line[..400] : line);
        if (Log.Count > keep) Log.RemoveRange(0, Log.Count - keep);
    }
}
