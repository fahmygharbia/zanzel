# How Zanzel is built

This note is for whoever changes the code next. It explains the shape of the project, the path a
download takes from a pasted link to a file on disk, and why the pieces are cut the way they are.

## One process, two halves

Zanzel ships as a single Windows executable. When it starts it does two things at once:

- it runs an HTTP service on `127.0.0.1` on a port it picks and remembers, and
- it opens a window whose only content is a WebView2 pointed at that service.

The window is therefore a browser showing a local page. That is a deliberate choice: the interface
is plain HTML, CSS and JavaScript served from `wwwroot`, which means it can be inspected, styled and
translated without a UI framework, and the same pages can be opened in any browser for debugging.
The browser extension talks to the same service, so there is one API, not two.

Nothing listens on a network interface: the service binds to the loopback address only.

## Projects

| Project | What lives there | Why it is separate |
|---|---|---|
| `src/Zanzel.Core` | Everything that is not Windows-specific: the job model, the queue, the tools, the settings, the localization | It can be built and tested on any machine, and most of the behaviour is testable without a screen |
| `src/Zanzel.Api` | The HTTP endpoints, the JSON contracts, the window host (`DesktopHost.cs`) | The API is a thin shell over Core; the window is a Windows-only detail |
| `src/Zanzel.Tray` | A small tray launcher for the service | Somebody may want the service without the window |
| `tests/Zanzel.Tests` | Unit tests for the pure parts | Fast feedback; the Windows smoke run covers the rest |
| `extension/` | A Manifest V3 extension | It is shipped as files, not compiled into the app |
| `installer/`, `scripts/` | The MSI definition and the build scripts | Packaging is not application logic |

## The layers, from the outside in

**Endpoints** (`Program.cs`). Each endpoint is a few lines: read the request, call one service
method, map a `ZanzelException` to an error payload. No endpoint contains a download rule.

**Services** (`src/Zanzel.Core/Services`). Each one owns one thing:

- `JobService` turns a request into `DownloadJob` objects. It is the only place that validates what a
  caller asked for (a URL, a segment, how many playlist items).
- `JobQueue` decides what runs when: concurrency, pause, resume, retry, cancellation.
- `JobRunner` runs exactly one job: pick the tool, run it, follow its progress, then hand the result
  to ffmpeg if the job asks for compression, and finally record the file.
- `YtDlpArguments` builds yt-dlp command lines. Every flag Zanzel passes is here.
- `YtDlpOutput` reads yt-dlp back: its JSON, its progress lines, its error text. Nothing in it starts
  a process, so every rule is testable against a captured string.
- `YtDlpService` runs the metadata probe and keeps the inspect cache.
- `FfmpegService` probes, trims and compresses media.
- `DirectDownloader` fetches plain files (an image, a PDF, a zip) with `HttpClient`.
- `ToolLocator` finds `yt-dlp`, `ffmpeg` and `ffprobe`, bundled first.
- `ProcessRunner` starts a process, streams its output and kills the whole tree on cancel.
- `JobStore` saves and loads jobs so a restart does not lose the queue.
- `SettingsStore` holds the user's settings and keeps them valid.
- `AppPaths` is the only place that knows where anything lives on disk.
- `FileCategory` is the only place that decides which folder a file belongs in.
- `Localizer` loads the four language files.
- `StartupLog` writes the plain-text log next to the data. The app has no console, so this file is
  the only evidence when something goes wrong on a machine we cannot see.

**Models** (`src/Zanzel.Core/Models`). Plain data plus the vocabulary enums. `DownloadJob` is the
unit everything else moves around.

## The path of one download

1. A link is pasted in the window and `POST /api/inspect` is called.
2. `YtDlpService.InspectAsync` asks `YtDlpService`'s probe (`YtDlpArguments` builds the command,
   `YtDlpOutput.ParseJson` reads the answer) and caches the result. A plain file link skips yt-dlp and
   is answered by `DirectDownloader`'s header check instead. A podcast feed is read by `FeedReader`.
3. The window shows what came back: title, formats, playlist rows. Nothing has been written yet.
4. The person presses Download. `POST /api/jobs` goes to `JobService.Create`, which validates the
   request and builds one `DownloadJob` per file, with the category already decided by `FileCategory`.
5. `JobQueue.EnqueueMany` puts them in line and starts as many as the concurrency setting allows.
6. `JobRunner.RunAsync` runs one job: `YtDlpArguments.BuildDownloadArgs` builds the command line,
   `ProcessRunner` runs it, and each output line goes through `YtDlpOutput` — the progress template
   updates the bar, the file marker records the finished path, and a non-zero exit becomes a typed
   `ZanzelException` with a `JobErrorCode` the window can translate.
7. If the job asked for compression, `FfmpegService.CompressAsync` re-encodes and the original is
   kept or replaced according to the result.
8. The file lands in `AppPaths`' download folder, under the folder `FileCategory` chose. `JobStore`
   saves the job with its path and size.
9. The window polls `GET /api/jobs`, sees `done` or `error`, and shows the result. A failure scrolls
   itself into view with the tool's own words under the short reason.

## Rules the code follows

**The vocabulary is types, not strings.** Job status, job stage, failure code, audio format and
compression level are enums. Their member names are exactly the strings that travel over the API and
sit in saved files, so the wire format never changed when they were introduced. Anything arriving
from a request or an old file goes through `Vocabulary.Parse*`, which falls back to a default
instead of throwing: a bad value must not stop the app.

**One place for each decision.** Paths in `AppPaths`. Categories in `FileCategory`. Tool flags in
`YtDlpArguments`. Tool output in `YtDlpOutput`. If a rule is needed in two places, it moves into one
of these instead of being copied.

**Errors are values, not strings.** Anything that can go wrong throws `ZanzelException` with a
`JobErrorCode`. The window translates the code and shows the tool's own line underneath.

**No ceremony.** There is no repository-per-table, no mediator, no abstraction with a single
implementation. Interfaces exist where a second implementation is plausible (`FeedReader` next to
yt-dlp) or where the tests need to stand in for the clock or the network. Anything else is a class.

**Tests are honest.** The unit tests cover the pure parts: argument building, output parsing,
category choice, file-name cleaning, settings round-trip, the queue's state machine. The Windows
smoke run covers what cannot be tested on a build machine: a real window, a real download, a real
merge, a real failure. `TESTED.md` says which is which and never claims more than it ran.

## Adding something

- A new setting: add it to `AppSettingsModel` with a default, validate it in `SettingsStore.Normalize`,
  expose it in `SettingsDto`, add the field to the window, and add the strings to all four language
  files.
- A new download option: add the field to `DownloadJob` and `CreateJobsRequest`, read it in
  `JobService.Create`, and use it in `YtDlpArguments` (or `FfmpegService` if it is post-processing).
- A new file type: teach `FileCategory` the extension or the content type. Nothing else needs to know.
- A new language: add `i18n/<code>.json` with the same keys as `en.json`, and the picker finds it.
  A test checks that every language has the same keys as English.
- A new endpoint: keep it thin. Validation belongs in a service, not in the endpoint.

## What this project deliberately is not

No database (a JSON file holds the queue). No plugin system. No background Windows service. No
telemetry. No network access except the download the person asked for.
