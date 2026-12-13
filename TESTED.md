<p align="center">
  <b>English</b> ·
  <a href="TESTED.ar.md">العربية</a> ·
  <a href="TESTED.es.md">Español</a> ·
  <a href="TESTED.fr.md">Français</a>
</p>

# Zanzel - what was tested, and what was not

Two machines do the testing. A Linux x64 machine runs the unit tests and the live end-to-end script
(.NET 10.0.405, yt-dlp 2026.10.21, ffmpeg 8.1.3). A Windows runner builds the real app, starts it and
drives it on every push. This file says which check ran where, and what nobody has run yet.

## Tested for real (each item ran end to end, files verified with ffprobe)

| # | What | Source | Result |
|---|---|---|---|
| 1 | Service starts and reports tool versions | local | `yt-dlp 2026.10.21`, `ffmpeg 8.1.3` |
| 2 | Inspect a video: title, duration, 5 renditions | HLS test stream | 1080/720/480/288/184 |
| 3 | Download a video at a chosen quality | HLS test stream | 635 s, 184p, 19.5 MB, plays |
| 4 | Cut a 30 s segment of a video | HLS test stream | 30.03 s exactly |
| 5 | Audio of a segment, extracted to MP3 | HLS test stream | 20.00 s, audio only, no video stream |
| 6 | Compression is a real re-encode | HLS test stream | 3.1 MB → 1.9 MB, still plays |
| 7 | Inspect a podcast playlist (RSS) | The Daily feed | 300 episodes with titles and durations |
| 8 | Download only 2 chosen playlist items | The Daily feed | exactly 2 jobs, exactly 2 files |
| 9 | A failing item does not stop the queue | broken URL + good job | failed with `not_found`, next job finished |
| 10 | Cancel a running download | HLS test stream | status `canceled`, process tree killed |
| 11 | Retry a failed job with one action | broken URL | back to queued, then finished |
| 12 | Pause a running download | HLS test stream | paused, 4 partial files kept |
| 13 | Resume a paused download | HLS test stream | finished, 166 MB |
| 14 | Job history after restart | local | 10 jobs listed from disk |
| 16 | The trimmed build still works | trimmed linux-x64 publish | health, i18n, inspect and a real download |
| 17 | Schedule a download for later | HLS test stream | waited as `scheduled`, then finished |
| 18 | Settings round-trip (speed, subtitles, folders, clipboard, notifications) | unit tests | saved and reloaded |
| 19 | Download a real image | gstatic.com JPG | 43 KB, filed under `Images` |
| 20 | Download a real document | pdfobject.com PDF | 18 KB, filed under `Documents` |
| 21 | Unit tests | `dotnet test` | 131 passed |

Run them yourself:

```bash
dotnet test
dotnet run --project src/Zanzel.Api &
python3 scripts/e2e-test.py
```

## What the Windows run proves

`.github/workflows/windows-smoke.yml` builds the real Windows app on a `windows-latest` runner,
starts it, finds its window, and drives it. Every check below is a line in that job's output, and a
run only counts when the job is green.

- The app starts, its window appears, the window fits inside the work area, and its left edge is
  the page's own colour (no frame strip).
- The page does not scroll sideways: checked at 1024x720, then the real window is resized to
  800x600 and 1280x800 and the page is checked again at each size.
- The service answers on its port, the bundled `yt-dlp`, `ffmpeg` and `ffprobe` are found, and
  `ffmpeg` prints its version and merges a video with an audio stream using `-c copy`.
- A real image downloads into the `Images` folder; a real HLS stream downloads at 240p into
  `Video\Generic`, and the file exists and is not empty.
- Inspecting a stream lists its formats (5 of them), which is what fills the quality list.
- **The quality control opens on a real mouse click**: the test clicks where a person clicks, the
  list is on top and open, and choosing a quality changes the value and closes the list.
- A name full of characters Windows forbids still downloads, with a cleaned name of 104 characters.
- A job that cannot work fails with a readable reason (`The site answered 404 Not Found.`), the
  failed job comes into view on its own, and the screen showing it is captured.
