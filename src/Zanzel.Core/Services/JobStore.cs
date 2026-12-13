using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>Keeps the job list on disk so a restart does not lose history.</summary>
public sealed class JobStore
{
    private readonly object _gate = new();

    /// <summary>Reads the saved queue from disk, tolerating a file from an older version.</summary>
    public List<DownloadJob> Load()
    {
        try
        {
            if (!File.Exists(AppPaths.JobsFile)) return new List<DownloadJob>();
            var json = File.ReadAllText(AppPaths.JobsFile);
            var jobs = System.Text.Json.JsonSerializer.Deserialize(json, ZanzelJsonContext.Default.ListDownloadJob)
                       ?? new List<DownloadJob>();

            MarkInterrupted(jobs);
            return jobs;
        }
        catch
        {
            return new List<DownloadJob>();
        }
    }

    /// <summary>
    /// A job that was running or waiting when the app stopped is set back to paused, not
    /// failed: the partial file is still on disk, so one click resumes it.
    /// </summary>
    public static void MarkInterrupted(IEnumerable<DownloadJob> jobs)
    {
        foreach (var job in jobs.Where(j => j.Status is JobStatus.running or JobStatus.queued))
        {
            job.Status = JobStatus.paused;
            job.Stage = JobStage.paused;
            job.SpeedBytes = null;
            job.EtaSeconds = null;
            job.Error = null;
            job.ErrorCode = null;
            job.FinishedAt = null;
        }
    }

    /// <summary>Writes the queue to disk so a restart does not lose it.</summary>
    public void Save(IEnumerable<DownloadJob> jobs)
    {
        lock (_gate)
        {
            try
            {
                AppPaths.EnsureDataDir();
                var list = jobs.ToList();
                var tmp = AppPaths.JobsFile + ".tmp";
                File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(list, ZanzelJsonContext.Default.ListDownloadJob));
                File.Move(tmp, AppPaths.JobsFile, overwrite: true);
            }
            catch
            {
                // Losing the history file must never stop a download.
            }
        }
    }
}
