using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>Turns an API request into the jobs that should run.</summary>
public sealed class JobService
{
    public const int MaxItemsPerRequest = 500;

    public List<DownloadJob> Create(CreateJobsRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Url))
            throw new ZanzelException("bad_url", "No URL was given.");

        var kind = request.Kind?.ToLowerInvariant() switch
        {
            "audio" => JobKind.audio,
            "file" => JobKind.file,
            _ => JobKind.video
        };

        if (request.Segment is { } segment)
        {
            if (!segment.IsValid)
                throw new ZanzelException("bad_segment", "The end of the segment must come after its start.");
        }

        var jobs = new List<DownloadJob>();
        var selected = request.Entries?
            .Where(e => e is not null && (!string.IsNullOrWhiteSpace(e.Url) || e.Index > 0))
            .ToList();

        if (selected is { Count: > 0 })
        {
            if (selected.Count > MaxItemsPerRequest)
                throw new ZanzelException("too_many_items", $"Select at most {MaxItemsPerRequest} items.");

            foreach (var entry in selected)
            {
                var job = Build(request, kind, entry.Url, entry.Title, entry.Index, request.PlaylistTitle);
                if (!string.IsNullOrWhiteSpace(entry.Title))
                    job.OutputName = FileNameSanitizer.Sanitize(
                        entry.Index > 0 ? $"{entry.Title} [{entry.Index}]" : entry.Title, 100);
                jobs.Add(job);
            }
        }
        else
        {
            var single = Build(request, kind, request.Url, request.Title ?? "", null, null);
            if (!string.IsNullOrWhiteSpace(request.OutputName))
                single.OutputName = FileNameSanitizer.Sanitize(request.OutputName, 100);
            jobs.Add(single);
        }

        return jobs;
    }

    private static DownloadJob Build(
        CreateJobsRequest request,
        JobKind kind,
        string url,
        string? title,
        int? playlistIndex,
        string? playlistTitle)
    {
        var job = new DownloadJob
        {
            Url = string.IsNullOrWhiteSpace(url) ? request.Url : url,
            Title = string.IsNullOrWhiteSpace(title) ? (request.Title ?? "") : title!,
            Kind = kind,
            FormatId = string.IsNullOrWhiteSpace(request.FormatId) ? null : request.FormatId,
            MaxHeight = request.MaxHeight,
            Segment = request.Segment is { IsValid: true } ? request.Segment : null,
            PreciseCut = request.PreciseCut,
            Compress = request.Compress,
            CompressQuality = request.CompressQuality is "high" or "small" ? request.CompressQuality : "balanced",
            CompressMaxHeight = request.CompressMaxHeight,
            AudioFormat = request.AudioFormat is "m4a" or "opus" ? request.AudioFormat : "mp3",
            PlaylistIndex = string.IsNullOrWhiteSpace(url) && playlistIndex is > 0 ? playlistIndex : null,
            PlaylistTitle = playlistTitle,
            StartAt = request.StartAt,
            Category = kind switch
            {
                JobKind.audio => FileCategory.audio,
                JobKind.video => FileCategory.video,
                _ => Categories.FromFileName(title)
            },
            ContentType = request.ContentType
        };
        return job;
    }
}
