namespace Zanzel.Core.Models;

/// <summary>What kind of thing a download is. Drives the folder and the filter view.</summary>
public enum FileCategory
{
    video,
    audio,
    image,
    document,
    application,
    other
}

/// <summary>Works out a category from a file name or a content type.</summary>
public static class Categories
{
    /// <summary>Every category, in the order the window lists them.</summary>
    public static readonly FileCategory[] All =
    {
        FileCategory.video, FileCategory.audio, FileCategory.image,
        FileCategory.document, FileCategory.application, FileCategory.other
    };

    private static readonly Dictionary<string, FileCategory> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = FileCategory.video, [".mkv"] = FileCategory.video, [".webm"] = FileCategory.video,
        [".mov"] = FileCategory.video, [".avi"] = FileCategory.video, [".flv"] = FileCategory.video,
        [".wmv"] = FileCategory.video, [".m4v"] = FileCategory.video, [".ts"] = FileCategory.video,
        [".mpg"] = FileCategory.video, [".mpeg"] = FileCategory.video, [".3gp"] = FileCategory.video,

        [".mp3"] = FileCategory.audio, [".m4a"] = FileCategory.audio, [".aac"] = FileCategory.audio,
        [".opus"] = FileCategory.audio, [".ogg"] = FileCategory.audio, [".flac"] = FileCategory.audio,
        [".wav"] = FileCategory.audio, [".wma"] = FileCategory.audio, [".aiff"] = FileCategory.audio,

        [".jpg"] = FileCategory.image, [".jpeg"] = FileCategory.image, [".png"] = FileCategory.image,
        [".gif"] = FileCategory.image, [".webp"] = FileCategory.image, [".bmp"] = FileCategory.image,
        [".svg"] = FileCategory.image, [".tif"] = FileCategory.image, [".tiff"] = FileCategory.image,
        [".avif"] = FileCategory.image, [".heic"] = FileCategory.image, [".ico"] = FileCategory.image,

        [".pdf"] = FileCategory.document, [".doc"] = FileCategory.document, [".docx"] = FileCategory.document,
        [".xls"] = FileCategory.document, [".xlsx"] = FileCategory.document, [".ppt"] = FileCategory.document,
        [".pptx"] = FileCategory.document, [".txt"] = FileCategory.document, [".rtf"] = FileCategory.document,
        [".csv"] = FileCategory.document, [".md"] = FileCategory.document, [".epub"] = FileCategory.document,
        [".odt"] = FileCategory.document, [".ods"] = FileCategory.document, [".json"] = FileCategory.document,
        [".xml"] = FileCategory.document, [".srt"] = FileCategory.document, [".vtt"] = FileCategory.document,

        [".exe"] = FileCategory.application, [".msi"] = FileCategory.application, [".msix"] = FileCategory.application,
        [".dmg"] = FileCategory.application, [".pkg"] = FileCategory.application, [".deb"] = FileCategory.application,
        [".rpm"] = FileCategory.application, [".apk"] = FileCategory.application, [".appimage"] = FileCategory.application,
        [".zip"] = FileCategory.application, [".rar"] = FileCategory.application, [".7z"] = FileCategory.application,
        [".tar"] = FileCategory.application, [".gz"] = FileCategory.application, [".bz2"] = FileCategory.application,
        [".xz"] = FileCategory.application, [".iso"] = FileCategory.application
    };

    private static readonly Dictionary<string, FileCategory> ByContentType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["video/"] = FileCategory.video,
        ["audio/"] = FileCategory.audio,
        ["image/"] = FileCategory.image,
        ["application/pdf"] = FileCategory.document,
        ["application/msword"] = FileCategory.document,
        ["application/vnd.openxmlformats-officedocument"] = FileCategory.document,
        ["application/vnd.ms-excel"] = FileCategory.document,
        ["application/vnd.ms-powerpoint"] = FileCategory.document,
        ["application/epub"] = FileCategory.document,
        ["application/json"] = FileCategory.document,
        ["application/xml"] = FileCategory.document,
        ["text/"] = FileCategory.document,
        ["application/zip"] = FileCategory.application,
        ["application/x-msdownload"] = FileCategory.application,
        ["application/x-msi"] = FileCategory.application,
        ["application/vnd.android.package-archive"] = FileCategory.application,
        ["application/x-7z-compressed"] = FileCategory.application,
        ["application/x-rar"] = FileCategory.application,
        ["application/gzip"] = FileCategory.application,
        ["application/octet-stream"] = FileCategory.other
    };

    /// <summary>Category from a file name or a URL path.</summary>
    public static FileCategory FromFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return FileCategory.other;
        var extension = Path.GetExtension(name);
        return extension.Length > 0 && ByExtension.TryGetValue(extension, out var category)
            ? category
            : FileCategory.other;
    }

    /// <summary>Category from the content type the server sent.</summary>
    public static FileCategory FromContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return FileCategory.other;
        var type = contentType.Split(';')[0].Trim().ToLowerInvariant();

        if (ByContentType.TryGetValue(type, out var exact)) return exact;

        foreach (var (prefix, category) in ByContentType)
            if (prefix.EndsWith('/') && type.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return category;

        return FileCategory.other;
    }

    /// <summary>Folder name used under the project folder for a category.</summary>
    public static string FolderName(FileCategory category) => category switch
    {
        FileCategory.video => "Video",
        FileCategory.audio => "Audio",
        FileCategory.image => "Images",
        FileCategory.document => "Documents",
        FileCategory.application => "Applications",
        _ => "Other"
    };

    /// <summary>True when a link looks like a file rather than a page with a player.</summary>
    public static bool LooksLikeDirectFile(string url)
    {
        try
        {
            var path = new Uri(url).AbsolutePath;
            var extension = Path.GetExtension(path);
            if (extension.Length < 2) return false;
            return ByExtension.ContainsKey(extension);
        }
        catch
        {
            return false;
        }
    }
}
