using Zanzel.Core.Models;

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
