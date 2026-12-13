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
    public bool IsValid => End > Start && Start >= 0;
}

/// <summary>A single download task: one file, one set of options.</summary>
public sealed class DownloadJob
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n")[..12];
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string? PlaylistTitle { get; set; }
    /// <summary>Literal output file stem (already sanitized) when we know a better title than the site's.</summary>
    public string? OutputName { get; set; }
    public int? PlaylistIndex { get; set; }
    public JobKind Kind { get; set; } = JobKind.video;
    /// <summary>What this download is, which decides its folder and its filter tab.</summary>
    public FileCategory Category { get; set; } = FileCategory.other;
    public string? ContentType { get; set; }
    public string? FormatId { get; set; }
    public int? MaxHeight { get; set; }
    public SegmentRange? Segment { get; set; }
    public bool PreciseCut { get; set; }
    public bool Compress { get; set; }
    public CompressQuality CompressQuality { get; set; } = CompressQuality.balanced;
    public int? CompressMaxHeight { get; set; }
    public AudioFormat AudioFormat { get; set; } = AudioFormat.mp3;
    /// <summary>When the job should start. Null means now; a future time schedules it.</summary>
    public DateTimeOffset? StartAt { get; set; }
    public JobStatus Status { get; set; } = JobStatus.queued;
    /// <summary>Which step of its own pipeline the job is on.</summary>
    public JobStage Stage { get; set; } = JobStage.queued;
    public double? Percent { get; set; }
    public long? DownloadedBytes { get; set; }
    public long? TotalBytes { get; set; }
    public double? SpeedBytes { get; set; }
    public double? EtaSeconds { get; set; }
    public string? FilePath { get; set; }
    public long? FileSize { get; set; }
    public string? Error { get; set; }
    public JobErrorCode? ErrorCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public List<string> Log { get; set; } = new();

    /// <summary>Set when a section download was refused and the clip is being cut locally.</summary>
    [JsonIgnore]
    public bool SegmentFallbackDone { get; set; }

    [JsonIgnore]
    public string FileName => string.IsNullOrEmpty(FilePath) ? "" : Path.GetFileName(FilePath);

    [JsonIgnore]
    public bool IsActive => Status is JobStatus.queued or JobStatus.running;

    public void AddLog(string line, int keep = 60)
    {
        Log.Add(line.Length > 400 ? line[..400] : line);
        if (Log.Count > keep) Log.RemoveRange(0, Log.Count - keep);
    }
}
