using Zanzel.Core.Models;
using Zanzel.Core.Services;

namespace Zanzel.Tests;

public class JobRunnerProgressTests
{
    [Fact]
    public void ReadsPercentFromBytes()
    {
        var job = new DownloadJob();
        JobRunner.ParseProgress(job, "ZANZEL_PROG|500|NA|1000|1234.5|30|NA|NA");
        Assert.Equal(50, job.Percent!.Value, 3);
        Assert.Equal(1000, job.TotalBytes);
        Assert.Equal(500, job.DownloadedBytes);
        Assert.Equal(30, job.EtaSeconds);
    }

    [Fact]
    public void UsesFragmentCountWhenBytesAreUnknown()
    {
        var job = new DownloadJob();
        JobRunner.ParseProgress(job, "ZANZEL_PROG|NA|NA|NA|NA|NA|3|12");
        Assert.Equal(25, job.Percent!.Value, 3);
    }

    [Fact]
    public void LeavesPercentEmptyWhenNothingIsKnown()
    {
        var job = new DownloadJob();
        JobRunner.ParseProgress(job, "ZANZEL_PROG|100|NA|NA|NA|NA|NA|NA");
        Assert.Null(job.Percent);
        Assert.Equal(100, job.DownloadedBytes);
    }

    [Fact]
    public void IgnoresMalformedLines()
    {
        var job = new DownloadJob();
        JobRunner.ParseProgress(job, "ZANZEL_PROG|1|2");
        Assert.Null(job.Percent);
    }
}

public class YtDlpArgumentTests
{
    private static YtDlpService BuildService(out ToolLocator tools)
    {
        var settings = new SettingsStore();
        tools = new ToolLocator(settings);
        return new YtDlpService(tools, settings, new FeedReader(), new InspectCache(), new DirectDownloader());
    }

    [Fact]
    public void SingleVideoNeverPullsTheWholePlaylist()
    {
        var service = BuildService(out _);
        var args = service.BuildDownloadArgs(new DownloadJob { Url = "https://example.com/v" }, new AppSettingsModel(), "/tmp");
        Assert.Contains("--no-playlist", args);
        Assert.DoesNotContain("--playlist-items", args);
    }

    [Fact]
    public void PlaylistIndexUsesPlaylistItems()
    {
        var service = BuildService(out _);
        var job = new DownloadJob { Url = "https://example.com/playlist", PlaylistIndex = 7 };
        var args = service.BuildDownloadArgs(job, new AppSettingsModel(), "/tmp");
        Assert.Contains("--playlist-items", args);
        Assert.Equal("7", args[args.IndexOf("--playlist-items") + 1]);
        Assert.DoesNotContain("--no-playlist", args);
    }

    [Fact]
    public void SegmentBecomesADownloadSection()
    {
        var service = BuildService(out _);
        var job = new DownloadJob { Url = "https://example.com/v", Segment = new SegmentRange { Start = 60, End = 95 } };
        var args = service.BuildDownloadArgs(job, new AppSettingsModel(), "/tmp");
        var index = args.IndexOf("--download-sections");
        Assert.True(index >= 0);
        Assert.Equal("*00:01:00-00:01:35", args[index + 1]);
        Assert.DoesNotContain("--force-keyframes-at-cuts", args);
    }

    [Fact]
    public void PreciseCutAsksForForceKeyframes()
    {
        var service = BuildService(out _);
        var job = new DownloadJob
        {
            Url = "https://example.com/v",
            Segment = new SegmentRange { Start = 5, End = 10 },
            PreciseCut = true
        };
        var args = service.BuildDownloadArgs(job, new AppSettingsModel(), "/tmp");
        Assert.Contains("--force-keyframes-at-cuts", args);
    }

    [Fact]
    public void AudioJobExtractsAudio()
    {
        var service = BuildService(out _);
        var job = new DownloadJob { Url = "https://example.com/v", Kind = JobKind.audio, AudioFormat = AudioFormat.m4a };
        var args = service.BuildDownloadArgs(job, new AppSettingsModel(), "/tmp");
        Assert.Contains("--extract-audio", args);
        Assert.Equal("m4a", args[args.IndexOf("--audio-format") + 1]);
        Assert.DoesNotContain("--merge-output-format", args);
    }

    [Fact]
    public void QualityBecomesAHeightCap()
    {
        var service = BuildService(out _);
        var job = new DownloadJob { Url = "https://example.com/v", MaxHeight = 720 };
        var args = service.BuildDownloadArgs(job, new AppSettingsModel(), "/tmp");
        var selector = args[args.IndexOf("--format") + 1];
        Assert.Contains("height<=720", selector);
    }

    [Fact]
    public void OutputTemplateStaysShortAndMarksClips()
    {
        var service = BuildService(out _);
        var clip = new DownloadJob { Url = "https://example.com/v", Segment = new SegmentRange { Start = 1, End = 2 } };
        var args = service.BuildDownloadArgs(clip, new AppSettingsModel(), "/tmp");
        var template = args[args.IndexOf("--output") + 1];
        Assert.Contains("[clip ", template);
        Assert.Contains("%(ext)s", template);
        Assert.Contains("00-00-01", template);
    }

