using Zanzel.Core.Models;
using Zanzel.Core.Services;

namespace Zanzel.Tests;

/// <summary>
/// The words that travel between the service, the window and the saved files. The wire names are
/// part of the contract, so they are pinned here: renaming a member would break every saved job
/// and every running copy of the UI.
/// </summary>
public class VocabularyTests
{
    [Theory]
    [InlineData("high", CompressQuality.high)]
    [InlineData("small", CompressQuality.small)]
    [InlineData("balanced", CompressQuality.balanced)]
    [InlineData("", CompressQuality.balanced)]
    [InlineData(null, CompressQuality.balanced)]
    [InlineData("nonsense", CompressQuality.balanced)]
    public void CompressQualityFallsBackInsteadOfThrowing(string? value, CompressQuality expected)
        => Assert.Equal(expected, Vocabulary.ParseCompressQuality(value));

    [Theory]
    [InlineData("m4a", AudioFormat.m4a)]
    [InlineData("opus", AudioFormat.opus)]
    [InlineData("mp3", AudioFormat.mp3)]
    [InlineData("OGG", AudioFormat.mp3)]
    [InlineData(null, AudioFormat.mp3)]
    public void AudioFormatFallsBackInsteadOfThrowing(string? value, AudioFormat expected)
        => Assert.Equal(expected, Vocabulary.ParseAudioFormat(value));

    [Fact]
    public void ErrorCodeNamesAreTheWireContract()
    {
        Assert.Equal("download_failed", JobErrorCode.download_failed.ToString());
        Assert.Equal("not_found", JobErrorCode.not_found.ToString());
        Assert.Equal("private", JobErrorCode.@private.ToString());
        Assert.Equal(JobErrorCode.not_found, Vocabulary.ParseErrorCode("NOT_FOUND"));
        Assert.Equal(JobErrorCode.download_failed, Vocabulary.ParseErrorCode("something_new"));
    }

    [Fact]
    public void StageNamesAreTheWireContract()
    {
        Assert.Equal("download", JobStage.download.ToString());
        Assert.Equal(JobStage.scheduled, Vocabulary.ParseStage("scheduled"));
        Assert.Equal(JobStage.queued, Vocabulary.ParseStage("no-such-stage"));
    }
}

/// <summary>
/// The download progress line is written by yt-dlp using a template Zanzel passes on the command
/// line, and read back by Zanzel's own parser. If the two ever drift apart the bar stops moving and
/// nothing else complains, so the pair is pinned here.
/// </summary>
public class ProgressLineTests
{
    [Fact]
    public void TheTemplateProducesTheLineTheParserReads()
    {
        Assert.StartsWith("download:ZANZEL_PROG|", YtDlpArguments.ProgressTemplate);
        Assert.Equal(YtDlpArguments.ProgressTemplate, YtDlpService.ProgressTemplate);

        var job = new DownloadJob();
        JobRunner.ParseProgress(job, "download:ZANZEL_PROG|1048576|2097152|2097152|524288|4|1|2");

        Assert.Equal(50, job.Percent);
        Assert.Equal(1048576, job.DownloadedBytes);
        Assert.Equal(2097152, job.TotalBytes);
    }
}
