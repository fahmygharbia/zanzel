#if ZANZEL_DESKTOP
using Zanzel.Api;
#endif
using System.Text.Json;
using System.Text.Json.Serialization;
using Zanzel.Core.Localization;
using Zanzel.Core.Models;
using Zanzel.Core.Services;

var port = 8731;
if (int.TryParse(Environment.GetEnvironmentVariable("ZANZEL_PORT"), out var configuredPort) && configuredPort is > 1024 and < 65536)
    port = configuredPort;

// Nothing to configure before the first click: if the usual port is taken, take the next
// free one, and if every candidate is busy let the OS hand us any free port.
port = FindFreePort(port);

StartupLog.Hook();
StartupLog.Write($"start: pid {Environment.ProcessId}, {Environment.OSVersion}, port {port}, " +
                 $"data {AppPaths.DataDir}, log {StartupLog.Path}");

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    // Source-generated metadata: the shipped build is trimmed, and trimming removes the
    // reflection System.Text.Json would otherwise use.
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, ZanzelJsonContext.Default);
});

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .SetIsOriginAllowed(origin =>
        origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase) ||
        origin.StartsWith("moz-extension://", StringComparison.OrdinalIgnoreCase) ||
        origin.Equals($"http://127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase) ||
        origin.Equals($"http://localhost:{port}", StringComparison.OrdinalIgnoreCase))
    .AllowAnyHeader()
    .AllowAnyMethod()));

builder.Services.AddSingleton<SettingsStore>();
builder.Services.AddSingleton<ToolLocator>();
builder.Services.AddSingleton<InspectCache>();
builder.Services.AddSingleton<FeedReader>();
builder.Services.AddSingleton<YtDlpService>();
builder.Services.AddSingleton<YtDlpArguments>();
builder.Services.AddSingleton<FfmpegService>();
builder.Services.AddSingleton<DirectDownloader>();
builder.Services.AddSingleton<JobStore>();
builder.Services.AddSingleton<JobService>();
builder.Services.AddSingleton<JobRunner>();
builder.Services.AddSingleton<JobQueue>();
builder.Services.AddSingleton<Localizer>();

var app = builder.Build();

app.UseCors();

