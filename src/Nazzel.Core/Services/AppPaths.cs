namespace Nazzel.Core.Services;

/// <summary>Where the app keeps its data and where downloads land by default.</summary>
public static class AppPaths
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    /// <summary>Folder holding the running app (bin folder when run from source).</summary>
    public static string AppDir => AppContext.BaseDirectory;

    public static string DataDir
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("NAZZEL_DATA");
            if (!string.IsNullOrWhiteSpace(custom)) return custom;
            if (IsWindows)
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(local, "Nazzel");
            }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".local", "share", "nazzel");
        }
    }

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string JobsFile => Path.Combine(DataDir, "jobs.json");
    public static string LogFile => Path.Combine(DataDir, "nazzel.log");

    public static string DefaultDownloadFolder
    {
        get
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var downloads = Path.Combine(profile, "Downloads");
            return Path.Combine(downloads, "Nazzel");
        }
    }

    public static void EnsureDataDir()
    {
        Directory.CreateDirectory(DataDir);
    }

    /// <summary>Folder shipped next to the executable that can hold yt-dlp / ffmpeg binaries.</summary>
    public static string BinDir => Path.Combine(AppDir, "bin");

    /// <summary>Optional external localization folder, so a language can be added without a rebuild.</summary>
    public static string I18nDir => Path.Combine(AppDir, "i18n");
}
