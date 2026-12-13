namespace Zanzel.Core.Models;

/// <summary>One selectable quality/format of a media item.</summary>
public sealed class MediaFormat
{
    public string FormatId { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>"video" or "audio".</summary>
    public string Kind { get; set; } = "video";
    public int? Height { get; set; }
    public int? Width { get; set; }
    public double? Fps { get; set; }
    public string Ext { get; set; } = "";
    public string? VideoCodec { get; set; }
    public string? AudioCodec { get; set; }
    public long? Bytes { get; set; }
    public double? BitrateKbps { get; set; }

    public bool HasAudio => !string.IsNullOrEmpty(AudioCodec) && AudioCodec != "none";
    public bool HasVideo => !string.IsNullOrEmpty(VideoCodec) && VideoCodec != "none";
}

/// <summary>One item inside a playlist, album, channel or podcast feed.</summary>
public sealed class PlaylistEntry
{
    public int Index { get; set; }
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public double? DurationSeconds { get; set; }
    public string Url { get; set; } = "";
    public string? Thumbnail { get; set; }
}

/// <summary>Result of inspecting a URL: either a single media item or a list of them.</summary>
public sealed class MediaInfo
{
    /// <summary>"video", "playlist" or "file".</summary>
    public string Kind { get; set; } = "video";
    /// <summary>"ytdlp" for anything yt-dlp resolves, "feed" for RSS/Atom podcast feeds.</summary>
    public string Source { get; set; } = "ytdlp";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public double? DurationSeconds { get; set; }
    public string? Thumbnail { get; set; }
    public string? Uploader { get; set; }
    public string Url { get; set; } = "";
    public bool IsLive { get; set; }
    /// <summary>True when the media has no video track (podcast episode, audio track).</summary>
    public bool AudioOnly { get; set; }
    public List<MediaFormat> Formats { get; set; } = new();
    public List<MediaFormat> AudioFormats { get; set; } = new();
    public List<PlaylistEntry> Entries { get; set; } = new();
    public int? EntryCount { get; set; }
    public bool Truncated { get; set; }
    /// <summary>For a plain file: what it is, its name and its size.</summary>
    public FileCategory? Category { get; set; }
    public string? FileName { get; set; }
    public long? Bytes { get; set; }
    public string? ContentType { get; set; }
}
