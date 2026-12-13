using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>
/// Reads podcast and RSS/Atom feeds directly. yt-dlp does not handle feeds, and a
/// podcast playlist is exactly a feed of audio files, so this is the path that makes
/// "download chosen episodes from a podcast playlist" work.
/// </summary>
public sealed class FeedReader
{
    private const int SniffBytes = 16 * 1024;
    private const int MaxFeedBytes = 24 * 1024 * 1024;
    private const int MaxEntries = 300;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            AllowAutoRedirect = true
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Zanzel/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/rss+xml, application/xml, text/xml, */*");
        return client;
    }

    /// <summary>Returns feed metadata when the URL serves an RSS/Atom feed, otherwise null.</summary>
    public async Task<MediaInfo?> TryReadAsync(string url, CancellationToken ct)
    {
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return null;

        string? head = null;
        string? contentType = null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, SniffBytes - 1);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return null;
            contentType = response.Content.Headers.ContentType?.MediaType;
            head = await ReadCappedAsync(response, SniffBytes, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Not reachable as a feed: let yt-dlp produce the real error message.
            return null;
        }

        if (!LooksLikeFeed(head, contentType, url)) return null;

        var body = head ?? "";
        // A 206 partial response gave us only the head; fetch the whole feed.
        if (body.Length >= SniffBytes - 1 || !body.TrimEnd().EndsWith("</rss>", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var full = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
                if (full.IsSuccessStatusCode)
                {
                    var text = await ReadCappedAsync(full, MaxFeedBytes, ct);
                    if (text.Length > body.Length) body = text;
                }
            }
            catch
            {
                // Fall back to whatever the sniff returned.
            }
        }

        var info = Parse(body, url);
        return info.Entries.Count == 0 ? null : info;
    }

    /// <summary>True when a response looks like an RSS or Atom feed rather than a media page.</summary>
    public static bool LooksLikeFeed(string? head, string? contentType, string url)
    {
        if (string.IsNullOrWhiteSpace(head)) return false;
        var trimmed = head.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        var isXml = trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("<rss", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("<feed", StringComparison.OrdinalIgnoreCase);
        if (!isXml) return false;

        var hasItems = head.Contains("<item", StringComparison.OrdinalIgnoreCase) ||
                       head.Contains("<entry", StringComparison.OrdinalIgnoreCase);
        var looksRss = (contentType ?? "").Contains("rss", StringComparison.OrdinalIgnoreCase) ||
                       (contentType ?? "").Contains("atom", StringComparison.OrdinalIgnoreCase) ||
                       url.Contains(".rss", StringComparison.OrdinalIgnoreCase) ||
                       url.Contains(".atom", StringComparison.OrdinalIgnoreCase);

        return hasItems || looksRss;
    }

    private static async Task<string> ReadCappedAsync(HttpResponseMessage response, int maxBytes, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var total = 0;
        while (total < maxBytes)
        {
            var read = await stream.ReadAsync(chunk, ct);
            if (read <= 0) break;
            buffer.Write(chunk, 0, read);
            total += read;
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Turns feed XML into the same MediaInfo shape yt-dlp answers with, so the window needs one code path.</summary>
    public static MediaInfo Parse(string xml, string url)
    {
        var info = new MediaInfo
        {
            Kind = "playlist",
            Source = "feed",
            Url = url,
            AudioOnly = true,
            Title = First(ChannelTitle(xml), "Podcast feed")
        };

        var isAtom = Regex.IsMatch(xml, @"<feed[\s>]", RegexOptions.IgnoreCase);
        var blocks = isAtom
            ? Regex.Matches(xml, @"<entry[\s>].*?</entry>", RegexOptions.Singleline | RegexOptions.IgnoreCase)
            : Regex.Matches(xml, @"<item[\s>].*?</item>", RegexOptions.Singleline | RegexOptions.IgnoreCase);

        var entries = new List<PlaylistEntry>();
        var index = 0;

        foreach (Match match in blocks)
        {
            if (entries.Count >= MaxEntries)
            {
                info.Truncated = true;
                break;
            }

            var block = match.Value;
            index++;

            var title = First(Tag(block, "title"), $"#{index}");
            var enclosure = EnclosureUrl(block);
            var duration = DurationSeconds(block);
            var guid = First(Tag(block, "guid"), First(Tag(block, "id"), index.ToString()));
            var image = Attr(block, "itunes:image", "href") ?? Attr(block, "media:thumbnail", "url");

            entries.Add(new PlaylistEntry
            {
                Index = index,
                Id = guid,
                Title = title,
                DurationSeconds = duration,
                Url = enclosure ?? "",
                Thumbnail = image
            });
        }

        info.Entries = entries;
        info.EntryCount = entries.Count;
        return info;
    }

    private static string? ChannelTitle(string xml)
    {
        var channel = Regex.Match(xml, @"<channel[\s>].*?</channel>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (channel.Success)
        {
            var title = Tag(channel.Value, "title");
            if (!string.IsNullOrWhiteSpace(title)) return title;
        }
        return Tag(xml, "title");
    }

    private static string? EnclosureUrl(string block)
    {
        var enclosure = Attr(block, "enclosure", "url");
        if (!string.IsNullOrWhiteSpace(enclosure)) return enclosure;

        var link = Regex.Match(block, @"<link[^>]*rel=""enclosure""[^>]*href=""([^""]+)""", RegexOptions.IgnoreCase);
        if (link.Success) return WebUtility.HtmlDecode(link.Groups[1].Value);

        var media = Attr(block, "media:content", "url");
        if (!string.IsNullOrWhiteSpace(media)) return media;

        var linkPlain = Regex.Match(block, @"<link[^>]*href=""([^""]+)""", RegexOptions.IgnoreCase);
        return linkPlain.Success ? WebUtility.HtmlDecode(linkPlain.Groups[1].Value) : null;
    }

    private static double? DurationSeconds(string block)
    {
        var raw = Tag(block, "itunes:duration") ?? Tag(block, "duration");
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim();

        if (double.TryParse(raw, out var seconds) && seconds > 0) return seconds;

        var parts = raw.Split(':');
        try
        {
            return parts.Length switch
            {
                2 => int.Parse(parts[0]) * 60 + int.Parse(parts[1]),
                3 => int.Parse(parts[0]) * 3600 + int.Parse(parts[1]) * 60 + int.Parse(parts[2]),
                _ => (double?)null
            };
        }
        catch
        {
            return null;
        }
    }

    private static string? Tag(string block, string name)
    {
        var m = Regex.Match(block, $"<{Regex.Escape(name)}[^>]*>(.*?)</{Regex.Escape(name)}>",
            RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var value = m.Groups[1].Value;
        var cdata = Regex.Match(value, @"<!\[CDATA\[(.*?)\]\]>", RegexOptions.Singleline);
        if (cdata.Success) value = cdata.Groups[1].Value;
        value = Regex.Replace(value, "<[^>]+>", "");
        value = WebUtility.HtmlDecode(value).Trim();
        return value.Length == 0 ? null : value;
    }

    private static string? Attr(string block, string tagName, string attrName)
    {
        var m = Regex.Match(block, $"<{Regex.Escape(tagName)}\\b[^>]*\\b{Regex.Escape(attrName)}=\"([^\"]*)\"",
            RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var value = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
        return value.Length == 0 ? null : value;
    }

    private static string First(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value!;
}
