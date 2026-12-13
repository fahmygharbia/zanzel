#if ZANZEL_DESKTOP
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Zanzel.Api;

/// <summary>
/// The Windows face of Zanzel: one window with the app icon and title, the UI inside
/// WebView2, a tray icon with Exit, and a single instance guard. No console window is
/// attached because the executable is built for the Windows GUI subsystem.
/// </summary>
internal static class DesktopHost
{
    private const string MutexName = "Zanzel.SingleInstance";
    private static Mutex? _mutex;
    private static NotifyIcon? _tray;

    /// <summary>True when Zanzel is already running: the second copy leaves quietly.</summary>
    public static bool IsSecondInstance()
    {
        _mutex = new Mutex(true, MutexName, out var created);
        return !created;
    }

    public static void Run(WebApplication app, string url)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var window = new Form
        {
            Text = "Zanzel",
            Width = 1180,
            Height = 820,
            MinimumSize = new Size(880, 600),
            StartPosition = FormStartPosition.CenterScreen,
            BackColor = Color.FromArgb(18, 18, 20),
        };

        try
        {
            window.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // A missing icon is not worth failing over.
        }

        var web = new WebView2 { Dock = DockStyle.Fill };
        window.Controls.Add(web);

        var exitItem = new ToolStripMenuItem("Exit Zanzel");
        exitItem.Click += (_, _) => window.Close();
        var openItem = new ToolStripMenuItem("Open Zanzel");
        openItem.Click += (_, _) =>
        {
            window.Show();
            window.WindowState = FormWindowState.Normal;
            window.Activate();
        };

        _tray = new NotifyIcon
        {
            Icon = window.Icon ?? SystemIcons.Application,
            Text = "Zanzel",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip(),
        };
        _tray.ContextMenuStrip.Items.Add(openItem);
        _tray.ContextMenuStrip.Items.Add(exitItem);
        _tray.DoubleClick += (_, _) => openItem.PerformClick();

        window.Shown += async (_, _) =>
        {
            try
            {
                var profile = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Zanzel", "WebView2");
                var environment = await CoreWebView2Environment.CreateAsync(null, profile);
                await web.EnsureCoreWebView2Async(environment);
                web.CoreWebView2.Navigate(url);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Zanzel needs the Microsoft Edge WebView2 runtime, which is part of Windows 10 and 11.\n\n" +
                    "If it is missing, install it from https://developer.microsoft.com/microsoft-edge/webview2/ and open Zanzel again.\n\n" +
                    ex.Message,
                    "Zanzel",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                window.Close();
            }
        };

        window.FormClosed += (_, _) =>
        {
            _tray.Visible = false;
            _tray.Dispose();
            Application.Exit();
        };

        try
        {
            Application.Run(window);
        }
        finally
        {
            try { app.StopAsync().GetAwaiter().GetResult(); } catch { }
        }
    }
}
#endif
