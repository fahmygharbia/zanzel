using System.Globalization;
using System.Text.Json;
using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

public sealed record MediaProbe(double? DurationSeconds, int? Width, int? Height, string? VideoCodec, string? AudioCodec, long? SizeBytes);

/// <summary>Thin wrapper over ffmpeg / ffprobe: probe, real re-encode compression, and trimming.</summary>
public sealed class FfmpegService
{
    private readonly ToolLocator _tools;

    public FfmpegService(ToolLocator tools) => _tools = tools;

    /// <summary>Reads a finished file with ffprobe: duration, streams, size.</summary>
    public async Task<MediaProbe?> ProbeAsync(string path, CancellationToken ct)
    {
        if (!_tools.FfmpegReady || !File.Exists(path)) return null;
        var args = new[]
        {
            "-v", "error", "-print_format", "json", "-show_format", "-show_streams", path
        };
        var result = await ProcessRunner.RunAsync(_tools.Ffprobe!, args, null, null, null, ct);
        if (result.ExitCode != 0) return null;

        try
        {
            using var doc = JsonDocument.Parse(result.StdOut);
            var root = doc.RootElement;
            double? duration = null;
            long? size = null;
            if (root.TryGetProperty("format", out var format))
            {
                if (format.TryGetProperty("duration", out var d) && double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                    duration = parsed;
                if (format.TryGetProperty("size", out var s) && long.TryParse(s.GetString(), out var parsedSize))
                    size = parsedSize;
            }

            int? width = null, height = null;
            string? vcodec = null, acodec = null;
            if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
            {
                foreach (var stream in streams.EnumerateArray())
                {
                    var type = stream.TryGetProperty("codec_type", out var t) ? t.GetString() : null;
                    if (type == "video" && vcodec is null)
                    {
                        vcodec = stream.TryGetProperty("codec_name", out var c) ? c.GetString() : null;
                        if (stream.TryGetProperty("width", out var w)) width = w.GetInt32();
                        if (stream.TryGetProperty("height", out var h)) height = h.GetInt32();
                    }
                    else if (type == "audio" && acodec is null)
                    {
                        acodec = stream.TryGetProperty("codec_name", out var c) ? c.GetString() : null;
                    }
                }
            }

            return new MediaProbe(duration, width, height, vcodec, acodec, size);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Constant-rate factor for a compression level: lower keeps more detail.</summary>
    public static int CrfFor(CompressQuality quality) => quality switch
    {
        CompressQuality.high => 20,
        CompressQuality.small => 29,
        _ => 24
    };

    /// <summary>Audio bitrate for a compression level.</summary>
    public static string AudioBitrateFor(CompressQuality quality) => quality switch
    {
        CompressQuality.high => "192k",
        CompressQuality.small => "96k",
        _ => "128k"
    };

    private string? _videoEncoder;

    /// <summary>
    /// The video encoder this ffmpeg actually carries. The GPL build has libx264; an LGPL
    /// build does not, so VP9 (BSD, present in both) stands in and the file becomes .webm.
    /// Probed once per process; ZANZEL_VIDEO_ENCODER forces a choice for testing.
    /// </summary>
    public async Task<string> VideoEncoderAsync(CancellationToken ct)
    {
        var forced = Environment.GetEnvironmentVariable("ZANZEL_VIDEO_ENCODER");
        if (!string.IsNullOrWhiteSpace(forced)) return forced.Trim();

        if (_videoEncoder is not null) return _videoEncoder;

        var result = await ProcessRunner.RunAsync(_tools.Ffmpeg!, new[] { "-hide_banner", "-encoders" },
            null, null, null, ct);
        var listing = result.StdOut + "\n" + result.StdErr;
        _videoEncoder = listing.Contains("libx264", StringComparison.Ordinal) ? "libx264"
            : listing.Contains("libvpx-vp9", StringComparison.Ordinal) ? "libvpx-vp9"
            : "mpeg4";
        return _videoEncoder;
    }

    /// <summary>
    /// Re-encodes the file so it really gets smaller. Never a stream copy.
    /// Replaces the original unless the caller asked to keep it.
    /// </summary>
    public async Task<string> CompressAsync(
        string inputPath,
        DownloadJob job,
        AppSettingsModel settings,
        Action<double?>? onProgress,
        Action<string>? log,
        CancellationToken ct)
    {
        if (!_tools.FfmpegReady)
            throw new ZanzelException(JobErrorCode.ffmpeg_missing, "ffmpeg was not found, so compression cannot run.");

        var dir = Path.GetDirectoryName(inputPath) ?? settings.ProjectFolder;
        var ext = Path.GetExtension(inputPath);
        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var outputExt = ext;
        var tempPath = Path.Combine(dir, $".zanzel-tmp-{job.Id}{outputExt}");

        var probe = await ProbeAsync(inputPath, ct);
        var duration = probe?.DurationSeconds;

        var args = new List<string> { "-hide_banner", "-v", "error", "-y", "-i", inputPath };

        var isAudioOnly = job.Kind == JobKind.audio || (probe is { VideoCodec: null });
        if (isAudioOnly)
        {
            var bitrate = AudioBitrateFor(job.CompressQuality);
            args.AddRange(new[] { "-vn", "-c:a", CodecFor(ext), "-b:a", bitrate });
        }
        else
        {
            var crf = CrfFor(job.CompressQuality);
            var encoder = await VideoEncoderAsync(ct);
            var webm = false;
            if (encoder == "libvpx-vp9")
            {
                // No H.264 encoder in this build (LGPL): VP9 is BSD-licensed and ships in both.
                outputExt = ".webm";
                webm = true;
                tempPath = Path.Combine(dir, $".zanzel-tmp-{job.Id}{outputExt}");
                args.AddRange(new[] { "-c:v", "libvpx-vp9", "-crf", crf.ToString(CultureInfo.InvariantCulture),
                    "-b:v", "0", "-row-mt", "1", "-cpu-used", "4", "-pix_fmt", "yuv420p" });
            }
            else if (encoder == "mpeg4")
            {
                args.AddRange(new[] { "-c:v", "mpeg4", "-q:v", "4", "-pix_fmt", "yuv420p" });
            }
            else
            {
                args.AddRange(new[] { "-c:v", "libx264", "-crf", crf.ToString(CultureInfo.InvariantCulture),
                    "-preset", "veryfast", "-pix_fmt", "yuv420p" });
            }
            if (job.CompressMaxHeight is > 0)
            {
                var h = job.CompressMaxHeight.Value;
                args.AddRange(new[] { "-vf", $"scale=-2:min({h}\\,ih)" });
            }
            if (webm) args.AddRange(new[] { "-c:a", "libopus", "-b:a", "128k", "-f", "webm" });
            else args.AddRange(new[] { "-c:a", "aac", "-b:a", "128k", "-movflags", "+faststart" });
        }

        args.AddRange(new[] { "-progress", "pipe:1", "-nostats", tempPath });

        var result = await ProcessRunner.RunAsync(_tools.Ffmpeg!, args, dir,
            line => ParseFfmpegProgress(line, duration, onProgress), null, ct);

        if (ct.IsCancellationRequested)
        {
            TryDelete(tempPath);
            throw new OperationCanceledException(ct);
        }

        if (result.ExitCode != 0 || !File.Exists(tempPath))
        {
            TryDelete(tempPath);
            var (code, message) = YtDlpOutput.MapError(result.StdErr);
            throw new ZanzelException(code == JobErrorCode.download_failed ? JobErrorCode.compress_failed : code,
                "Compression failed.", result.ErrorTail());
        }

        var before = new FileInfo(inputPath).Length;
        var after = new FileInfo(tempPath).Length;

        if (settings.KeepOriginalAfterCompress)
        {
            var target = UniquePath(Path.Combine(dir, baseName + "_compressed" + outputExt));
            File.Move(tempPath, target);
            log?.Invoke($"compress: {YtDlpOutput.FormatBytes(before)} -> {YtDlpOutput.FormatBytes(after)} (kept original)");
            return target;
        }

        var finalPath = string.Equals(outputExt, ext, StringComparison.OrdinalIgnoreCase)
            ? inputPath
            : UniquePath(Path.ChangeExtension(inputPath, outputExt));
        File.Delete(inputPath);
        File.Move(tempPath, finalPath);
        log?.Invoke($"compress: {YtDlpOutput.FormatBytes(before)} -> {YtDlpOutput.FormatBytes(after)}");
        return finalPath;
    }

    /// <summary>Fallback cut for when yt-dlp cannot download a section directly.</summary>
    public async Task<string> TrimAsync(
        string inputPath,
        SegmentRange segment,
        bool precise,
        Action<double?>? onProgress,
        CancellationToken ct)
    {
        if (!_tools.FfmpegReady)
            throw new ZanzelException(JobErrorCode.ffmpeg_missing, "ffmpeg was not found, so the clip cannot be cut.");

        var dir = Path.GetDirectoryName(inputPath) ?? ".";
        var ext = Path.GetExtension(inputPath);
        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var stem = baseName.Contains("[clip", StringComparison.Ordinal) ? baseName : baseName + " [clip]";
        var natural = Path.Combine(dir, stem + ext);

        // Re-cutting an existing clip replaces it, so ffmpeg writes to a temporary file
        // and the temporary file takes the real name afterwards.
        var replaceInPlace = string.Equals(natural, inputPath, StringComparison.OrdinalIgnoreCase);
        var target = replaceInPlace ? natural : UniquePath(natural);
        var writePath = replaceInPlace
            ? Path.Combine(dir, $".zanzel-trim-{Guid.NewGuid():n}"[..22] + ext)
            : target;

        var args = new List<string>
        {
            "-hide_banner", "-v", "error", "-y",
            "-ss", segment.Start.ToString("0.###", CultureInfo.InvariantCulture),
            "-to", segment.End.ToString("0.###", CultureInfo.InvariantCulture),
            "-i", inputPath
        };
        if (precise)
        {
            var targetExt = ext.ToLowerInvariant();
            if (targetExt is ".mp3") args.AddRange(new[] { "-vn", "-c:a", "libmp3lame", "-q:a", "2" });
            else if (targetExt is ".m4a" or ".aac") args.AddRange(new[] { "-vn", "-c:a", "aac", "-b:a", "192k" });
            else if (targetExt is ".opus" or ".webm") args.AddRange(new[] { "-vn", "-c:a", "libopus", "-b:a", "160k" });
            else
            {
                var encoder = await VideoEncoderAsync(ct);
                if (encoder == "libx264")
                    args.AddRange(new[] { "-c:v", "libx264", "-crf", "20", "-preset", "veryfast", "-c:a", "aac", "-b:a", "160k" });
                else
                    args.AddRange(new[] { "-c:v", "mpeg4", "-q:v", "4", "-c:a", "aac", "-b:a", "160k" });
            }
        }
        else args.AddRange(new[] { "-c", "copy" });
        args.AddRange(new[] { "-progress", "pipe:1", "-nostats", writePath });

        var duration = segment.End - segment.Start;
        var result = await ProcessRunner.RunAsync(_tools.Ffmpeg!, args, dir,
            line => ParseFfmpegProgress(line, duration, onProgress), null, ct);

        if (ct.IsCancellationRequested)
        {
            TryDelete(target);
            throw new OperationCanceledException(ct);
        }
        if (result.ExitCode != 0 || !File.Exists(writePath))
        {
            TryDelete(writePath);
            throw new ZanzelException(JobErrorCode.trim_failed, "Cutting the clip failed.", result.ErrorTail());
        }

        if (replaceInPlace)
        {
            TryDelete(inputPath);
            File.Move(writePath, inputPath);
            return inputPath;
        }
        return writePath;
    }

    private static void ParseFfmpegProgress(string line, double? duration, Action<double?>? onProgress)
    {
        if (onProgress is null) return;
        if (line.StartsWith("out_time_us=", StringComparison.Ordinal))
        {
            var raw = line["out_time_us=".Length..].Trim();
            if (long.TryParse(raw, out var micros) && duration is > 0)
                onProgress(Math.Clamp(micros / 1_000_000.0 / duration.Value * 100.0, 0, 100));
        }
        else if (line.StartsWith("out_time_ms=", StringComparison.Ordinal))
        {
            // Older builds report milliseconds under this key.
            var raw = line["out_time_ms=".Length..].Trim();
            if (long.TryParse(raw, out var value) && duration is > 0)
                onProgress(Math.Clamp(value / 1000.0 / duration.Value * 100.0, 0, 100));
        }
        else if (line.StartsWith("progress=end", StringComparison.Ordinal))
        {
            onProgress(100);
        }
    }

    private static string CodecFor(string ext) => ext.ToLowerInvariant() switch
    {
        ".m4a" or ".mp4" or ".aac" => "aac",
        ".opus" or ".webm" => "libopus",
        _ => "libmp3lame"
    };

    /// <summary>A path that does not collide with a file already on disk.</summary>
    public static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path) ?? ".";
        var baseName = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; i < 1000; i++)
        {
            var candidate = Path.Combine(dir, $"{baseName} ({i}){ext}");
            if (!File.Exists(candidate)) return candidate;
        }
        return Path.Combine(dir, $"{baseName} ({Guid.NewGuid():n}){ext}");
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
