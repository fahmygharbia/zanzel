using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>Loads and saves user settings in a single JSON file.</summary>
public sealed class SettingsStore
{
    private readonly object _gate = new();
    private AppSettingsModel _current;

    public SettingsStore()
    {
        _current = Load();
    }

    public AppSettingsModel Current
    {
        get { lock (_gate) return _current; }
    }

    /// <summary>Raised after settings are replaced, so the tool locator can refresh.</summary>
    public event Action<AppSettingsModel>? Changed;

    public AppSettingsModel Load()
    {
        AppSettingsModel model;
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var json = File.ReadAllText(AppPaths.SettingsFile);
                model = System.Text.Json.JsonSerializer.Deserialize(json, ZanzelJsonContext.Default.AppSettingsModel)
                        ?? new AppSettingsModel();
            }
            else
            {
                model = new AppSettingsModel();
            }
        }
        catch
        {
            model = new AppSettingsModel();
        }

        model.Normalize();
        return model;
    }

    public AppSettingsModel Save(AppSettingsModel incoming)
    {
        incoming.Normalize();
        lock (_gate) _current = incoming;
        AppPaths.EnsureDataDir();
        var tmp = AppPaths.SettingsFile + ".tmp";
        File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(incoming, ZanzelJsonContext.Default.AppSettingsModel));
        File.Move(tmp, AppPaths.SettingsFile, overwrite: true);
        Changed?.Invoke(incoming);
        return incoming;
    }

    public AppSettingsModel Update(Action<AppSettingsModel> mutate)
    {
        var copy = System.Text.Json.JsonSerializer.Deserialize(
                       System.Text.Json.JsonSerializer.Serialize(Current, ZanzelJsonContext.Default.AppSettingsModel),
                       ZanzelJsonContext.Default.AppSettingsModel) ?? new AppSettingsModel();
        mutate(copy);
        return Save(copy);
    }
}

/// <summary>Persisted settings. Kept as a plain class so it round-trips through JSON without surprises.</summary>
public sealed class AppSettingsModel
{
    /// <summary>The project folder. Each category gets a subfolder inside it.</summary>
    public string ProjectFolder { get; set; } = "";
    /// <summary>Per-category folder overrides, keyed by category name.</summary>
    public Dictionary<string, string> CategoryFolders { get; set; } = new();
    /// <summary>"auto" follows the operating system, otherwise "dark" or "light".</summary>
    public string Theme { get; set; } = "auto";
    public int Concurrency { get; set; } = 2;
    public string DefaultQuality { get; set; } = "best";
    public string DefaultAudioFormat { get; set; } = "mp3";
    public string DefaultCompressQuality { get; set; } = "balanced";
    public bool KeepOriginalAfterCompress { get; set; }
    public bool PreciseCut { get; set; }
    public string CookiesFromBrowser { get; set; } = "";
    public string YtDlpPath { get; set; } = "";
    public string FfmpegPath { get; set; } = "";
    public string FfprobePath { get; set; } = "";
    public string Language { get; set; } = "ar";
    public int FragmentConcurrency { get; set; } = 4;
    public string Proxy { get; set; } = "";
    public bool OpenFolderWhenDone { get; set; }
    /// <summary>Download speed cap in KB/s. 0 means no limit.</summary>
    public int SpeedLimitKbps { get; set; }
    /// <summary>Subtitle languages to fetch, such as "ar" or "ar,en". Empty turns subtitles off.</summary>
    public string SubtitleLanguage { get; set; } = "";
    public bool EmbedSubtitles { get; set; } = true;
    /// <summary>Put each site's downloads in its own subfolder.</summary>
    public bool OrganizeFolders { get; set; } = true;
    public bool WatchClipboard { get; set; }
    public bool NotifyOnFinish { get; set; } = true;

    public void Normalize()
    {
        // Older settings files only had DownloadFolder, which ApplyDto maps into ProjectFolder.
        if (string.IsNullOrWhiteSpace(ProjectFolder)) ProjectFolder = AppPaths.DefaultDownloadFolder;
        ProjectFolder = Environment.ExpandEnvironmentVariables(ProjectFolder.Trim().Trim('"'));

        CategoryFolders ??= new Dictionary<string, string>();
        var cleaned = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var category in Categories.All)
        {
            if (CategoryFolders.TryGetValue(category.ToString(), out var folder) && !string.IsNullOrWhiteSpace(folder))
                cleaned[category.ToString()] = Environment.ExpandEnvironmentVariables(folder.Trim().Trim('"'));
        }
        CategoryFolders = cleaned;

