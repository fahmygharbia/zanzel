namespace Zanzel.Core.Models;

/// <summary>One selectable quality/format of a media item.</summary>
public sealed class MediaFormat
{
    /// <summary>Exact yt-dlp format id to fetch, when the person picked one.</summary>
    public string FormatId { get; set; } = "";
    /// <summary>Text to show in the quality list, such as "1080p · mp4".</summary>
    public string Label { get; set; } = "";
    /// <summary>"video" or "audio".</summary>
    public string Kind { get; set; } = "video";
    /// <summary>Vertical resolution in pixels, when the format has a picture.</summary>
    public int? Height { get; set; }
    /// <summary>Horizontal resolution in pixels.</summary>
    public int? Width { get; set; }
    /// <summary>Frames per second the source reports.</summary>
    public double? Fps { get; set; }
    /// <summary>Container extension, such as mp4 or webm.</summary>
    public string Ext { get; set; } = "";
    /// <summary>Video codec name, when the format carries video.</summary>
    public string? VideoCodec { get; set; }
    /// <summary>Audio codec name, when the format carries audio.</summary>
    public string? AudioCodec { get; set; }
    /// <summary>Size the server announced, when it announced one.</summary>
    public long? Bytes { get; set; }
    /// <summary>Bits per second in kilobits, used to estimate a size before downloading.</summary>
    public double? BitrateKbps { get; set; }

    /// <summary>True when the format carries an audio stream.</summary>
    public bool HasAudio => !string.IsNullOrEmpty(AudioCodec) && AudioCodec != "none";
    /// <summary>True when the format carries a video stream.</summary>
    public bool HasVideo => !string.IsNullOrEmpty(VideoCodec) && VideoCodec != "none";
}

/// <summary>One item inside a playlist, album, channel or podcast feed.</summary>
public sealed class PlaylistEntry
{
    /// <summary>Position in the playlist, as the site numbers it.</summary>
    public int Index { get; set; }
    /// <summary>Short identifier used in URLs, in the file name of nothing, and in the window.</summary>
    public string Id { get; set; } = "";
    /// <summary>What the item is called, as the site reported it.</summary>
    public string Title { get; set; } = "";
    /// <summary>Length of the item in seconds, when the site reported it.</summary>
    public double? DurationSeconds { get; set; }
    /// <summary>The link the person gave, exactly as it was given.</summary>
    public string Url { get; set; } = "";
    /// <summary>Picture for the item or the video, when the site offers one.</summary>
    public string? Thumbnail { get; set; }
}

/// <summary>Result of inspecting a URL: either a single media item or a list of them.</summary>
public sealed class MediaInfo
{
    /// <summary>"video", "playlist" or "file".</summary>
    public string Kind { get; set; } = "video";
    /// <summary>"ytdlp" for anything yt-dlp resolves, "feed" for RSS/Atom podcast feeds.</summary>
    public string Source { get; set; } = "ytdlp";
    /// <summary>What the item is called, as the site reported it.</summary>
    public string Title { get; set; } = "";
    /// <summary>Long description the site gave, when it gave one.</summary>
    public string? Description { get; set; }
    /// <summary>Length of the item in seconds, when the site reported it.</summary>
    public double? DurationSeconds { get; set; }
    /// <summary>Picture for the item or the video, when the site offers one.</summary>
    public string? Thumbnail { get; set; }
    /// <summary>Who published it, as the site named them.</summary>
    public string? Uploader { get; set; }
    /// <summary>The link the person gave, exactly as it was given.</summary>
    public string Url { get; set; } = "";
    /// <summary>True for a live stream, which has no fixed length and cannot be trimmed.</summary>
    public bool IsLive { get; set; }
    /// <summary>True when the media has no video track (podcast episode, audio track).</summary>
    public bool AudioOnly { get; set; }
    /// <summary>Video formats offered, best first, as the window shows them.</summary>
    public List<MediaFormat> Formats { get; set; } = new();
    /// <summary>Audio-only formats offered, for the audio mode.</summary>
    public List<MediaFormat> AudioFormats { get; set; } = new();
    /// <summary>Which playlist items to download; null means the whole list.</summary>
    public List<PlaylistEntry> Entries { get; set; } = new();
    /// <summary>How many items the playlist has, which can exceed the entries returned when the list is truncated.</summary>
    public int? EntryCount { get; set; }
    /// <summary>True when the playlist was cut short, so the window can say the list is partial.</summary>
    public bool Truncated { get; set; }
    /// <summary>For a plain file: what it is, its name and its size.</summary>
    public FileCategory? Category { get; set; }
    /// <summary>Just the file name of the finished file.</summary>
    public string? FileName { get; set; }
    /// <summary>Size the server announced, when it announced one.</summary>
    public long? Bytes { get; set; }
    /// <summary>Content type the server reported for a plain file.</summary>
    public string? ContentType { get; set; }
}
