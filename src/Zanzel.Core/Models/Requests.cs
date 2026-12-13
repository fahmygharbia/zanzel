namespace Zanzel.Core.Models;

public sealed class InspectRequest
{
    /// <summary>The link the person gave, exactly as it was given.</summary>
    public string Url { get; set; } = "";
}

public sealed class CreateJobsRequest
{
    /// <summary>The link the person gave, exactly as it was given.</summary>
    public string Url { get; set; } = "";
    /// <summary>Video, audio or a plain file: decides which tools run.</summary>
    public string Kind { get; set; } = "video";
    /// <summary>Exact yt-dlp format id to fetch, when the person picked one.</summary>
    public string? FormatId { get; set; }
    /// <summary>Ceiling for the video height, when the person picked a quality by height.</summary>
    public int? MaxHeight { get; set; }
    /// <summary>"single", "all" or "items". Only meaningful when the URL resolves to a playlist.</summary>
    public string? PlaylistMode { get; set; }
    /// <summary>Which playlist items to download; null means the whole list.</summary>
    public List<PlaylistEntry>? Entries { get; set; }
    /// <summary>Part of the media to keep, when only a section was asked for.</summary>
    public SegmentRange? Segment { get; set; }
    /// <summary>Re-encode the result after downloading.</summary>
    public bool Compress { get; set; }
    /// <summary>How hard the re-encode pushes: smaller file or better picture.</summary>
    public string? CompressQuality { get; set; }
    /// <summary>Cap the height while compressing.</summary>
    public int? CompressMaxHeight { get; set; }
    /// <summary>Container to extract when the job is audio only.</summary>
    public string? AudioFormat { get; set; }
    /// <summary>Re-encode the cut instead of copying the stream, for a cut that lands exactly.</summary>
    public bool PreciseCut { get; set; }
    /// <summary>Optional ISO timestamp; the job waits until then.</summary>
    public DateTimeOffset? StartAt { get; set; }
    /// <summary>For a plain file: what the server said it is.</summary>
    public string? ContentType { get; set; }
    /// <summary>What the item is called, as the site reported it.</summary>
    public string? Title { get; set; }
    /// <summary>What the user wants the file called. Sanitised before it reaches the disk.</summary>
    public string? OutputName { get; set; }
    /// <summary>Name of the list this job came from, when it came from one.</summary>
    public string? PlaylistTitle { get; set; }
}

public sealed class SettingsDto
{
    /// <summary>Folder downloads are saved under.</summary>
    public string ProjectFolder { get; set; } = "";
    /// <summary>Folder name to use for each category, when the person renamed them.</summary>
    public Dictionary<string, string> CategoryFolders { get; set; } = new();
    /// <summary>auto, dark or light.</summary>
    public string Theme { get; set; } = "auto";
    /// <summary>Kept for older clients: the same value as ProjectFolder.</summary>
    public string DownloadFolder { get; set; } = "";
    /// <summary>How many downloads run at once.</summary>
    public int Concurrency { get; set; } = 2;
    /// <summary>Quality new downloads start with.</summary>
    public string DefaultQuality { get; set; } = "best";
    /// <summary>Audio container new downloads start with.</summary>
    public string DefaultAudioFormat { get; set; } = "mp3";
    /// <summary>Compression level new downloads start with.</summary>
    public string DefaultCompressQuality { get; set; } = "balanced";
    /// <summary>Keep the original file next to the compressed one.</summary>
    public bool KeepOriginalAfterCompress { get; set; }
    /// <summary>Re-encode the cut instead of copying the stream, for a cut that lands exactly.</summary>
    public bool PreciseCut { get; set; }
    /// <summary>Browser to read cookies from, for sites that need a sign-in.</summary>
    public string CookiesFromBrowser { get; set; } = "";
    /// <summary>Path to yt-dlp, when the person pointed at their own copy.</summary>
    public string YtDlpPath { get; set; } = "";
    /// <summary>Path to ffmpeg, when the person pointed at their own copy.</summary>
    public string FfmpegPath { get; set; } = "";
    /// <summary>Path to ffprobe, when the person pointed at their own copy.</summary>
    public string FfprobePath { get; set; } = "";
    /// <summary>Language code the window speaks.</summary>
    public string Language { get; set; } = "ar";
    /// <summary>How many pieces of one download are fetched at once.</summary>
    public int FragmentConcurrency { get; set; } = 4;
    /// <summary>Proxy address, when the network needs one.</summary>
    public string Proxy { get; set; } = "";
    /// <summary>Whether to open the folder when a download finishes.</summary>
    public bool OpenFolderWhenDone { get; set; }
    /// <summary>Speed cap in kilobits per second; zero means no cap.</summary>
    public int SpeedLimitKbps { get; set; }
    /// <summary>Subtitle languages to fetch, by name.</summary>
    public string SubtitleLanguage { get; set; } = "";
    /// <summary>Embed the subtitles into the file rather than saving them beside it.</summary>
    public bool EmbedSubtitles { get; set; } = true;
    /// <summary>File downloads into folders by type.</summary>
    public bool OrganizeFolders { get; set; } = true;
    /// <summary>Whether to offer a download when a link is copied.</summary>
    public bool WatchClipboard { get; set; }
    /// <summary>Whether to show a notification when a download finishes.</summary>
    public bool NotifyOnFinish { get; set; } = true;
}