        Theme = Theme is "dark" or "light" ? Theme : "auto";
        Concurrency = Math.Clamp(Concurrency, 1, 10);
        FragmentConcurrency = Math.Clamp(FragmentConcurrency, 1, 16);
        if (DefaultQuality is not ("best" or "1080" or "720" or "480" or "360")) DefaultQuality = "best";
        if (DefaultAudioFormat is not ("mp3" or "m4a" or "opus")) DefaultAudioFormat = "mp3";
        if (DefaultCompressQuality is not ("high" or "balanced" or "small")) DefaultCompressQuality = "balanced";
        CookiesFromBrowser ??= "";
        if (CookiesFromBrowser is not ("" or "chrome" or "edge" or "firefox" or "brave" or "opera" or "chromium" or "vivaldi"))
            CookiesFromBrowser = "";
        Language = string.IsNullOrWhiteSpace(Language) ? "ar" : Language.Trim().ToLowerInvariant();
        YtDlpPath ??= "";
        FfmpegPath ??= "";
        FfprobePath ??= "";
        Proxy ??= "";
        SpeedLimitKbps = Math.Clamp(SpeedLimitKbps, 0, 1_000_000);
        SubtitleLanguage ??= "";
        SubtitleLanguage = new string(SubtitleLanguage
            .Where(c => char.IsLetterOrDigit(c) || c == ',' || c == '-' || c == '.')
            .ToArray()).Trim(',').ToLowerInvariant();
        if (SubtitleLanguage.Length > 40) SubtitleLanguage = SubtitleLanguage[..40];
    }

    /// <summary>Where a category's downloads go: its own folder, or project/category.</summary>
    public string FolderFor(FileCategory category)
    {
        if (CategoryFolders.TryGetValue(category.ToString(), out var custom) && !string.IsNullOrWhiteSpace(custom))
            return custom;
        return Path.Combine(ProjectFolder, Categories.FolderName(category));
    }

    public SettingsDto ToDto() => new()
    {
        ProjectFolder = ProjectFolder,
        CategoryFolders = CategoryFolders,
        Theme = Theme,
        DownloadFolder = ProjectFolder,
        Concurrency = Concurrency,
        DefaultQuality = DefaultQuality,
        DefaultAudioFormat = DefaultAudioFormat,
        DefaultCompressQuality = DefaultCompressQuality,
        KeepOriginalAfterCompress = KeepOriginalAfterCompress,
        PreciseCut = PreciseCut,
        CookiesFromBrowser = CookiesFromBrowser,
        YtDlpPath = YtDlpPath,
        FfmpegPath = FfmpegPath,
        FfprobePath = FfprobePath,
        Language = Language,
        FragmentConcurrency = FragmentConcurrency,
        Proxy = Proxy,
        OpenFolderWhenDone = OpenFolderWhenDone,
        SpeedLimitKbps = SpeedLimitKbps,
        SubtitleLanguage = SubtitleLanguage,
        EmbedSubtitles = EmbedSubtitles,
        OrganizeFolders = OrganizeFolders,
        WatchClipboard = WatchClipboard,
        NotifyOnFinish = NotifyOnFinish
    };

    public void ApplyDto(SettingsDto dto)
    {
        ProjectFolder = string.IsNullOrWhiteSpace(dto.ProjectFolder) ? dto.DownloadFolder : dto.ProjectFolder;
        CategoryFolders = dto.CategoryFolders ?? new Dictionary<string, string>();
        Theme = dto.Theme;
        Concurrency = dto.Concurrency;
        DefaultQuality = dto.DefaultQuality;
        DefaultAudioFormat = dto.DefaultAudioFormat;
        DefaultCompressQuality = dto.DefaultCompressQuality;
        KeepOriginalAfterCompress = dto.KeepOriginalAfterCompress;
        PreciseCut = dto.PreciseCut;
        CookiesFromBrowser = dto.CookiesFromBrowser;
        YtDlpPath = dto.YtDlpPath;
        FfmpegPath = dto.FfmpegPath;
        FfprobePath = dto.FfprobePath;
        Language = dto.Language;
        FragmentConcurrency = dto.FragmentConcurrency;
        Proxy = dto.Proxy;
        OpenFolderWhenDone = dto.OpenFolderWhenDone;
        SpeedLimitKbps = dto.SpeedLimitKbps;
        SubtitleLanguage = dto.SubtitleLanguage;
        EmbedSubtitles = dto.EmbedSubtitles;
        OrganizeFolders = dto.OrganizeFolders;
        WatchClipboard = dto.WatchClipboard;
        NotifyOnFinish = dto.NotifyOnFinish;
    }
}
