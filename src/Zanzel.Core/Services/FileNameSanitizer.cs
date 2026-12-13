namespace Zanzel.Core.Services;

/// <summary>
/// Makes a string safe to use as a file or folder name on Windows (and everywhere else):
/// no reserved characters, no reserved device names, no trailing dots or spaces, and a
/// length cap that keeps the full path under the Windows limit.
/// </summary>
public static class FileNameSanitizer
{
    private static readonly char[] Invalid = { '<', '>', ':', '"', '/', '\\', '|', '?', '*', '\0' };

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>Longest name to produce; Windows refuses paths beyond its limit.</summary>
    public static string Sanitize(string? name, int maxLength = 120)
    {
        if (string.IsNullOrWhiteSpace(name)) return "download";
        if (maxLength < 8) maxLength = 8;

        var builder = new System.Text.StringBuilder(name.Length);
        foreach (var ch in name.Trim())
        {
            if (char.IsControl(ch) || Array.IndexOf(Invalid, ch) >= 0) builder.Append('_');
            else builder.Append(ch);
        }

        var cleaned = builder.ToString();

        // Collapse runs of whitespace and underscores created by the replacement above.
        while (cleaned.Contains("  ")) cleaned = cleaned.Replace("  ", " ");
        while (cleaned.Contains("__")) cleaned = cleaned.Replace("__", "_");
        cleaned = cleaned.Trim();

        // Windows silently strips trailing dots and spaces, which breaks path comparisons.
        cleaned = cleaned.TrimEnd('.', ' ');

        if (cleaned.Length == 0) cleaned = "download";

        var extension = Path.GetExtension(cleaned);
        var stem = extension.Length > 0 && extension.Length < 12 ? Path.GetFileNameWithoutExtension(cleaned) : cleaned;
        if (extension.Length > 12) extension = "";

        if (Reserved.Contains(stem)) stem = "_" + stem;

        var budget = Math.Max(1, maxLength - extension.Length);
        if (stem.Length > budget) stem = TrimToBoundary(stem, budget);

        var result = stem + extension;
        return result.Length == 0 ? "download" : result;
    }

    /// <summary>Sanitizes every segment of a relative path, keeping the separators.</summary>
    public static string SanitizeRelativePath(string path, int maxLengthPerSegment = 80)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(Path.DirectorySeparatorChar, parts.Select(p => Sanitize(p, maxLengthPerSegment)));
    }

    /// <summary>True when the name would be accepted unchanged on Windows.</summary>
    public static bool IsSafe(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (name.IndexOfAny(Invalid) >= 0) return false;
        if (name.Any(char.IsControl)) return false;
        if (name.EndsWith('.') || name.EndsWith(' ')) return false;
        var stem = Path.GetFileNameWithoutExtension(name);
        return !Reserved.Contains(stem);
    }

    /// <summary>Cuts without splitting a surrogate pair (emoji in a video title).</summary>
    private static string TrimToBoundary(string value, int length)
    {
        if (length >= value.Length) return value;
        var cut = length;
        if (cut > 0 && char.IsHighSurrogate(value[cut - 1])) cut--;
        return value[..cut].TrimEnd(' ', '.', '_');
    }
}
