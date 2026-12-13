namespace Zanzel.Core.Services;

/// <summary>
/// A plain text log next to the app data. Zanzel has no console window, so when something
/// goes wrong on a machine we cannot see, this file is the only evidence: what started,
/// which port was taken, which tools were found, and any exception with its code.
/// It never throws and never blocks the app.
/// </summary>
public static class StartupLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();

    /// <summary>Folder to open, when no job was named.</summary>
    public static string Path => AppPaths.LogFile;

    /// <summary>Appends one line to the log next to the data folder. Never throws, never blocks the app.</summary>
    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                var file = AppPaths.LogFile;
                var info = new FileInfo(file);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(file, file + ".1", overwrite: true);

                File.AppendAllText(file,
                    $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // A log that breaks the app is worse than no log.
        }
    }

    /// <summary>Appends one line to the log next to the data folder. Never throws, never blocks the app.</summary>
    public static void Write(string message, Exception ex)
        => Write($"{message} -> {ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}");

    /// <summary>Records anything that escapes, so a crash leaves a line instead of nothing.</summary>
    public static void Hook()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write("unhandled exception, terminating: " + (e.ExceptionObject as Exception)?.ToString()
                  ?? "unhandled exception, terminating");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }
}
