using Nazzel.Core.Models;

namespace Nazzel.Core.Services;

/// <summary>Keeps the job list on disk so a restart does not lose history.</summary>
public sealed class JobStore
{
    private readonly object _gate = new();

    public List<DownloadJob> Load()
    {
        try
        {
            if (!File.Exists(AppPaths.JobsFile)) return new List<DownloadJob>();
            var json = File.ReadAllText(AppPaths.JobsFile);
            var jobs = Json.Deserialize<List<DownloadJob>>(json) ?? new List<DownloadJob>();

            // Anything that was running when the app stopped can never finish by itself.
            foreach (var job in jobs.Where(j => j.Status is JobStatus.Running or JobStatus.Queued))
            {
                job.Status = JobStatus.Error;
                job.ErrorCode = "interrupted";
                job.Error = "The app stopped before this download finished.";
                job.FinishedAt = DateTimeOffset.Now;
            }
            return jobs;
        }
        catch
        {
            return new List<DownloadJob>();
        }
    }

    public void Save(IEnumerable<DownloadJob> jobs)
    {
        lock (_gate)
        {
            try
            {
                AppPaths.EnsureDataDir();
                var list = jobs.ToList();
                var tmp = AppPaths.JobsFile + ".tmp";
                File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(list, Json.Options));
                File.Move(tmp, AppPaths.JobsFile, overwrite: true);
            }
            catch
            {
                // Losing the history file must never stop a download.
            }
        }
    }
}
