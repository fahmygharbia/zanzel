using System.Diagnostics;
using System.Text;

namespace Zanzel.Core.Services;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool Canceled)
{
    /// <summary>The last few lines of the tool's error output, which is what a person needs to see.</summary>
    public string ErrorTail(int lines = 6)
    {
        var all = (StdErr + "\n" + StdOut)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.StartsWith("ZANZEL_", StringComparison.Ordinal))
            .Where(l => !l.StartsWith("[download] ", StringComparison.Ordinal))
            .ToList();
        if (all.Count == 0) return "";
        return string.Join("\n", all.Skip(Math.Max(0, all.Count - lines)));
    }
}

/// <summary>
/// Runs a child process and streams its output line by line. Killing the process also
/// kills its children (yt-dlp spawns ffmpeg), which is what Cancel needs.
/// </summary>
public static class ProcessRunner
{
    /// <summary>Runs a program to completion, capturing its output, with cancellation that kills the whole process tree.</summary>
    public static async Task<ProcessResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory,
        Action<string>? onStdOutLine,
        Action<string>? onStdErrLine,
        CancellationToken ct,
        int captureLimit = 16000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = string.IsNullOrEmpty(workingDirectory) ? AppPaths.AppDir : workingDirectory
        };

        foreach (var arg in arguments) psi.ArgumentList.Add(arg);

        psi.Environment["PYTHONWARNINGS"] = "ignore";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var canceled = false;

        process.Start();

        var outTask = PumpAsync(process.StandardOutput, stdout, onStdOutLine, captureLimit);
        var errTask = PumpAsync(process.StandardError, stderr, onStdErrLine, captureLimit);

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
            KillTree(process);
            try { await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)); } catch { }
        }

        await Task.WhenAll(outTask, errTask);

        return new ProcessResult(canceled ? -1 : process.ExitCode, stdout.ToString(), stderr.ToString(), canceled);
    }

    private static async Task PumpAsync(StreamReader reader, StringBuilder sink, Action<string>? onLine, int limit)
    {
        try
        {
            while (true)
            {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null) break;
                lock (sink)
                {
                    if (sink.Length < limit) sink.AppendLine(line);
                }
                try { onLine?.Invoke(line); } catch { }
            }
        }
        catch
        {
            // Stream closes when the process is killed; that is expected on cancel.
        }
    }

    /// <summary>Kills a process and everything it started, so a canceled download leaves nothing running.</summary>
    public static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            try { process.Kill(); } catch { }
        }
    }
}
