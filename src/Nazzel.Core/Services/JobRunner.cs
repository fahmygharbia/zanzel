using Nazzel.Core.Models;

namespace Nazzel.Core.Services;

/// <summary>
/// Runs one download: yt-dlp for the bytes, ffmpeg for compression, and a local
/// trim as the fallback when a site refuses a section download.
/// </summary>
public sealed class JobRunner
{
    private readonly ToolLocator _tools;
    private readonly SettingsStore _settings;
    private readonly YtDlpService _ytdlp;
    private readonly FfmpegService _ffmpeg;

    public JobRunner(ToolLocator tools, SettingsStore settings, YtDlpService ytdlp, FfmpegService ffmpeg)
    {
        _tools = tools;
        _settings = settings;
        _ytdlp = ytdlp;
        _ffmpeg = ffmpeg;
    }

    public async Task RunAsync(DownloadJob job, CancellationToken ct)
    {
        var settings = _settings.Current;

        job.Status = JobStatus.running;
        job.StartedAt = DateTimeOffset.Now;
        job.Stage = "download";
        job.Percent = 0;
        job.Error = null;
        job.ErrorCode = null;

        try
        {
            if (!_tools.YtDlpReady)
                throw new NazzelException("tool_missing", "yt-dlp was not found on this computer.");

            Directory.CreateDirectory(settings.DownloadFolder);

            var file = await DownloadAsync(job, settings, ct);
            if (file is null)
            {
                MarkCanceled(job);
                return;
            }

            file = await TightenClipAsync(job, file, ct);

            if (job.Compress)
            {
                job.Stage = "compress";
                job.Percent = 0;
                job.DownloadedBytes = null;
                job.TotalBytes = null;
                job.SpeedBytes = null;
                job.EtaSeconds = null;

                file = await _ffmpeg.CompressAsync(file, job, settings,
                    percent => job.Percent = percent,
                    message => job.AddLog(message),
                    ct);
            }

            job.FilePath = file;
            job.FileSize = new FileInfo(file).Length;
            job.Percent = 100;
            job.Stage = "done";
            job.Status = JobStatus.done;
            job.FinishedAt = DateTimeOffset.Now;

            if (settings.OpenFolderWhenDone)
                Shell.OpenFolder(Path.GetDirectoryName(file) ?? settings.DownloadFolder, file);
        }
        catch (OperationCanceledException)
        {
            MarkCanceled(job);
        }
        catch (NazzelException ex)
        {
            job.Status = JobStatus.error;
            job.Error = ex.Message;
            job.ErrorCode = ex.Code;
            if (!string.IsNullOrWhiteSpace(ex.Detail)) job.AddLog(ex.Detail!);
            job.Stage = "done";
            job.FinishedAt = DateTimeOffset.Now;
        }
        catch (Exception ex)
        {
            job.Status = JobStatus.error;
            job.Error = ex.Message;
            job.ErrorCode = "download_failed";
            job.AddLog(ex.ToString());
            job.Stage = "done";
            job.FinishedAt = DateTimeOffset.Now;
        }
    }

    /// <summary>
    /// HLS sources can only cut on segment boundaries, so a requested 20 second clip can
    /// arrive 30 seconds long. When that happens the clip is cut again locally, exactly.
    /// </summary>
    private async Task<string> TightenClipAsync(DownloadJob job, string file, CancellationToken ct)
    {
        if (job.Segment is not { IsValid: true } segment) return file;
        if (!_tools.FfmpegReady) return file;

        var wanted = segment.End - segment.Start;
        var probe = await _ffmpeg.ProbeAsync(file, ct);
        if (probe?.DurationSeconds is not double actual) return file;
        if (actual <= wanted + 2.0) return file;

        job.AddLog($"clip arrived {actual:0.0}s long; cutting it again to {wanted:0}s");
        job.Stage = "merge";
        job.Percent = 0;

        try
        {
            // The file on disk already starts at the requested offset, so cut from zero.
            var localCut = new SegmentRange { Start = 0, End = wanted };
            var precise = await _ffmpeg.TrimAsync(file, localCut, precise: true, percent => job.Percent = percent, ct);
            // TrimAsync rewrites the file in place when the name is already right, so only
            // delete the old file when it really is a different file.
            if (!string.Equals(precise, file, StringComparison.OrdinalIgnoreCase)) TryDelete(file);
            job.Stage = "download";
            return precise;
        }
        catch
        {
            job.AddLog("could not tighten the clip; keeping the longer cut");
            job.Stage = "download";
            return file;
        }
    }

