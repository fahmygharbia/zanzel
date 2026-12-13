using Zanzel.Core.Models;
using Zanzel.Core.Services;

namespace Zanzel.Tests;

public class SettingsFeatureTests
{
    private static List<string> ArgsFor(AppSettingsModel settings, DownloadJob job)
    {
        var store = new SettingsStore();
        var service = new YtDlpService(new ToolLocator(store), store, new FeedReader(), new InspectCache(), new DirectDownloader());
        return service.BuildDownloadArgs(job, settings, "/tmp");
    }

    [Fact]
    public void SpeedLimitIsPassedToYtDlp()
    {
        var args = ArgsFor(new AppSettingsModel { SpeedLimitKbps = 500 }, new DownloadJob { Url = "https://e.com/v" });
        Assert.Contains("--limit-rate", args);
        Assert.Equal("500K", args[args.IndexOf("--limit-rate") + 1]);
    }

    [Fact]
    public void NoSpeedLimitMeansNoArgument()
    {
        var args = ArgsFor(new AppSettingsModel { SpeedLimitKbps = 0 }, new DownloadJob { Url = "https://e.com/v" });
        Assert.DoesNotContain("--limit-rate", args);
    }

    [Fact]
    public void SubtitlesAreRequestedAndEmbedded()
    {
        var args = ArgsFor(new AppSettingsModel { SubtitleLanguage = "ar,en", EmbedSubtitles = true },
            new DownloadJob { Url = "https://e.com/v" });
        Assert.Contains("--write-subs", args);
        Assert.Equal("ar,en", args[args.IndexOf("--sub-langs") + 1]);
        Assert.Contains("--embed-subs", args);
    }

    [Fact]
    public void SubtitlesCanBeKeptAsFiles()
    {
        var args = ArgsFor(new AppSettingsModel { SubtitleLanguage = "ar", EmbedSubtitles = false },
            new DownloadJob { Url = "https://e.com/v" });
        Assert.Contains("--write-subs", args);
        Assert.DoesNotContain("--embed-subs", args);
    }

    [Fact]
    public void NoSubtitleLanguageMeansNoSubtitleArguments()
    {
        var args = ArgsFor(new AppSettingsModel { SubtitleLanguage = "" }, new DownloadJob { Url = "https://e.com/v" });
        Assert.DoesNotContain("--write-subs", args);
        Assert.DoesNotContain("--sub-langs", args);
    }

    [Fact]
    public void FolderOrganisationPutsEachSiteInItsOwnFolder()
    {
        var organized = ArgsFor(new AppSettingsModel { OrganizeFolders = true }, new DownloadJob { Url = "https://e.com/v" });
        var template = organized[organized.IndexOf("--output") + 1];
        Assert.Contains("%(extractor_key)s/", template);

        var flat = ArgsFor(new AppSettingsModel { OrganizeFolders = false }, new DownloadJob { Url = "https://e.com/v" });
        Assert.DoesNotContain("%(extractor_key)s/", flat[flat.IndexOf("--output") + 1]);
    }

    [Fact]
    public void PlaylistDownloadsUseThePlaylistFolder()
    {
        var args = ArgsFor(new AppSettingsModel { OrganizeFolders = true },
            new DownloadJob { Url = "https://e.com/p", PlaylistIndex = 3, PlaylistTitle = "My list" });
        var template = args[args.IndexOf("--output") + 1];
        Assert.Contains("%(playlist_title).60B/", template);
        Assert.Contains("%(playlist_index)03d", template);
    }

    [Theory]
    [InlineData("ar,en", "ar,en")]
    [InlineData("AR", "ar")]
    [InlineData("ar; rm -rf /", "arrm-rf")]
    [InlineData("", "")]
    public void SubtitleLanguageIsCleanedUp(string input, string expected)
    {
        var settings = new AppSettingsModel { SubtitleLanguage = input };
        settings.Normalize();
        Assert.Equal(expected, settings.SubtitleLanguage);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(750, 750)]
    [InlineData(9_000_000, 1_000_000)]
    public void SpeedLimitIsClamped(int input, int expected)
    {
        var settings = new AppSettingsModel { SpeedLimitKbps = input };
        settings.Normalize();
        Assert.Equal(expected, settings.SpeedLimitKbps);
    }

    [Fact]
    public void StartTimeTravelsToTheJob()
    {
        var when = DateTimeOffset.Now.AddHours(2);
        var job = Assert.Single(new JobService().Create(new CreateJobsRequest
        {
            Url = "https://e.com/v",
            StartAt = when
        }));
        Assert.Equal(when, job.StartAt);
    }

    [Fact]
    public void SettingsRoundTripThroughTheApiDto()
    {
        var model = new AppSettingsModel
        {
            SpeedLimitKbps = 800,
            SubtitleLanguage = "ar",
            EmbedSubtitles = false,
            OrganizeFolders = false,
            WatchClipboard = true,
            NotifyOnFinish = false
        };

        var dto = model.ToDto();
        var copy = new AppSettingsModel();
        copy.ApplyDto(dto);

        Assert.Equal(800, copy.SpeedLimitKbps);
        Assert.Equal("ar", copy.SubtitleLanguage);
        Assert.False(copy.EmbedSubtitles);
        Assert.False(copy.OrganizeFolders);
        Assert.True(copy.WatchClipboard);
        Assert.False(copy.NotifyOnFinish);
    }
}