public sealed class HealthDto
{
    /// <summary>True when the service is up.</summary>
    public bool Ok { get; set; }
    /// <summary>Which app is answering, so a client can tell it apart from something else on the port.</summary>
    public string App { get; set; } = "zanzel";
    /// <summary>Version of the running app.</summary>
    public string Version { get; set; } = "";
    /// <summary>Port the service listens on.</summary>
    public int Port { get; set; }
    /// <summary>Where the app keeps its data, so support can look in the right place.</summary>
    public string DataDir { get; set; } = "";
    /// <summary>Folder downloads are saved under.</summary>
    public string ProjectFolder { get; set; } = "";
    /// <summary>Path to yt-dlp, when the person pointed at their own copy.</summary>
    public string? YtDlpPath { get; set; }
    /// <summary>Path to ffmpeg, when the person pointed at their own copy.</summary>
    public string? FfmpegPath { get; set; }
    /// <summary>Path to ffprobe, when the person pointed at their own copy.</summary>
    public string? FfprobePath { get; set; }
    /// <summary>Version yt-dlp reports.</summary>
    public string? YtDlpVersion { get; set; }
    /// <summary>Version ffmpeg reports.</summary>
    public string? FfmpegVersion { get; set; }
    /// <summary>Tools the app could not find; empty means everything it needs is there.</summary>
    public List<string> MissingTools { get; set; } = new();
    /// <summary>JavaScript runtime found for yt-dlp, or null when there is none.</summary>
    public string? JsRuntime { get; set; }
    /// <summary>Sites named in the window's help text.</summary>
    public List<string> Platforms { get; set; } = new();
    /// <summary>Jobs running right now.</summary>
    public int ActiveJobs { get; set; }
    /// <summary>Jobs waiting for a slot.</summary>
    public int QueuedJobs { get; set; }
    /// <summary>Jobs paused by the person.</summary>
    public int PausedJobs { get; set; }
}

public sealed class OpenFolderRequest
{
    /// <summary>Job whose folder should be opened, with its file selected.</summary>
    public string? JobId { get; set; }
    /// <summary>Folder to open, when no job was named.</summary>
    public string? Path { get; set; }
}

public sealed class JobsResponse
{
    /// <summary>The jobs that were created, in the order they will run.</summary>
    public List<DownloadJob> Jobs { get; set; } = new();
}

public sealed class RemovedResponse
{
    /// <summary>How many jobs were removed.</summary>
    public int Removed { get; set; }
}

public sealed class OpenedResponse
{
    /// <summary>True when the operating system accepted the request.</summary>
    public bool Opened { get; set; }
}

public sealed class ApiError
{
    /// <summary>What the tool said, in its own words, when the job failed.</summary>
    public string Error { get; set; } = "";
    /// <summary>Stable code the client localizes: bot_check, unsupported_url, tool_missing, ...</summary>
    public string? Code { get; set; }
    /// <summary>Tool output behind the error, when there is any.</summary>
    public string? Detail { get; set; }

    /// <summary>Builds the error payload the window reads: a code it can translate and a sentence it can show.</summary>
    public static ApiError Create(string code, string message, string? detail = null)
        => new() { Code = code, Error = message, Detail = detail };
}

/// <summary>What the window shows about the browser extension.</summary>
public sealed class ExtensionStatusDto
{
    /// <summary>Folder holding the unpacked extension that ships beside the app.</summary>
    public string Folder { get; set; } = "";
    /// <summary>True when that folder really contains a manifest, not just exists.</summary>
    public bool FolderReady { get; set; }
    /// <summary>True once the extension has called in at least once.</summary>
    public bool Connected { get; set; }
    /// <summary>When the extension last called in.</summary>
    public DateTimeOffset? LastSeen { get; set; }
    /// <summary>Browser the extension reported itself as.</summary>
    public string? Browser { get; set; }
    /// <summary>The browsers on this machine that can load the extension, and whether each was found.</summary>
    public List<ExtensionBrowserDto> Browsers { get; set; } = new();
}

public sealed class ExtensionBrowserDto
{
    /// <summary>Short identifier used in URLs, in the file name of nothing, and in the window.</summary>
    public string Id { get; set; } = "";
    /// <summary>The language name written in that language.</summary>
    public string Name { get; set; } = "";
    /// <summary>True when this browser was found on the machine.</summary>
    public bool Found { get; set; }
}

public sealed class ExtensionOpenRequest
{
    /// <summary>Browser the extension reported itself as.</summary>
    public string? Browser { get; set; }
}

public sealed class ExtensionPingRequest
{
    /// <summary>Browser the extension reported itself as.</summary>
    public string? Browser { get; set; }
    /// <summary>Version of the running app.</summary>
    public string? Version { get; set; }
}

public sealed class ExtensionPingResponse
{
    /// <summary>True when the service is up.</summary>
    public bool Ok { get; set; } = true;
    /// <summary>Folder holding the unpacked extension that ships beside the app.</summary>
    public string? Folder { get; set; }
}
