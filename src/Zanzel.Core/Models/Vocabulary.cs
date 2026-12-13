namespace Zanzel.Core.Models;

// The words Zanzel passes around. They travel to the window, the extension and the saved files as
// their own names, so the member names are the wire format and must not be renamed casually.

/// <summary>Where a job is inside its own pipeline, for the line under its title.</summary>
public enum JobStage
{
    queued,
    scheduled,
    download,
    merge,
    extract,
    compress,
    done,
    paused
}

/// <summary>A failure reason the window can translate. One value per thing that can go wrong.</summary>
public enum JobErrorCode
{
    bad_url,
    bad_segment,
    tool_missing,
    ffmpeg_missing,
    download_failed,
    trim_failed,
    compress_failed,
    parse_failed,
    too_many_items,
    bot_check,
    impersonation,
    @private,
    unsupported_url,
    unavailable,
    forbidden,
    not_found,
    network,
    format_unavailable,
    rate_limited
}

/// <summary>How hard the optional re-encode should push.</summary>
public enum CompressQuality
{
    high,
    balanced,
    small
}

/// <summary>Audio container to extract when the download is audio only.</summary>
public enum AudioFormat
{
    mp3,
    m4a,
    opus
}

/// <summary>
/// Turns whatever arrived from a request or a settings file into a known value. Anything
/// unrecognised falls back to the default instead of throwing: a bad value from an old settings
/// file or a hand-made request must not stop the app.
/// </summary>
public static class Vocabulary
{
    /// <summary>Reads a compression level from a request or a settings file, falling back to balanced.</summary>
    public static CompressQuality ParseCompressQuality(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "high" => CompressQuality.high,
        "small" => CompressQuality.small,
        _ => CompressQuality.balanced
    };

    /// <summary>Reads an audio container from a request or a settings file, falling back to mp3.</summary>
    public static AudioFormat ParseAudioFormat(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "m4a" => AudioFormat.m4a,
        "opus" => AudioFormat.opus,
        _ => AudioFormat.mp3
    };

    /// <summary>Reads a failure code back from a saved job, falling back to download_failed.</summary>
    public static JobErrorCode ParseErrorCode(string? value) =>
        Enum.TryParse<JobErrorCode>(value, ignoreCase: true, out var parsed) ? parsed : JobErrorCode.download_failed;

    /// <summary>Reads a job stage back from a saved job, falling back to queued.</summary>
    public static JobStage ParseStage(string? value) =>
        Enum.TryParse<JobStage>(value, ignoreCase: true, out var parsed) ? parsed : JobStage.queued;
}