- The extension folder ships with the app, a browser that can load it is found, and a ping from
  the extension turns the screen from "not connected" to "connected".
- A playlist of 300 episodes shows a length and a thumbnail on every row, totals above the list,
  and an action bar that appears when a row is picked; Select all and Clear both work.
- The window is captured in English (light and dark), Arabic, Spanish and French.

The runner is the only place the exe runs. The development machine is Linux.

## Tested by hand / by reading, not by a full run

- **The four languages**: every language file loads, key sets are identical, Arabic is
  right-to-left (covered by unit tests), and the UI was checked visually in Arabic.
  Spanish and French text is translated but not reviewed by a native speaker.
- **The web UI**: rendered in headless Chrome at 1100 px and inspected: inspect panel,
  queue, statuses, translated error text. Settings and help views were checked in the DOM,
  not photographed.
- **The browser extension**: the API it calls is exercised by the Windows run, and the app shows
  "connected" only after the extension itself pings it. The extension has not been loaded into a
  real Chrome or Edge profile by a person yet. **Load it once on your machine to confirm.**
- **Playlist sizes** are estimates from the quality's bitrate and the item's length. Podcast feeds
  report no bitrate, so those rows show a length and a thumbnail but no size; the real size is only
  known once a download reads the file's headers.
- **The tray icon and single instance**: the window runs on Windows in every green run, but no
  person has clicked the tray icon or started a second copy yet.
- **Cookies-from-browser**: the argument is passed and unit-tested; it was not exercised
  against a real browser profile.

## The playlist he gave us (his own YouTube playlist)

`https://www.youtube.com/playlist?list=PLSDQgpYHlexE`

Run through the running service, not through yt-dlp directly:

- **Inspect: works.** 19 items, with titles, durations and URLs, and the playlist title
  ("إزاي تبدأ تجارة إلكترونية في مصر من الصفر", channel Ahmed Omar).
- **Download: fails.** The first item returns `errorCode: bot_check`, and yt-dlp's own text is:
  `ERROR: [youtube] dYUtegd94q4: Sign in to confirm you're not a bot. This helps protect our
  community. Use --cookies-from-browser or --cookies for the authentication.`
- yt-dlp also warns: `No supported JavaScript runtime could be found ... YouTube extraction
  without a JS runtime has been deprecated`.

So: 19 inspected, 0 downloaded, and the reason is YouTube's bot check plus a missing
JavaScript runtime, not the app. On Windows both are fixable in a minute:
`winget install DenoLand.Deno`, then Settings → Cookies from browser → Chrome or Edge while
signed in to YouTube.

## Not tested at all

- **YouTube**. YouTube blocks automated downloads from this machine with a bot check.
  Everything else in the pipeline is proven against other sources; the YouTube path is the
  one thing to verify on your own machine, and if it asks for a human check, set
  **Settings → Cookies from browser** to Chrome or Edge while signed in to YouTube.
- Sites that need a login or a paid account.
- Very large playlists (over 500 items per request are refused by design).
- Windows-specific paths (long paths, OneDrive folders, non-ASCII usernames). Filenames are
  sanitized for Windows and unit-tested, but the real Windows file system was not available.

## 1.0.0 desktop build and MSI (checked in this environment, Linux)

