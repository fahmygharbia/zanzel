using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;
using Nazzel.Core.Localization;
using Nazzel.Core.Services;

namespace Nazzel.Tray;

/// <summary>
/// The Windows front door: starts the local service, waits for it, opens the app in the
/// browser, and keeps a tray icon with the few actions a user needs.
/// </summary>
internal static class Program
{
    private const int Port = 8731;

    private static Process? _server;
    private static NotifyIcon? _tray;
    private static Dictionary<string, string> _strings = new();
    private static bool _ownedServer;

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        LoadStrings();
        var apiPath = FindApi();

        if (apiPath is null)
        {
            MessageBox.Show(T("tray.notInstalled"), "Nazzel", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (!IsRunning())
        {
            _ownedServer = StartServer(apiPath);
            if (!WaitForHealth(TimeSpan.FromSeconds(30)))
            {
                MessageBox.Show(T("tray.failed"), "Nazzel", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        OpenApp();
        BuildTray();
        Application.Run();
    }

    private static void LoadStrings()
    {
        try
        {
            var settings = new SettingsStore();
            var localizer = new Localizer();
            _strings = localizer.Get(settings.Current.Language);
        }
        catch
        {
            _strings = new Dictionary<string, string>();
        }
    }

    private static string T(string key)
        => _strings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : key;

    private static string? FindApi()
    {
        var baseDir = AppContext.BaseDirectory;
        foreach (var name in new[] { "Nazzel.Api.exe", "Nazzel.Api" })
        {
            var candidate = Path.Combine(baseDir, name);
            if (File.Exists(candidate)) return candidate;
        }

        var dll = Path.Combine(baseDir, "Nazzel.Api.dll");
        return File.Exists(dll) ? dll : null;
    }

    private static bool StartServer(string apiPath)
    {
        try
        {
            var info = apiPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? new ProcessStartInfo("dotnet", $"\"{apiPath}\"")
                : new ProcessStartInfo(apiPath);

            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WorkingDirectory = Path.GetDirectoryName(apiPath) ?? AppContext.BaseDirectory;
            _server = Process.Start(info);
            return _server is not null;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsRunning()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            var response = client.GetAsync($"http://127.0.0.1:{Port}/api/health").GetAwaiter().GetResult();
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static bool WaitForHealth(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (IsRunning()) return true;
            Thread.Sleep(400);
        }
        return false;
    }

    private static void BuildTray()
    {
        Icon icon;
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
            icon = File.Exists(iconPath) ? new Icon(iconPath) : SystemIcons.Application;
        }
        catch
        {
            icon = SystemIcons.Application;
        }

        _tray = new NotifyIcon
        {
            Icon = icon,
            Visible = true,
            Text = "Nazzel"
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add(T("tray.open"), null, (_, _) => OpenApp());
        menu.Items.Add(T("tray.folder"), null, (_, _) => OpenDownloads());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("tray.restart"), null, (_, _) => Restart());
        menu.Items.Add(T("tray.exit"), null, (_, _) => ExitApp());

        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => OpenApp();
        _tray.BalloonTipTitle = "Nazzel";
        _tray.BalloonTipText = T("app.tagline");
        _tray.ShowBalloonTip(3000);
    }

    private static void OpenApp()
    {
        try
        {
            Process.Start(new ProcessStartInfo($"http://127.0.0.1:{Port}/") { UseShellExecute = true });
        }
        catch { }
    }

    private static void OpenDownloads()
    {
        try
        {
            var settings = new SettingsStore();
            Directory.CreateDirectory(settings.Current.DownloadFolder);
            Shell.OpenFolder(settings.Current.DownloadFolder);
        }
        catch { }
    }

    private static void Restart()
    {
        StopServer();
        var apiPath = FindApi();
        if (apiPath is not null)
        {
            _ownedServer = StartServer(apiPath);
            WaitForHealth(TimeSpan.FromSeconds(20));
            OpenApp();
        }
    }

    private static void StopServer()
    {
        try
        {
            if (_ownedServer && _server is { HasExited: false }) _server.Kill(entireProcessTree: true);
        }
        catch { }
        _server = null;
    }

    private static void ExitApp()
    {
        StopServer();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        Application.Exit();
    }
}
