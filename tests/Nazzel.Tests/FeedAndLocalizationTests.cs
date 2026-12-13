using Nazzel.Core.Localization;
using Nazzel.Core.Services;

namespace Nazzel.Tests;

public class FeedReaderTests
{
    private const string Rss = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0" xmlns:itunes="http://www.itunes.com/dtds/podcast-1.0.dtd">
          <channel>
            <title>My Show</title>
            <item>
              <title>Episode one &amp; friends</title>
              <guid>ep-1</guid>
              <itunes:duration>12:34</itunes:duration>
              <enclosure url="https://cdn.example.com/1.mp3" type="audio/mpeg" length="1234"/>
            </item>
            <item>
              <title><![CDATA[Episode two]]></title>
              <guid>ep-2</guid>
              <itunes:duration>01:02:03</itunes:duration>
              <enclosure url="https://cdn.example.com/2.mp3?x=1&amp;y=2" type="audio/mpeg"/>
            </item>
          </channel>
        </rss>
        """;

    [Fact]
    public void ReadsTitlesDurationsAndEnclosures()
    {
        var info = FeedReader.Parse(Rss, "https://example.com/feed.rss");
        Assert.Equal("playlist", info.Kind);
        Assert.Equal("feed", info.Source);
        Assert.Equal("My Show", info.Title);
        Assert.True(info.AudioOnly);
        Assert.Equal(2, info.Entries.Count);

        Assert.Equal("Episode one & friends", info.Entries[0].Title);
        Assert.Equal(754, info.Entries[0].DurationSeconds);
        Assert.Equal("https://cdn.example.com/1.mp3", info.Entries[0].Url);

        Assert.Equal("Episode two", info.Entries[1].Title);
        Assert.Equal(3723, info.Entries[1].DurationSeconds);
        Assert.Equal("https://cdn.example.com/2.mp3?x=1&y=2", info.Entries[1].Url);
        Assert.Equal(2, info.Entries[1].Index);
    }

    [Fact]
    public void ReadsAtomFeeds()
    {
        const string atom = """
            <?xml version="1.0" encoding="utf-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <title>Atom Show</title>
              <entry>
                <title>First</title>
                <id>tag:1</id>
                <link rel="enclosure" href="https://cdn.example.com/a.mp3" type="audio/mpeg"/>
              </entry>
            </feed>
            """;
        var info = FeedReader.Parse(atom, "https://example.com/atom.xml");
        Assert.Equal("Atom Show", info.Title);
        Assert.Single(info.Entries);
        Assert.Equal("https://cdn.example.com/a.m4a".Replace(".m4a", ".mp3"), info.Entries[0].Url);
    }

    [Fact]
    public void RecognisesFeedBodies()
    {
        Assert.True(FeedReader.LooksLikeFeed(Rss, "application/rss+xml", "https://x/y"));
        Assert.False(FeedReader.LooksLikeFeed("<!DOCTYPE html><html><body>hi</body></html>", "text/html", "https://x/y"));
        Assert.False(FeedReader.LooksLikeFeed("", null, "https://x/y"));
    }

    [Fact]
    public void EmptyFeedParsesToNothing()
    {
        var info = FeedReader.Parse("<rss><channel><title>Empty</title></channel></rss>", "https://x/y");
        Assert.Empty(info.Entries);
    }
}

public class LocalizationTests
{
    private static readonly string[] Languages = { "ar", "en", "es", "fr" };

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("fr")]
    public void EveryLanguageLoads(string code)
    {
        var strings = new Localizer().Get(code);
        Assert.True(strings.Count > 100);
        Assert.False(string.IsNullOrWhiteSpace(strings["app.name"]));
        Assert.False(string.IsNullOrWhiteSpace(strings["btn.download"]));
    }

    [Fact]
    public void AllLanguagesShareTheSameKeys()
    {
        var localizer = new Localizer();
        var baseline = localizer.Get("en").Keys.OrderBy(k => k).ToArray();
        foreach (var code in Languages.Where(c => c != "en"))
        {
            var keys = localizer.Get(code).Keys.OrderBy(k => k).ToArray();
            Assert.Equal(baseline, keys);
        }
    }

    [Fact]
    public void ArabicIsRightToLeft()
    {
        var strings = new Localizer().Get("ar");
        Assert.Equal("rtl", strings["__meta.dir"]);
    }

    [Theory]
    [InlineData("ar-EG", "ar")]
    [InlineData("fr_FR", "fr")]
    [InlineData("es", "es")]
    [InlineData("", "en")]
    [InlineData("klingon", "en")]
    public void NormalisesLanguageTags(string input, string expected)
    {
        Assert.Equal(expected, Localizer.Normalize(input));
    }

    [Fact]
    public void AvailableListsTheFourLanguages()
    {
        var codes = new Localizer().Available().Select(l => l.Code).ToList();
        Assert.Contains("ar", codes);
        Assert.Contains("en", codes);
        Assert.Contains("es", codes);
        Assert.Contains("fr", codes);
    }
}

public class MediaParsingTests
{
    [Fact]
    public void ReadsFormatsAndPicksTheBestPerHeight()
    {
        const string json = """
            {
              "id": "abc",
              "title": "A video",
              "duration": 90,
              "uploader": "Someone",
              "formats": [
                {"format_id": "137", "ext": "mp4", "vcodec": "avc1", "acodec": "none", "height": 1080, "tbr": 4000, "filesize": 1000},
                {"format_id": "137b", "ext": "mp4", "vcodec": "avc1", "acodec": "none", "height": 1080, "tbr": 2000},
                {"format_id": "136", "ext": "mp4", "vcodec": "avc1", "acodec": "none", "height": 720, "tbr": 2000},
                {"format_id": "140", "ext": "m4a", "vcodec": "none", "acodec": "mp4a", "abr": 128},
                {"format_id": "251", "ext": "webm", "vcodec": "none", "acodec": "opus", "abr": 160}
              ]
            }
            """;
        var info = YtDlpService.ParseJson(json, "https://example.com/v");
        Assert.Equal("video", info.Kind);
        Assert.Equal("A video", info.Title);
        Assert.Equal(90, info.DurationSeconds);
        Assert.Equal(2, info.Formats.Count);
        Assert.Equal(1080, info.Formats[0].Height);
        Assert.Equal("137", info.Formats[0].FormatId);
        Assert.Equal(2, info.AudioFormats.Count);
        Assert.Equal(160, info.AudioFormats[0].BitrateKbps);
    }

    [Fact]
    public void ReadsPlaylists()
    {
        const string json = """
            {
              "_type": "playlist",
              "title": "A playlist",
              "playlist_count": 2,
              "entries": [
                {"id": "one", "title": "One", "duration": 10, "url": "https://example.com/1"},
                {"id": "two", "title": "Two", "duration": 20, "url": "https://example.com/2"}
              ]
            }
            """;
        var info = YtDlpService.ParseJson(json, "https://example.com/list");
        Assert.Equal("playlist", info.Kind);
        Assert.Equal(2, info.Entries.Count);
        Assert.Equal(2, info.EntryCount);
        Assert.Equal("https://example.com/2", info.Entries[1].Url);
        Assert.Equal(2, info.Entries[1].Index);
    }

    [Fact]
    public void RelativeEntryUrlsBecomeEmptySoTheParentIsUsed()
    {
        const string json = """
            {"_type":"playlist","title":"L","entries":[{"id":"xyz","title":"X","url":"xyz"}]}
            """;
        var info = YtDlpService.ParseJson(json, "https://example.com/list");
        Assert.Equal("", info.Entries[0].Url);
    }
}