| Check | Result |
|---|---|
| `dotnet test` | 131 passed, 0 failed |
| Service starts and answers `/api/settings` | yes, same JSON shape as before |
| Service prints anything to the console | no, zero bytes of output |
| PE subsystem of `Zanzel.Api.exe` | 2 (Windows GUI), so no console window can attach |
| MSI builds from `installer/Zanzel.wxs` | yes, 164,426,752 bytes |
| MSI file table | 42 files |
| Payload extracted from the MSI, compared byte for byte | all 42 identical, including `app/bin/ffmpeg.exe`, `app/bin/ffprobe.exe`, `app/bin/yt-dlp.exe` |
| Shortcut table | Desktop + Start menu, both `[APPDIR]Zanzel.Api.exe`, icon `ZanzelIcon`, working dir `APPDIR` |
| Icon table and icon stream | `ZanzelIcon` resolves to the embedded stream |
| Directory table | `ProgramFiles64Folder\Zanzel` with `app`, `app\bin`, `app\wwwroot`, `extension`, `docs` |
| Upgrade and uninstall | `Upgrade` rows for newer and older versions, `RemoveExistingProducts` at 1401, full uninstall sequence |
| Tool resolution order | `ToolLocator` searches `AppPaths.BinDir` (the app's own `bin`) then the app folder, before PATH |

Not checked here, because it needs a Windows machine: the window actually opening, WebView2
loading the UI, the tray icon, single instance, `msiexec` installing, the shortcuts appearing,
the Add or Remove Programs entry, uninstall, and ffmpeg/yt-dlp executing from `app/bin`.

### 1.0.0 fix: the window on its own STA thread

The first Windows run failed with `0x80010106 RPC_E_CHANGED_MODE`: the WebView2 environment
was created on the process's main thread, which the .NET host had already put in an MTA
apartment, and COM refuses to change the apartment mode of a thread that already has one.

What changed, and how it is proven without a Windows machine:

| Claim | Evidence in the source |
|---|---|
| The window never touches the process's main thread | `DesktopHost.Run` has exactly one call site: the lambda of `new Thread(...)` in `Program.cs` |
| That thread is STA before it starts | `uiThread.SetApartmentState(ApartmentState.STA);` runs before `uiThread.Start();` |
| A wrong apartment fails loudly instead of surfacing as a COM error | `Run` reads `Thread.CurrentThread.GetApartmentState()` and throws if it is not `STA` |
| Zanzel never sets an apartment itself | no `CoInitialize` or `CoInitializeEx` call anywhere in `src/` |
| A missing runtime is reported only when it is missing | `catch (WebView2RuntimeNotFoundException)` is the only path to that message |
| Every other failure shows its own truth | the general handler shows `ex.Message` and `ex.GetType().Name` with `0x{HResult:X8}` |

Still needs a Windows machine: that the window actually appears, that WebView2 loads the UI,
the tray icon, and single instance. The apartment setup is proven by construction, not by
execution.

## Windows smoke test in CI

`scripts/smoke-windows.ps1` plus `.github/workflows/windows-smoke.yml` run the real thing on a
`windows-latest` runner, which is the only place the exe, WinForms and WebView2 can execute:

| Step | What it proves |
|---|---|
| start `Zanzel.Api.exe` | the GUI binary starts at all |
| read the port from the app's own log, call `/api/health` | the service came up and picked a port |
| process still alive after startup | it did not exit on its own |
| enumerate top-level windows, require one titled `Zanzel` | the window really appears, not just the process |
| screenshot that window (`PrintWindow`, PW_RENDERFULLCONTENT) | the UI inside WebView2 rendered; uploaded as an artifact |
| `GET /api/health`, `GET`/`PUT /api/settings`, no missing tools | the API works and the bundled binaries were found |
| one real download of a public image, then check `\Images\` | the pipeline works end to end on Windows |
| upload `window.png`, `zanzel.log`, `checks.json` | evidence survives even when the job fails |

The job fails if the window does not appear, if the process dies, or if the download does not
land in its category folder. Checked here before handing it over: the YAML parses, and every
PowerShell block parses cleanly with the PowerShell 7 parser (`PARSE OK`, no syntax errors).
What cannot be checked here is the run itself: no Windows, no wine, so the first real execution
is the first CI run.

## Startup log

`%LOCALAPPDATA%\Zanzel\zanzel.log` (or `$ZANZEL_DATA/zanzel.log`) now records, with timestamps:
the start line with pid, OS and chosen port; the tools that were resolved; the address the
service listens on; the window thread's apartment; WebView2 creation and navigation; and every
failure with its exception type and HRESULT. Unhandled exceptions and unobserved task
exceptions are recorded too. Verified on Linux: a run produced the start, tools and listening
lines in the file.