    [Fact]
    public void CookiesAndProxyArePassedThrough()
    {
        var service = BuildService(out _);
        var settings = new AppSettingsModel { CookiesFromBrowser = "chrome", Proxy = "socks5://127.0.0.1:1080" };
        var args = service.BuildDownloadArgs(new DownloadJob { Url = "https://example.com/v" }, settings, "/tmp");
        Assert.Contains("--cookies-from-browser", args);
        Assert.Contains("chrome", args);
        Assert.Contains("--proxy", args);
        Assert.Contains("socks5://127.0.0.1:1080", args);
    }

    [Theory]
    [InlineData(0, "00:00:00")]
    [InlineData(65, "00:01:05")]
    [InlineData(3725, "01:02:05")]
    public void FormatsSectionTimes(double seconds, string expected)
    {
        Assert.Equal(expected, YtDlpService.Hms(seconds));
    }
}

public class ErrorMappingTests
{
    [Theory]
    [InlineData("ERROR: [youtube] x: Sign in to confirm you're not a bot", "bot_check")]
    [InlineData("ERROR: Unsupported URL: https://example.com", "unsupported_url")]
    [InlineData("ERROR: [youtube] x: Private video", "private")]
    [InlineData("ERROR: [vimeo] x: Video unavailable", "unavailable")]
    [InlineData("ERROR: unable to download: HTTP Error 403: Forbidden", "forbidden")]
    [InlineData("ERROR: unable to download: HTTP Error 404: Not Found", "not_found")]
    [InlineData("ERROR: Postprocessing: ffmpeg not found", "ffmpeg_missing")]
    [InlineData("ERROR: The read operation timed out", "network")]
    [InlineData("ERROR: Requested format is not available", "format_unavailable")]
    [InlineData("ERROR: something nobody has seen before", "download_failed")]
    public void MapsYtDlpErrorsToCodes(string output, string expected)
    {
        var (code, message) = YtDlpService.MapError(output);
        Assert.Equal(expected, code.ToString());
        Assert.False(string.IsNullOrWhiteSpace(message));
    }
}

public class JobServiceTests
{
    [Fact]
    public void SingleRequestCreatesOneJob()
    {
        var jobs = new JobService().Create(new CreateJobsRequest { Url = "https://example.com/v", Kind = "video" });
        Assert.Single(jobs);
        Assert.Equal(JobKind.video, jobs[0].Kind);
    }

    [Fact]
    public void SelectedEntriesCreateOneJobEach()
    {
        var request = new CreateJobsRequest
        {
            Url = "https://example.com/playlist",
            Kind = "audio",
            PlaylistTitle = "Podcast",
            Entries = new List<PlaylistEntry>
            {
                new() { Index = 2, Title = "Two", Url = "https://example.com/2.mp3" },
                new() { Index = 5, Title = "Five", Url = "https://example.com/5.mp3" }
            }
        };
        var jobs = new JobService().Create(request);
        Assert.Equal(2, jobs.Count);
        Assert.All(jobs, job => Assert.Equal(JobKind.audio, job.Kind));
        Assert.Equal(new[] { "https://example.com/2.mp3", "https://example.com/5.mp3" }, jobs.Select(j => j.Url));
    }

    [Fact]
    public void EntryWithoutUrlFallsBackToPlaylistItems()
    {
        var request = new CreateJobsRequest
        {
            Url = "https://example.com/playlist",
            Entries = new List<PlaylistEntry> { new() { Index = 4, Title = "Four", Url = "" } }
        };
        var job = Assert.Single(new JobService().Create(request));
        Assert.Equal(4, job.PlaylistIndex);
        Assert.Equal("https://example.com/playlist", job.Url);
    }

    [Fact]
    public void RejectsTooManyItems()
    {
        var request = new CreateJobsRequest
        {
            Url = "https://example.com/playlist",
            Entries = Enumerable.Range(1, 501)
                .Select(i => new PlaylistEntry { Index = i, Url = $"https://example.com/{i}" })
                .ToList()
        };
        var error = Assert.Throws<ZanzelException>(() => new JobService().Create(request));
        Assert.Equal(JobErrorCode.too_many_items, error.Code);
    }

    [Fact]
    public void RejectsAnEmptySegment()
    {
        var request = new CreateJobsRequest
        {
            Url = "https://example.com/v",
            Segment = new SegmentRange { Start = 30, End = 10 }
        };
        var error = Assert.Throws<ZanzelException>(() => new JobService().Create(request));
        Assert.Equal(JobErrorCode.bad_segment, error.Code);
    }

    [Fact]
    public void RejectsAnEmptyUrl()
    {
        var error = Assert.Throws<ZanzelException>(() => new JobService().Create(new CreateJobsRequest()));
        Assert.Equal(JobErrorCode.bad_url, error.Code);
    }
}
