using System.Net;
using System.Net.Http.Headers;
using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

public sealed record DirectFileInfo(
    string Url,
    string FileName,
    string? ContentType,
    long? SizeBytes,
    FileCategory Category);

/// <summary>
/// Downloads a plain file (an image, a PDF, a zip, an installer) with resume support.
/// yt-dlp handles media pages; this handles everything that is simply a file behind a link.
/// </summary>
public sealed class DirectDownloader
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            AllowAutoRedirect = true
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Zanzel/1.0");
        return client;
    }

    /// <summary>Asks the server what the link is, without downloading it.</summary>
    public async Task<DirectFileInfo?> ProbeAsync(string url, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.IsSuccessStatusCode)
                return Build(url, response);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch { }

        // Some servers refuse HEAD; a one byte range request tells us the same.
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Range = new RangeHeaderValue(0, 0);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.IsSuccessStatusCode) return Build(url, response);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch { }

        return null;
    }

    private static DirectFileInfo Build(string url, HttpResponseMessage response)
    {
        var contentType = response.Content.Headers.ContentType?.MediaType;
        var size = response.Content.Headers.ContentLength;

        var name = response.Content.Headers.ContentDisposition?.FileNameStar
                   ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"');

        if (string.IsNullOrWhiteSpace(name))
        {
            try { name = Path.GetFileName(new Uri(url).AbsolutePath); } catch { name = null; }
        }

        if (string.IsNullOrWhiteSpace(name)) name = "download";
        name = Uri.UnescapeDataString(name);

        var category = Categories.FromFileName(name);
        if (category == FileCategory.other) category = Categories.FromContentType(contentType);

        return new DirectFileInfo(url, FileNameSanitizer.Sanitize(name, 120), contentType, size, category);
    }

    /// <summary>
    /// Downloads to a .part file and resumes it when it already exists. Returns the final path.
    /// </summary>
    public async Task<string> DownloadAsync(
        DirectFileInfo info,
        string folder,
        Action<long, long?>? onProgress,
        Action<string>? log,
        CancellationToken ct)
    {
        Directory.CreateDirectory(folder);

        var extension = Path.GetExtension(info.FileName);
        var stem = Path.GetFileNameWithoutExtension(info.FileName);
        if (string.IsNullOrWhiteSpace(stem)) stem = "download";

        var target = Path.Combine(folder, info.FileName);
        if (File.Exists(target) && !File.Exists(target + ".part"))
        {
            // A completed file with the same name is kept; pick a free name instead.
            var unique = FfmpegService.UniquePath(target);
            target = unique;
        }

        var partPath = target + ".part";
        long existing = 0;
        if (File.Exists(partPath)) existing = new FileInfo(partPath).Length;

        using var request = new HttpRequestMessage(HttpMethod.Get, info.Url);
        if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.PartialContent)
        {
            // Turn HTTP failures into the same codes the rest of the app speaks.
            var code = response.StatusCode switch
            {
                HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => JobErrorCode.forbidden,
                HttpStatusCode.NotFound or HttpStatusCode.Gone => JobErrorCode.not_found,
                HttpStatusCode.TooManyRequests => JobErrorCode.rate_limited,
                _ => JobErrorCode.download_failed
            };
            throw new ZanzelException(code, $"The site answered {(int)response.StatusCode} {response.ReasonPhrase}.");
        }

        if (existing > 0 && response.StatusCode != HttpStatusCode.PartialContent)
        {
            // The server does not resume; start the file again rather than corrupt it.
            log?.Invoke("server does not support resume; starting this file again");
            existing = 0;
            TryDelete(partPath);
            using var retry = new HttpRequestMessage(HttpMethod.Get, info.Url);
            using var fresh = await Http.SendAsync(retry, HttpCompletionOption.ResponseHeadersRead, ct);
            await WriteAsync(fresh, partPath, 0, info.SizeBytes, onProgress, ct);
        }
        else
        {
            response.EnsureSuccessStatusCode();
            var total = existing + response.Content.Headers.ContentLength;
            await WriteAsync(response, partPath, existing, total ?? info.SizeBytes, onProgress, ct);
        }

        var finished = target;
        if (File.Exists(finished)) finished = FfmpegService.UniquePath(finished);
        File.Move(partPath, finished, overwrite: false);
        return finished;
    }

    private static async Task WriteAsync(
        HttpResponseMessage response,
        string partPath,
        long startOffset,
        long? totalBytes,
        Action<long, long?>? onProgress,
        CancellationToken ct)
    {
        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var destination = new FileStream(partPath, startOffset > 0 ? FileMode.Append : FileMode.Create,
            FileAccess.Write, FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        var written = startOffset;

        while (true)
        {
            var read = await source.ReadAsync(buffer, ct);
            if (read <= 0) break;
            await destination.WriteAsync(buffer.AsMemory(0, read), ct);
            written += read;
            onProgress?.Invoke(written, totalBytes);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
