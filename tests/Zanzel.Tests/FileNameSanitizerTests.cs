using Zanzel.Core.Services;

namespace Zanzel.Tests;

public class FileNameSanitizerTests
{
    [Fact]
    public void ReplacesCharactersWindowsForbids()
    {
        var name = FileNameSanitizer.Sanitize("a/b\\c:d*e?f\"g<h>i|j.mp4");
        Assert.DoesNotContain('/', name);
        Assert.DoesNotContain('\\', name);
        Assert.DoesNotContain(':', name);
        Assert.DoesNotContain('*', name);
        Assert.DoesNotContain('?', name);
        Assert.DoesNotContain('"', name);
        Assert.DoesNotContain('<', name);
        Assert.DoesNotContain('>', name);
        Assert.DoesNotContain('|', name);
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("con")]
    [InlineData("NUL.mp4")]
    [InlineData("com1")]
    [InlineData("LPT9.txt")]
    public void EscapesReservedDeviceNames(string input)
    {
        var name = FileNameSanitizer.Sanitize(input);
        Assert.StartsWith("_", name);
    }

    [Fact]
    public void TrimsTrailingDotsAndSpaces()
    {
        Assert.Equal("report", FileNameSanitizer.Sanitize("report..."));
        Assert.Equal("report", FileNameSanitizer.Sanitize("report   "));
    }

    [Fact]
    public void KeepsExtensionWhenTruncating()
    {
        var name = FileNameSanitizer.Sanitize(new string('a', 300) + ".mp4", 60);
        Assert.True(name.Length <= 60);
        Assert.EndsWith(".mp4", name);
    }

    [Fact]
    public void DoesNotSplitAnEmoji()
    {
        var name = FileNameSanitizer.Sanitize(new string('x', 50) + "🎬🎬🎬🎬" + ".mp4", 55);
        Assert.EndsWith(".mp4", name);
        Assert.DoesNotContain('\uFFFD', name);
        foreach (var ch in name)
            Assert.False(char.IsSurrogate(ch) && char.IsLowSurrogate(ch) && name.IndexOf(ch) == 0);
    }

    [Fact]
    public void FallsBackForEmptyInput()
    {
        Assert.Equal("download", FileNameSanitizer.Sanitize(""));
        Assert.Equal("download", FileNameSanitizer.Sanitize("   "));
        Assert.Equal("download", FileNameSanitizer.Sanitize(null));
    }

    [Fact]
    public void IsSafeAgreesWithSanitize()
    {
        Assert.True(FileNameSanitizer.IsSafe(FileNameSanitizer.Sanitize("a:b?c.mp4")));
        Assert.False(FileNameSanitizer.IsSafe("a:b.mp4"));
        Assert.False(FileNameSanitizer.IsSafe("CON"));
        Assert.False(FileNameSanitizer.IsSafe("name."));
    }

    [Fact]
    public void KeepsArabicTitles()
    {
        var name = FileNameSanitizer.Sanitize("مقطع من فيلم.mp4");
        Assert.Contains("مقطع", name);
        Assert.EndsWith(".mp4", name);
    }
}