    /// <summary>Returns the downloaded file path, or null when the job was canceled.</summary>
    private async Task<string?> DownloadAsync(DownloadJob job, AppSettingsModel settings, CancellationToken ct)
    {
        var args = _ytdlp.BuildDownloadArgs(job, settings, settings.DownloadFolder);
        var result = await ProcessRunner.RunAsync(_tools.YtDlp!, args, settings.DownloadFolder,
            line => OnYtDlpLine(job, line), null, ct);

        if (result.Canceled || ct.IsCancellationRequested) return null;

        if (result.ExitCode != 0)
        {
            var (code, message) = YtDlpService.MapError(result.StdErr + "\n" + result.StdOut);

            // Some hosts refuse --download-sections. Download the whole item, then cut it
            // locally with ffmpeg. The user still gets the clip.
            if (job.Segment is { IsValid: true } && !job.SegmentFallbackDone)
            {
                job.SegmentFallbackDone = true;
                job.AddLog("section download refused; downloading the full item and cutting locally");
                var fullArgs = _ytdlp.BuildDownloadArgs(job, settings, settings.DownloadFolder, forceFullDownload: true);
                result = await ProcessRunner.RunAsync(_tools.YtDlp!, fullArgs, settings.DownloadFolder,
                    line => OnYtDlpLine(job, line), null, ct);

                if (result.Canceled || ct.IsCancellationRequested) return null;
                if (result.ExitCode != 0)
                {
                    var mapped = YtDlpService.MapError(result.StdErr + "\n" + result.StdOut);
                    throw new NazzelException(mapped.Code, mapped.Message, result.ErrorTail());
                }

                var full = ResolveOutputFile(job, settings.DownloadFolder);
                if (full is null)
                    throw new NazzelException("download_failed", "Finished but no file appeared.", result.ErrorTail());

                job.Stage = "merge";
                job.Percent = 0;
                var clip = await _ffmpeg.TrimAsync(full, job.Segment!, job.PreciseCut,
                    percent => job.Percent = percent, ct);

                TryDelete(full);
                return clip;
            }

            throw new NazzelException(code, message, result.ErrorTail());
        }

        var path = ResolveOutputFile(job, settings.DownloadFolder);
        if (path is null)
            throw new NazzelException("download_failed", "Finished but no file appeared.", result.ErrorTail());
        return path;
    }

    private static string? ResolveOutputFile(DownloadJob job, string folder)
    {
        if (!string.IsNullOrWhiteSpace(job.FilePath) && File.Exists(job.FilePath)) return job.FilePath;
        if (string.IsNullOrWhiteSpace(job.FilePath)) return null;

        // yt-dlp printed a path but the file was renamed (audio extraction changes the extension).
        var stem = Path.GetFileNameWithoutExtension(job.FilePath);
        var dir = Path.GetDirectoryName(job.FilePath) ?? folder;
        try
        {
            if (Directory.Exists(dir))
            {
                var match = Directory.GetFiles(dir, stem + ".*")
                    .Where(f => !Path.GetFileName(f).StartsWith(".nazzel-", StringComparison.Ordinal))
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (match is not null) return match;
            }
        }
        catch { }
        return File.Exists(job.FilePath) ? job.FilePath : null;
    }

    private static void OnYtDlpLine(DownloadJob job, string line)
    {
        if (line.StartsWith(YtDlpService.FileMarker, StringComparison.Ordinal))
        {
            var path = line[YtDlpService.FileMarker.Length..].Trim();
            if (path.Length > 0) job.FilePath = path;
            return;
        }

        if (line.StartsWith("NAZZEL_PROG|", StringComparison.Ordinal))
        {
            ParseProgress(job, line);
            return;
        }

        if (line.StartsWith("[Merger]", StringComparison.Ordinal) || line.Contains("Merging formats", StringComparison.Ordinal))
        {
            job.Stage = "merge";
            job.Percent = null;
        }
        else if (line.StartsWith("[ExtractAudio]", StringComparison.Ordinal))
        {
            job.Stage = "extract";
            job.Percent = null;
        }
        else if (line.StartsWith("[FixupM3u8]", StringComparison.Ordinal) || line.StartsWith("[FixupM4a]", StringComparison.Ordinal))
        {
            job.Stage = "merge";
        }
        else if (line.StartsWith("ERROR:", StringComparison.Ordinal))
        {
            job.AddLog(line);
        }
    }

    /// <summary>NAZZEL_PROG|downloaded|estimate|total|speed|eta|fragment|fragments</summary>
    public static void ParseProgress(DownloadJob job, string line)
    {
        var parts = line.Split('|');
        if (parts.Length < 8) return;

        var downloaded = ParseLong(parts[1]);
        var estimate = ParseLong(parts[2]);
        var total = ParseLong(parts[3]);
        var speed = ParseDouble(parts[4]);
        var eta = ParseDouble(parts[5]);
        var fragment = ParseLong(parts[6]);
        var fragments = ParseLong(parts[7]);

        job.DownloadedBytes = downloaded;
        job.TotalBytes = total ?? estimate;
        job.SpeedBytes = speed;
        job.EtaSeconds = eta;

        if (job.TotalBytes is > 0 && downloaded is > 0)
            job.Percent = Math.Clamp(downloaded.Value * 100.0 / job.TotalBytes.Value, 0, 100);
        else if (fragments is > 0 && fragment is > 0)
            job.Percent = Math.Clamp(fragment.Value * 100.0 / fragments.Value, 0, 100);
        else
            job.Percent = null;
    }

    private static long? ParseLong(string raw)
        => long.TryParse(raw, out var value) && value >= 0 ? value : null;

    private static double? ParseDouble(string raw)
        => double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value) && value >= 0 ? value : null;

    private static void MarkCanceled(DownloadJob job)
    {
        job.Status = JobStatus.canceled;
        job.Stage = "done";
        job.Percent = null;
        job.SpeedBytes = null;
        job.EtaSeconds = null;
        job.FinishedAt = DateTimeOffset.Now;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
