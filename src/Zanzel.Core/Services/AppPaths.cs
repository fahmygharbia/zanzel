namespace Zanzel.Core.Services;

/// <summary>Where the app keeps its data and where downloads land by default.</summary>
public static class AppPaths
{
    /// <summary>True when running on Windows, where the window and the installer exist.</summary>
    public static bool IsWindows => OperatingSystem.IsWindows();

    /// <summary>Folder holding the running app (bin folder when run from source).</summary>
    public static string AppDir => AppContext.BaseDirectory;

    public static string DataDir
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("ZANZEL_DATA");
            if (!string.IsNullOrWhiteSpace(custom)) return custom;
            if (IsWindows)
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(local, "Zanzel");
            }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".local", "share", "zanzel");
        }
    }

    /// <summary>The settings file inside the data folder.</summary>
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    /// <summary>The saved queue inside the data folder.</summary>
    public static string JobsFile => Path.Combine(DataDir, "jobs.json");
    /// <summary>The plain-text log, the only evidence when the app misbehaves on someone else's machine.</summary>
    public static string LogFile => Path.Combine(DataDir, "zanzel.log");

    public static string DefaultDownloadFolder
    {
        get
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var downloads = Path.Combine(profile, "Downloads");
            return Path.Combine(downloads, "Zanzel");
        }
    }

    /// <summary>Creates the data folder before anything writes into it.</summary>
    public static void EnsureDataDir()
    {
        Directory.CreateDirectory(DataDir);
    }

    /// <summary>Folder shipped next to the executable that can hold yt-dlp / ffmpeg binaries.</summary>
    public static string BinDir => Path.Combine(AppDir, "bin");

    /// <summary>Optional external localization folder, so a language can be added without a rebuild.</summary>
    public static string I18nDir => Path.Combine(AppDir, "i18n");
}