// The service only answers to the loopback name it was started with. This also blocks
// DNS-rebinding tricks where a web page points its own domain at 127.0.0.1.
app.Use(async (context, next) =>
{
    var host = context.Request.Host.Host;
    if (!(host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
          host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
          host.Equals("::1", StringComparison.OrdinalIgnoreCase) ||
          host.Equals("[::1]", StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(
            ApiError.Create("bad_host", "This service only accepts local requests."),
            ZanzelJsonContext.Default.ApiError);
        return;
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();

var localizer = app.Services.GetRequiredService<Localizer>();
var tools = app.Services.GetRequiredService<ToolLocator>();
var settings = app.Services.GetRequiredService<SettingsStore>();
var queue = app.Services.GetRequiredService<JobQueue>();
var jobs = app.Services.GetRequiredService<JobService>();
var ytdlp = app.Services.GetRequiredService<YtDlpService>();

queue.Start();

// Version strings are cached per executable path, so the check is cheap on every poll
// and still notices a newly installed tool.
var versionCache = new System.Collections.Concurrent.ConcurrentDictionary<string, string?>();

async Task<string?> VersionOf(string? path)
{
    if (string.IsNullOrEmpty(path)) return null;
    if (versionCache.TryGetValue(path, out var cached)) return cached;
    var value = await tools.VersionAsync(path);
    versionCache[path] = value;
    return value;
}

app.MapGet("/api/health", async () =>
{
    tools.Refresh();
    var ytDlpVersion = await VersionOf(tools.YtDlp);
    var ffmpegVersion = await VersionOf(tools.Ffmpeg);
    var current = settings.Current;
    return new HealthDto
    {
        Ok = true,
        Version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0",
        Port = port,
        DataDir = AppPaths.DataDir,
        ProjectFolder = current.ProjectFolder,
        YtDlpPath = tools.YtDlp,
        FfmpegPath = tools.Ffmpeg,
        FfprobePath = tools.Ffprobe,
        YtDlpVersion = ytDlpVersion,
        FfmpegVersion = ffmpegVersion,
        MissingTools = tools.MissingTools(),
        JsRuntime = tools.JsRuntime,
        Platforms = new List<string> { "YouTube", "Vimeo", "Dailymotion", "SoundCloud", "Twitch", "archive.org", "podcasts (RSS)" },
        ActiveJobs = queue.ActiveCount,
        QueuedJobs = queue.QueuedCount,
        PausedJobs = queue.PausedCount
    };
});

app.MapGet("/api/i18n", () => localizer.Available());
app.MapGet("/api/i18n/{lang}", (string lang) => localizer.Get(lang));

app.MapPost("/api/inspect", async (InspectRequest request, CancellationToken ct) =>
{
    try
    {
        var info = await ytdlp.InspectAsync(request.Url, ct);
        return Results.Ok(info);
    }
    catch (ZanzelException ex)
    {
        StartupLog.Write($"inspect failed for {request.Url}: {ex.Message}");
        return Fail(ex);
    }
    catch (OperationCanceledException)
    {
        return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
    }
    catch (Exception ex)
    {
        StartupLog.Write($"inspect failed for {request.Url}: {ex}");
        return Fail500(ex);
    }
});

app.MapPost("/api/jobs", (CreateJobsRequest request) =>
{
    try
    {
        var created = jobs.Create(request);
        queue.EnqueueMany(created);
        return Results.Ok(new JobsResponse { Jobs = created });
    }
    catch (ZanzelException ex)
    {
        return Fail(ex);
    }
    catch (Exception ex)
    {
        return Fail500(ex);
    }
});

app.MapGet("/api/jobs", () => Results.Ok(new JobsResponse { Jobs = queue.Snapshot().ToList() }));

app.MapGet("/api/jobs/{id}", (string id) =>
{
    var job = queue.Get(id);
    return job is null
        ? Results.Json(ApiError.Create("not_found", "No such job."), Json.ApiOptions, "application/json", 404)
        : Results.Ok(job);
});

app.MapPost("/api/jobs/{id}/cancel", (string id) =>
{
    var job = queue.Get(id);
    if (job is null) return Results.Json(ApiError.Create("not_found", "No such job."), Json.ApiOptions, "application/json", 404);
    queue.Cancel(id);
    return Results.Ok(queue.Get(id));
});

app.MapPost("/api/jobs/{id}/pause", (string id) =>
{
    var job = queue.Get(id);
    if (job is null) return Results.Json(ApiError.Create("not_found", "No such job."), Json.ApiOptions, "application/json", 404);
    queue.Pause(id);
    return Results.Ok(queue.Get(id));
});

app.MapPost("/api/jobs/{id}/resume", (string id) =>
{
    var job = queue.Resume(id);
    return job is null
        ? Results.Json(ApiError.Create("not_found", "No such job."), Json.ApiOptions, "application/json", 404)
        : Results.Ok(job);
});

app.MapPost("/api/jobs/{id}/retry", (string id) =>
{
    var job = queue.Retry(id);
    return job is null
        ? Results.Json(ApiError.Create("not_found", "No such job."), Json.ApiOptions, "application/json", 404)
        : Results.Ok(job);
});

app.MapDelete("/api/jobs/{id}", (string id) =>
{
    queue.Remove(id);
    return Results.Ok(new RemovedResponse { Removed = 1 });
});

app.MapPost("/api/jobs/clear-finished", () => Results.Ok(new RemovedResponse { Removed = queue.ClearFinished() }));

app.MapGet("/api/settings", () => settings.Current.ToDto());

app.MapPut("/api/settings", (SettingsDto dto) =>
{
    var model = settings.Current;
    model.ApplyDto(dto);
    settings.Save(model);
    tools.Refresh();
    return Results.Ok(settings.Current.ToDto());
});

app.MapPost("/api/open-folder", (OpenFolderRequest request) =>
{
    if (!string.IsNullOrWhiteSpace(request.JobId) && queue.Get(request.JobId) is { } job && !string.IsNullOrWhiteSpace(job.FilePath))
    {
        Shell.OpenFolder(Path.GetDirectoryName(job.FilePath) ?? settings.Current.ProjectFolder, job.FilePath);
        return Results.Ok(new OpenedResponse { Opened = true });
    }

    var folder = string.IsNullOrWhiteSpace(request.Path) ? settings.Current.ProjectFolder : request.Path!;
    Directory.CreateDirectory(folder);
    Shell.OpenFolder(folder);
    return Results.Ok(new OpenedResponse { Opened = true });
});

app.MapGet("/api/extension", () =>
{
    var (lastSeen, browser) = ExtensionHost.ReadState();
    return Results.Ok(new ExtensionStatusDto
    {
        Folder = ExtensionHost.Folder,
        FolderReady = ExtensionHost.FolderReady,
        Connected = lastSeen is not null,
        LastSeen = lastSeen,
        Browser = browser,
        Browsers = ExtensionHost.Browsers()
            .Select(b => new ExtensionBrowserDto { Id = b.Id, Name = b.Name, Found = b.Found })
            .ToList()
    });
});

// The extension calls this as soon as it is installed and whenever its popup opens, so the
// window can say "connected" from evidence rather than from hope.
app.MapPost("/api/extension/ping", (ExtensionPingRequest? request) =>
{
    ExtensionHost.RecordPing(request?.Browser);
    StartupLog.Write($"extension ping from {request?.Browser ?? "unknown"} {request?.Version ?? ""}".Trim());
    return Results.Ok(new ExtensionPingResponse { Ok = true, Folder = ExtensionHost.Folder });
});

app.MapPost("/api/extension/open", (ExtensionOpenRequest request) =>
    Results.Ok(new OpenedResponse { Opened = ExtensionHost.OpenExtensionsPage(request.Browser ?? "") }));

app.MapFallbackToFile("index.html");

app.Lifetime.ApplicationStopping.Register(() =>
{
    try { queue.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(4)); } catch { }
});

StartupLog.Write($"tools: yt-dlp {tools.YtDlp ?? "missing"}, ffmpeg {tools.Ffmpeg ?? "missing"}, " +
                 $"ffprobe {tools.Ffprobe ?? "missing"}");

try
{
#if ZANZEL_DESKTOP
    // The desktop build starts the service, then shows its own window instead of a tab.
    // The window gets a thread of its own, created as an STA apartment before it starts:
    // WebView2 and WinForms both need STA, and the thread this method runs on has already
    // been through the .NET host and may be MTA. Handing COM a second, different apartment
    // mode on that thread is exactly the 0x80010106 RPC_E_CHANGED_MODE failure.
    app.StartAsync().GetAwaiter().GetResult();
    var boundUrl = app.Urls.FirstOrDefault() ?? $"http://127.0.0.1:{port}";
    StartupLog.Write($"listening on {boundUrl}, starting the window thread");
    var uiThread = new Thread(() => DesktopHost.Run(app, boundUrl))
    {
        Name = "Zanzel UI",
        IsBackground = false,
    };
    uiThread.SetApartmentState(ApartmentState.STA);
    uiThread.Start();
    uiThread.Join();
#else
    StartupLog.Write($"listening on http://127.0.0.1:{port}");
    app.Run();
#endif
}
catch (IOException ex)
{
    StartupLog.Write("could not start the service", ex);
    Console.Error.WriteLine();
    Console.Error.WriteLine($"  Zanzel could not start on 127.0.0.1:{port}.");
    Console.Error.WriteLine("  It is probably already running: open http://127.0.0.1:" + port);
    Console.Error.WriteLine("  (" + ex.Message + ")");
    Environment.ExitCode = 1;
}

static IResult Fail(ZanzelException ex)
    => Results.Json(ApiError.Create(ex.CodeName, ex.Message, ex.Detail), Json.ApiOptions, "application/json", 400);

static IResult Fail500(Exception ex)
    => Results.Json(ApiError.Create("server_error", ex.Message), Json.ApiOptions, "application/json", 500);


static int FindFreePort(int preferred)
{
    for (var candidate = preferred; candidate < preferred + 20 && candidate < 65536; candidate++)
    {
        try
        {
            var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, candidate);
            probe.Start();
            probe.Stop();
            return candidate;
        }
        catch
        {
            // Taken, try the next one.
        }
    }

    return 0; // the OS picks a free port
}

public partial class Program { }
