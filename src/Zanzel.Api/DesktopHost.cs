#if ZANZEL_DESKTOP
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Zanzel.Core.Services;

namespace Zanzel.Api;

/// <summary>
/// The Windows face of Zanzel: one window with the app icon and title, the UI inside
/// WebView2, a tray icon with Exit, and a single instance guard. No console window is
/// attached because the executable is built for the Windows GUI subsystem.
///
/// Everything here must run on a single-threaded apartment (STA) thread. The caller
/// creates that thread and sets its apartment before starting it; this class checks it
/// rather than assuming it, because a wrong apartment surfaces as
/// 0x80010106 RPC_E_CHANGED_MODE from deep inside COM, with no hint of the real cause.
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

    /// <summary>Starts the window and blocks until it closes, then stops the service with it.</summary>
    public static void Run(WebApplication app, string url)
    {
        var apartment = Thread.CurrentThread.GetApartmentState();
        StartupLog.Write($"window thread: apartment {apartment}, url {url}");
        if (apartment != ApartmentState.STA)
            throw new InvalidOperationException(
                $"Zanzel's window must run on an STA thread, but this thread is {apartment}. " +
                "This is a bug in Zanzel, not something to fix on this computer.");

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var window = new Form
        {
            Text = "Zanzel",
            MinimumSize = new Size(760, 520),
            StartPosition = FormStartPosition.Manual,
            BackColor = Color.FromArgb(246, 247, 249),
        };

        // Fit the window to the work area, not to the screen: the work area excludes the
        // taskbar, wherever the user has put it, and it follows display scaling.
        void FitToWorkArea()
        {
            var area = Screen.FromControl(window).WorkingArea;
            var width = Math.Min(1180, Math.Max(window.MinimumSize.Width, area.Width - 48));
            var height = Math.Min(820, Math.Max(window.MinimumSize.Height, area.Height - 48));
            window.Size = new Size(width, height);
            window.Location = new Point(
                area.X + (area.Width - width) / 2,
                area.Y + (area.Height - height) / 2);
            StartupLog.Write($"window fitted: {width}x{height} at {window.Location.X},{window.Location.Y}, work area {area.Width}x{area.Height}");
        }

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

        // The page paints its own background; the form behind it should match, so no strip
        // of form colour shows beside the web content in either theme.
        web.NavigationCompleted += async (_, _) =>
        {
            try
            {
                var css = await web.ExecuteScriptAsync("getComputedStyle(document.body).backgroundColor");
                var parsed = ParseCssColor(css);
                if (parsed.HasValue) window.BackColor = parsed.Value;

                // Record the layout width, so a page that scrolls sideways shows up in the
                // log instead of only to the person using it.
                var layout = await web.ExecuteScriptAsync(
                    "JSON.stringify({scroll: document.documentElement.scrollWidth, client: document.documentElement.clientWidth})");
                var text = (layout ?? "").Trim().Trim('"').Replace("\\\"", "\"");
                StartupLog.Write($"layout: {text}");

                // Optional UI self-test, switched on by the Windows smoke test: fill the box,
                // press Inspect, wait for the options, and report what would stop a person
                // using the quality control.
                if (Environment.GetEnvironmentVariable("ZANZEL_UI_SELFTEST") == "1")
                {
                    var report = await RunUiSelfTest(web);
                    StartupLog.Write($"uitest: {report}");
                    var playlistReport = await RunPlaylistSelfTest(web);
                    StartupLog.Write($"playlisttest: {playlistReport}");
                }
            }
            catch
            {
                // Cosmetic only: keep the neutral background we started with.
            }
        };

        window.HandleCreated += (_, _) => FitToWorkArea();
        SystemEvents.DisplaySettingsChanged += (_, _) =>
        {
            try { window.BeginInvoke(FitToWorkArea); } catch { }
        };

        window.Shown += async (_, _) =>
        {
            StartupLog.Write("window shown, creating the WebView2 environment");
            try
            {
                // Keep the WebView2 profile inside the app's own data folder, so every
                // data folder is a self-contained Zanzel (and a test can start clean).
                var profile = Path.Combine(AppPaths.DataDir, "WebView2");
                var environment = await CoreWebView2Environment.CreateAsync(null, profile);
                await web.EnsureCoreWebView2Async(environment);
                web.CoreWebView2.Navigate(url);
                StartupLog.Write("WebView2 ready, navigating to the UI");
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                StartupLog.Write("WebView2 runtime not found", ex);
                // Only this exception means the runtime is genuinely absent.
                ShowFailure(window,
                    "The Microsoft Edge WebView2 runtime is not installed on this computer.\n\n" +
                    "Windows 10 and 11 normally include it. If it is missing, install it once from " +
                    "https://developer.microsoft.com/microsoft-edge/webview2/ and open Zanzel again.",
                    ex);
            }
            catch (Exception ex)
            {
                // Anything else is reported as itself. Never dressed up as a missing component.
                StartupLog.Write("could not open the window", ex);
                ShowFailure(window,
                    "Zanzel could not open its window.\n\n" + ex.Message,
                    ex);
            }
        };

        // Overflow is a question about a width, so the window reports the page's width and scroll
        // width every time it is resized. The Windows test reads those lines.
        var resizeTimer = new System.Windows.Forms.Timer { Interval = 500 };
        resizeTimer.Tick += async (_, _) =>
        {
            resizeTimer.Stop();
            try
            {
                var probe = await web.ExecuteScriptAsync(
                    "JSON.stringify({scroll: document.documentElement.scrollWidth, client: document.documentElement.clientWidth, inner: window.innerWidth})");
                StartupLog.Write($"layout: {(probe ?? "").Trim().Trim('"').Replace("\\\"", "\"")}");
            }
            catch { }
        };
        window.Resize += (_, _) => { resizeTimer.Stop(); resizeTimer.Start(); };

        StartupLog.Write("window created");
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


    /// <summary>Reads "rgb(246, 247, 249)" (as ExecuteScriptAsync returns it) into a colour.</summary>
    private static Color? ParseCssColor(string json)
    {
        var text = (json ?? "").Trim().Trim('"');
        var open = text.IndexOf('(');
        var close = text.IndexOf(')');
        if (open < 0 || close < open) return null;
        var parts = text.Substring(open + 1, close - open - 1).Split(',');
        if (parts.Length < 3) return null;
        if (!int.TryParse(parts[0].Trim(), out var r)) return null;
        if (!int.TryParse(parts[1].Trim(), out var g)) return null;
        if (!int.TryParse(parts[2].Trim(), out var b)) return null;
        return Color.FromArgb(Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
    }


    /// <summary>
    /// Fills the paste box with a stream that needs a merge, presses Inspect, waits for the quality
    /// control, then clicks it the way a person would and reports whether the list opens. Runs only
    /// when the Windows smoke test sets ZANZEL_UI_SELFTEST=1.
    /// </summary>
    private static async Task<string> RunUiSelfTest(Microsoft.Web.WebView2.WinForms.WebView2 web)
    {
        static string Unquote(string? json) => (json ?? "").Trim().Trim('"').Replace("\\\"", "\"");

        // 1. Fill the box and press Inspect once the page has finished loading its words. Before
        // that the button still shows its key and pressing it does nothing, which looks exactly
        // like a broken control.
        await web.ExecuteScriptAsync(@"
(function () {
  const url = document.querySelector('#url-input');
  const form = document.querySelector('#inspect-form');
  if (!url || !form) return 'no-form';
  url.value = 'https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8';
  url.dispatchEvent(new Event('input', { bubbles: true }));
  return 'filled';
})()");

        var ready = false;
        for (var i = 0; i < 60 && !ready; i++)
        {
            var label = Unquote(await web.ExecuteScriptAsync(
                "(function(){const b=document.querySelector('#inspect-btn');return b?b.textContent.trim():'';})()"));
            ready = label.Length > 0 && label != "url.inspect";
            if (!ready) await Task.Delay(500);
        }
        if (!ready) return "{\"step\":\"page-never-translated\"}";

        await web.ExecuteScriptAsync("document.querySelector('#inspect-btn').click(); 'clicked'");

        // 2. Wait for the quality list to have something in it.
        const string probe = @"
(function () {
  const field = document.querySelector('#quality-field');
  const button = document.querySelector('#quality-btn');
  const list = document.querySelector('#quality-list');
  const select = document.querySelector('#quality-select');
  if (!button || !list || !select) return JSON.stringify({ step: 'no-control' });
  return JSON.stringify({
    step: 'ready',
    resultHidden: document.querySelector('#result') ? document.querySelector('#result').hidden : null,
    toasts: (window.__zanzelToasts || []).slice(-3),
    options: select.options.length,
    items: list.querySelectorAll('.dd-item').length,
    label: (button.querySelector('.dd-label') || {}).textContent || '',
    disabled: button.disabled,
    listHidden: list.hidden
  });
})()";

        var state = "";
        for (var i = 0; i < 180; i++)
        {
            state = Unquote(await web.ExecuteScriptAsync(probe));
            if (state.Contains("\"items\":") && !state.Contains("\"items\":0")) break;
            await Task.Delay(500);
        }
        if (!state.Contains("ready")) return state;

        // 3. Click the control the way a person does, then look at what is on screen.
        var centreJson = await web.ExecuteScriptAsync(
            "(function(){const b=document.querySelector('#quality-btn');const r=b.getBoundingClientRect();return JSON.stringify([Math.round(r.left+r.width/2),Math.round(r.top+r.height/2)]);})()");
        var point = Unquote(centreJson).Trim('[', ']').Split(',');
        if (point.Length == 2 && int.TryParse(point[0], out var px) && int.TryParse(point[1], out var py))
        {
            foreach (var kind in new[] { "mousePressed", "mouseReleased" })
            {
                await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                    "{\"type\":\"" + kind + "\",\"x\":" + px + ",\"y\":" + py + ",\"button\":\"left\",\"clickCount\":1}");
            }
        }
        await Task.Delay(300);
        var opened = Unquote(await web.ExecuteScriptAsync(@"
(function () {
  const list = document.querySelector('#quality-list');
  const button = document.querySelector('#quality-btn');
  const r = list.getBoundingClientRect();
  const cx = Math.round(r.left + Math.min(r.width / 2, 40));
  const cy = Math.round(r.top + 14);
  const top = document.elementFromPoint(cx, cy);
  return JSON.stringify({
    listHidden: list.hidden,
    listRect: [Math.round(r.left), Math.round(r.top), Math.round(r.width), Math.round(r.height)],
    listOnTop: !!(top && list.contains(top)),
    expanded: button.getAttribute('aria-expanded')
  });
})()"));

        // 4. Choose the second quality, which is what a person came to do.
        await web.ExecuteScriptAsync(@"
(function () {
  const list = document.querySelector('#quality-list');
  const items = list.querySelectorAll('.dd-item');
  if (items.length > 1) items[1].click();
  return 'chosen';
})()");
        await Task.Delay(300);
        var chosen = Unquote(await web.ExecuteScriptAsync(@"
(function () {
  const select = document.querySelector('#quality-select');
  const button = document.querySelector('#quality-btn');
  const list = document.querySelector('#quality-list');
  return JSON.stringify({
    value: select.value,
    label: (button.querySelector('.dd-label') || {}).textContent || '',
    listHiddenAfterPick: list.hidden
  });
})()"));

        return state.TrimEnd('}') + ",\"opened\":" + opened + ",\"chosen\":" + chosen + "}";
    }


    /// <summary>
    /// Opens a podcast feed, which is the only playlist this machine can reach, and checks what the
    /// window shows about it: a length and a size for each row, totals above the list, and an action
    /// bar that appears once something is picked.
    /// </summary>
    private static async Task<string> RunPlaylistSelfTest(Microsoft.Web.WebView2.WinForms.WebView2 web)
    {
        static string Unquote(string? json) => (json ?? "").Trim().Trim('"').Replace("\\\"", "\"");

        await web.ExecuteScriptAsync(@"
(function () {
  const url = document.querySelector('#url-input');
  if (!url) return 'no-input';
  url.value = 'https://feeds.simplecast.com/54nAGcIl';
  url.dispatchEvent(new Event('input', { bubbles: true }));
  document.querySelector('#inspect-btn').click();
  return 'clicked';
})()");

        const string probe = @"
(function () {
  const rows = document.querySelectorAll('#entries .entry');
  const totals = document.querySelector('#playlist-totals');
  return JSON.stringify({
    rows: rows.length,
    withDuration: Array.from(rows).filter((r) => { const d = r.querySelector('.dur'); return d && d.textContent.trim() && d.textContent.trim() !== '—'; }).length,
    withSize: Array.from(rows).filter((r) => { const s = r.querySelector('.size'); return s && s.textContent.trim() && s.textContent.trim() !== '—'; }).length,
    withThumb: Array.from(rows).filter((r) => r.querySelector('img.entry-thumb')).length,
    totals: totals && !totals.hidden ? totals.textContent.trim() : '',
    barHiddenBefore: document.querySelector('#selection-bar') ? document.querySelector('#selection-bar').hidden : null
  });
})()";

        var state = "";
        for (var i = 0; i < 180; i++)
        {
            state = Unquote(await web.ExecuteScriptAsync(probe));
            if (state.Contains("\"rows\":") && !state.Contains("\"rows\":0")) break;
            await Task.Delay(500);
        }
        // The rows and the action bar live in the "selected items only" mode, which is the mode a
        // person uses when they care about individual items.
        await web.ExecuteScriptAsync(
            "(function(){const b=document.querySelector('#playlist-mode [data-pmode=\"items\"]'); if(b) b.click(); return 'items';})()");
        await Task.Delay(400);
        state = Unquote(await web.ExecuteScriptAsync(probe));
        if (!state.Contains("\"rows\":") || state.Contains("\"rows\":0")) return state;

        // Pick one row the way a person does, then read the bar.
        var after = Unquote(await web.ExecuteScriptAsync(@"
(function () {
  const first = document.querySelector('#entries .entry input[type=checkbox]');
  if (first) { first.click(); }
  const bar = document.querySelector('#selection-bar');
  const count = document.querySelector('#selection-count');
  const selectedRows = document.querySelectorAll('#entries .entry.picked').length;
  return JSON.stringify({
    barHiddenAfterPick: bar ? bar.hidden : null,
    count: count ? count.textContent.trim() : '',
    selectedRows: selectedRows
  });
})()"));
        await Task.Delay(200);

        // Select all, then clear, so both buttons are proven.
        var all = Unquote(await web.ExecuteScriptAsync(@"
(function () {
  document.querySelector('#select-all-btn').click();
  const picked = document.querySelectorAll('#entries .entry.picked').length;
  document.querySelector('#select-none-btn').click();
  const afterClear = document.querySelectorAll('#entries .entry.picked').length;
  const bar = document.querySelector('#selection-bar');
  return JSON.stringify({ picked, afterClear, barHiddenAfterClear: bar ? bar.hidden : null });
})()"));

        return state.TrimEnd('}') + ",\"afterPick\":" + after + ",\"selectAll\":" + all + "}";
    }

    private static void ShowFailure(Form window, string message, Exception ex)
    {
        var detail = $"\n\nDetails: {ex.GetType().Name}, error code 0x{ex.HResult:X8}\n" +
                     $"A log of what happened is here:\n{StartupLog.Path}";
        MessageBox.Show(window, message + detail, "Zanzel", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        window.Close();
    }
}
#endif
