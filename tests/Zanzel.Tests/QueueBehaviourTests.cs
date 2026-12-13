using Zanzel.Core.Models;
using Zanzel.Core.Services;

namespace Zanzel.Tests;

public class QueueBehaviourTests
{
    [Fact]
    public void InterruptedJobsComeBackAsPausedNotFailed()
    {
        var jobs = new List<DownloadJob>
        {
            new() { Status = JobStatus.running, Stage = JobStage.download },
            new() { Status = JobStatus.queued },
            new() { Status = JobStatus.done }
        };

        JobStore.MarkInterrupted(jobs);

        Assert.Equal(JobStatus.paused, jobs[0].Status);
        Assert.Equal(JobStage.paused, jobs[0].Stage);
        Assert.Null(jobs[0].Error);
        Assert.Equal(JobStatus.paused, jobs[1].Status);
        Assert.Equal(JobStatus.done, jobs[2].Status);
    }

    [Fact]
    public void PausedIsNotFinishedWork()
    {
        var job = new DownloadJob { Status = JobStatus.paused };
        Assert.False(job.IsActive);
        Assert.NotEqual(JobStatus.done, job.Status);
    }

    [Fact]
    public void StatusAndKindTravelAsLowercaseStrings()
    {
        var job = new DownloadJob { Kind = JobKind.audio, Status = JobStatus.done };
        var json = System.Text.Json.JsonSerializer.Serialize(job, ZanzelJsonContext.Default.DownloadJob);
        Assert.Contains("\"kind\":\"audio\"", json);
        Assert.Contains("\"status\":\"done\"", json);
    }

    [Fact]
    public void ConcurrencyIsCappedAtTen()
    {
        var settings = new AppSettingsModel { Concurrency = 25 };
        settings.Normalize();
        Assert.Equal(10, settings.Concurrency);

        settings.Concurrency = 0;
        settings.Normalize();
        Assert.Equal(1, settings.Concurrency);
    }

    [Fact]
    public void DownloadsResumeInsteadOfRestarting()
    {
        var store = new SettingsStore();
        var service = new YtDlpService(new ToolLocator(store), store, new FeedReader(), new InspectCache(), new DirectDownloader());
        var args = service.BuildDownloadArgs(new DownloadJob { Url = "https://example.com/v" }, new AppSettingsModel(), "/tmp");

        Assert.Contains("--continue", args);
        Assert.Contains("--part", args);
        // --no-part would throw the partial file away and force a restart.
        Assert.DoesNotContain("--no-part", args);
    }
}
