namespace Zanzel.Core.Models;

public sealed class InspectRequest
{
    public string Url { get; set; } = "";
}

public sealed class CreateJobsRequest
{
    public string Url { get; set; } = "";
    public string Kind { get; set; } = "video";
    public string? FormatId { get; set; }
    public int? MaxHeight { get; set; }
    /// <summary>"single", "all" or "items". Only meaningful when the URL resolves to a playlist.</summary>
    public string? PlaylistMode { get; set; }
    public List<PlaylistEntry>? Entries { get; set; }
    public SegmentRange? Segment { get; set; }
    public bool Compress { get; set; }
    public string? CompressQuality { get; set; }
    public int? CompressMaxHeight { get; set; }
    public string? AudioFormat { get; set; }
    public bool PreciseCut { get; set; }
    /// <summary>Optional ISO timestamp; the job waits until then.</summary>
    public DateTimeOffset? StartAt { get; set; }
    /// <summary>For a plain file: what the server said it is.</summary>
    public string? ContentType { get; set; }
    public string? Title { get; set; }
    /// <summary>What the user wants the file called. Sanitised before it reaches the disk.</summary>
    public string? OutputName { get; set; }
    public string? PlaylistTitle { get; set; }
}

public sealed class SettingsDto
{
    public string ProjectFolder { get; set; } = "";
    public Dictionary<string, string> CategoryFolders { get; set; } = new();
    public string Theme { get; set; } = "auto";
    /// <summary>Kept for older clients: the same value as ProjectFolder.</summary>
    public string DownloadFolder { get; set; } = "";
    public int Concurrency { get; set; } = 2;
    public string DefaultQuality { get; set; } = "best";
    public string DefaultAudioFormat { get; set; } = "mp3";
    public string DefaultCompressQuality { get; set; } = "balanced";
    public bool KeepOriginalAfterCompress { get; set; }
    public bool PreciseCut { get; set; }
    public string CookiesFromBrowser { get; set; } = "";
    public string YtDlpPath { get; set; } = "";
    public string FfmpegPath { get; set; } = "";
    public string FfprobePath { get; set; } = "";
    public string Language { get; set; } = "ar";
    public int FragmentConcurrency { get; set; } = 4;
    public string Proxy { get; set; } = "";
    public bool OpenFolderWhenDone { get; set; }
    public int SpeedLimitKbps { get; set; }
    public string SubtitleLanguage { get; set; } = "";
    public bool EmbedSubtitles { get; set; } = true;
    public bool OrganizeFolders { get; set; } = true;
    public bool WatchClipboard { get; set; }
    public bool NotifyOnFinish { get; set; } = true;
}

public sealed class HealthDto
{
    public bool Ok { get; set; }
    public string App { get; set; } = "zanzel";
    public string Version { get; set; } = "";
    public int Port { get; set; }
    public string DataDir { get; set; } = "";
    public string ProjectFolder { get; set; } = "";
    public string? YtDlpPath { get; set; }
    public string? FfmpegPath { get; set; }
    public string? FfprobePath { get; set; }
    public string? YtDlpVersion { get; set; }
    public string? FfmpegVersion { get; set; }
    public List<string> MissingTools { get; set; } = new();
    public string? JsRuntime { get; set; }
    public List<string> Platforms { get; set; } = new();
    public int ActiveJobs { get; set; }
    public int QueuedJobs { get; set; }
    public int PausedJobs { get; set; }
}

public sealed class OpenFolderRequest
{
    public string? JobId { get; set; }
    public string? Path { get; set; }
}

public sealed class JobsResponse
{
    public List<DownloadJob> Jobs { get; set; } = new();
}

public sealed class RemovedResponse
{
    public int Removed { get; set; }
}

public sealed class OpenedResponse
{
    public bool Opened { get; set; }
}

public sealed class ApiError
{
    public string Error { get; set; } = "";
    /// <summary>Stable code the client localizes: bot_check, unsupported_url, tool_missing, ...</summary>
    public string? Code { get; set; }
    public string? Detail { get; set; }

    public static ApiError Create(string code, string message, string? detail = null)
        => new() { Code = code, Error = message, Detail = detail };
}

/// <summary>What the window shows about the browser extension.</summary>
public sealed class ExtensionStatusDto
{
    public string Folder { get; set; } = "";
    public bool FolderReady { get; set; }
    public bool Connected { get; set; }
    public DateTimeOffset? LastSeen { get; set; }
    public string? Browser { get; set; }
    public List<ExtensionBrowserDto> Browsers { get; set; } = new();
}

public sealed class ExtensionBrowserDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Found { get; set; }
}

public sealed class ExtensionOpenRequest
{
    public string? Browser { get; set; }
}

public sealed class ExtensionPingRequest
{
    public string? Browser { get; set; }
    public string? Version { get; set; }
}

public sealed class ExtensionPingResponse
{
    public bool Ok { get; set; } = true;
    public string? Folder { get; set; }
}
