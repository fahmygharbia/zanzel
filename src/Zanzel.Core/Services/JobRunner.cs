using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>
/// Runs one download: yt-dlp for the bytes, ffmpeg for compression, and a local
/// trim as the fallback when a site refuses a section download.
/// </summary>
public sealed class JobRunner
{
    private readonly ToolLocator _tools;
    private readonly SettingsStore _settings;
    private readonly YtDlpService _ytdlp;
    private readonly YtDlpArguments _arguments;
    private readonly FfmpegService _ffmpeg;
    private readonly DirectDownloader _direct;

    public JobRunner(ToolLocator tools, SettingsStore settings, YtDlpService ytdlp, YtDlpArguments arguments,
        FfmpegService ffmpeg, DirectDownloader direct)
    {
        _tools = tools;
        _settings = settings;
        _ytdlp = ytdlp;
        _arguments = arguments;
        _ffmpeg = ffmpeg;
        _direct = direct;
    }

    /// <summary>Runs a program to completion, capturing its output, with cancellation that kills the whole process tree.</summary>
    public async Task RunAsync(DownloadJob job, CancellationToken ct)
    {
        var settings = _settings.Current;

        job.Status = JobStatus.running;
        job.StartedAt = DateTimeOffset.Now;
        job.Stage = JobStage.download;
        job.Percent = 0;
        job.Error = null;
        job.ErrorCode = null;

        try
        {
            if (job.Kind != JobKind.file && !_tools.YtDlpReady)
                throw new ZanzelException(JobErrorCode.tool_missing, "yt-dlp was not found on this computer.");

            var folder = settings.FolderFor(job.Category);
            Directory.CreateDirectory(folder);

            var file = job.Kind == JobKind.file
                ? await DownloadFileAsync(job, folder, ct)
                : await DownloadAsync(job, settings, folder, ct);
            if (file is null)
            {
                MarkCanceled(job);
                return;
            }

            file = await TightenClipAsync(job, file, ct);

            if (job.Compress)
            {
                job.Stage = JobStage.compress;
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
            job.Stage = JobStage.done;
            job.Status = JobStatus.done;
            job.FinishedAt = DateTimeOffset.Now;

            if (settings.OpenFolderWhenDone)
                Shell.OpenFolder(Path.GetDirectoryName(file) ?? folder, file);
        }
        catch (OperationCanceledException)
        {
            MarkCanceled(job);
        }
        catch (ZanzelException ex)
        {
            job.Status = JobStatus.error;
            job.Error = Explain(ex);
            job.ErrorCode = ex.Code;
            if (!string.IsNullOrWhiteSpace(ex.Detail)) job.AddLog(ex.Detail!);
            StartupLog.Write($"job {job.Id} failed: {ex.Code}: {ex.Message} | {FirstLine(ex.Detail)}");
            job.Stage = JobStage.done;
            job.FinishedAt = DateTimeOffset.Now;
        }
        catch (Exception ex)
        {
            job.Status = JobStatus.error;
            job.Error = ex.Message;
            job.ErrorCode = JobErrorCode.download_failed;
            job.AddLog(ex.ToString());
            StartupLog.Write($"job {job.Id} failed with {ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}");
            job.Stage = JobStage.done;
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
        job.Stage = JobStage.merge;
        job.Percent = 0;

        try
        {
            // The file on disk already starts at the requested offset, so cut from zero.
            var localCut = new SegmentRange { Start = 0, End = wanted };
            var precise = await _ffmpeg.TrimAsync(file, localCut, precise: true, percent => job.Percent = percent, ct);
            // TrimAsync rewrites the file in place when the name is already right, so only
            // delete the old file when it really is a different file.
            if (!string.Equals(precise, file, StringComparison.OrdinalIgnoreCase)) TryDelete(file);
            job.Stage = JobStage.download;
            return precise;
        }
        catch
        {
            job.AddLog("could not tighten the clip; keeping the longer cut");
            job.Stage = JobStage.download;
            return file;
        }
    }

    /// <summary>A plain file: image, document, archive, installer.</summary>
    private async Task<string?> DownloadFileAsync(DownloadJob job, string folder, CancellationToken ct)
    {
        job.Stage = JobStage.download;

        var probe = await _direct.ProbeAsync(job.Url, ct);
        var info = probe ?? new DirectFileInfo(
            job.Url,
            FileNameSanitizer.Sanitize(string.IsNullOrWhiteSpace(job.Title) ? "download" : job.Title, 120),
            job.ContentType,
            null,
            job.Category);

        job.Category = info.Category != FileCategory.other ? info.Category : job.Category;
        if (string.IsNullOrWhiteSpace(job.Title)) job.Title = info.FileName;

        var path = await _direct.DownloadAsync(info, folder, (written, total) =>
        {
            job.DownloadedBytes = written;
            job.TotalBytes = total;
            job.Percent = total is > 0 ? Math.Clamp(written * 100.0 / total.Value, 0, 100) : null;
        }, message => job.AddLog(message), ct);

        if (ct.IsCancellationRequested) return null;

        job.AddLog($"saved {Path.GetFileName(path)}");
        return path;
    }

    /// <summary>Returns the downloaded file path, or null when the job was canceled.</summary>
    private async Task<string?> DownloadAsync(DownloadJob job, AppSettingsModel settings, string folder, CancellationToken ct)
    {
        var args = _arguments.BuildDownloadArgs(job, settings, folder);
        var result = await ProcessRunner.RunAsync(_tools.YtDlp!, args, folder,
            line => OnYtDlpLine(job, line), null, ct);

        if (result.Canceled || ct.IsCancellationRequested) return null;

        if (result.ExitCode != 0)
        {
            var (code, message) = YtDlpOutput.MapError(result.StdErr + "\n" + result.StdOut);

            // Some hosts refuse --download-sections. Download the whole item, then cut it
            // locally with ffmpeg. The user still gets the clip.
            if (job.Segment is { IsValid: true } && !job.SegmentFallbackDone)
            {
                job.SegmentFallbackDone = true;
                job.AddLog("section download refused; downloading the full item and cutting locally");
                var fullArgs = _arguments.BuildDownloadArgs(job, settings, folder, forceFullDownload: true);
                result = await ProcessRunner.RunAsync(_tools.YtDlp!, fullArgs, folder,
                    line => OnYtDlpLine(job, line), null, ct);

                if (result.Canceled || ct.IsCancellationRequested) return null;
                if (result.ExitCode != 0)
                {
                    var mapped = YtDlpOutput.MapError(result.StdErr + "\n" + result.StdOut);
                    throw new ZanzelException(mapped.Code, mapped.Message, result.ErrorTail());
                }

                var full = ResolveOutputFile(job, folder);
                if (full is null)
                    throw new ZanzelException(JobErrorCode.download_failed, "Finished but no file appeared.", result.ErrorTail());

                job.Stage = JobStage.merge;
                job.Percent = 0;
                var clip = await _ffmpeg.TrimAsync(full, job.Segment!, job.PreciseCut,
                    percent => job.Percent = percent, ct);

                TryDelete(full);
                return clip;
            }

            throw new ZanzelException(code, message, result.ErrorTail());
        }

        var path = ResolveOutputFile(job, folder);
        if (path is null)
            throw new ZanzelException(JobErrorCode.download_failed, "Finished but no file appeared.", result.ErrorTail());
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
                    .Where(f => !Path.GetFileName(f).StartsWith(".zanzel-", StringComparison.Ordinal))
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
        if (line.StartsWith(YtDlpArguments.FileMarker, StringComparison.Ordinal))
        {
            var path = line[YtDlpArguments.FileMarker.Length..].Trim();
            if (path.Length > 0) job.FilePath = path;
            return;
        }

        if (line.StartsWith("ZANZEL_PROG|", StringComparison.Ordinal))
        {
            ParseProgress(job, line);
            return;
        }

        if (line.StartsWith("[Merger]", StringComparison.Ordinal) || line.Contains("Merging formats", StringComparison.Ordinal))
        {
            job.Stage = JobStage.merge;
            job.Percent = null;
        }
        else if (line.StartsWith("[ExtractAudio]", StringComparison.Ordinal))
        {
            job.Stage = JobStage.extract;
            job.Percent = null;
        }
        else if (line.StartsWith("[FixupM3u8]", StringComparison.Ordinal) || line.StartsWith("[FixupM4a]", StringComparison.Ordinal))
        {
            job.Stage = JobStage.merge;
        }
        else if (line.StartsWith("ERROR:", StringComparison.Ordinal))
        {
            job.AddLog(line);
        }
    }

    /// <summary>ZANZEL_PROG|downloaded|estimate|total|speed|eta|fragment|fragments</summary>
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
        job.Stage = JobStage.done;
        job.Percent = null;
        job.SpeedBytes = null;
        job.EtaSeconds = null;
        job.FinishedAt = DateTimeOffset.Now;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    /// <summary>
    /// A job that says only "the download failed" tells nobody anything. When the tool left
    /// an error line behind, it goes into the message the window shows.
    /// </summary>
    private static string Explain(ZanzelException ex)
    {
        var line = FirstLine(ex.Detail);
        if (line is null) return ex.Message;
        if (ex.Message.Contains(line, StringComparison.OrdinalIgnoreCase)) return ex.Message;
        return ex.Message + " (" + line + ")";
    }

    /// <summary>The most useful line of a tool's error output, or null.</summary>
    private static string? FirstLine(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return null;
        var lines = detail.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();
        if (lines.Count == 0) return null;
        var error = lines.LastOrDefault(l => l.Contains("ERROR", StringComparison.OrdinalIgnoreCase));
        var chosen = error ?? lines[^1];
        return chosen.Length > 300 ? chosen[..300] : chosen;
    }
}
