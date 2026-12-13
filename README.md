<p align="center">
  <b>English</b> ·
  <a href="README.ar.md">العربية</a> ·
  <a href="README.es.md">Español</a> ·
  <a href="README.fr.md">Français</a>
</p>

# Zanzel

**English** · [العربية](README.ar.md) · [Español](README.es.md) · [Français](README.fr.md)

A downloader for Windows that takes any public link — video, audio, image, document, archive,
installer — downloads it, and files it into a folder for its type. It runs entirely on your
machine: a local service on `127.0.0.1`, a window of its own, and a Chrome/Edge extension.
Nothing is sent to any server of ours, because there is none.

![The Zanzel window, light](docs/screenshots/app-en-light.png)

![The Zanzel window, dark](docs/screenshots/app-en-dark.png)

## Download

- **Latest release:** [github.com/fahmygharbia/zanzel/releases/latest](https://github.com/fahmygharbia/zanzel/releases/latest) — what this version is, what changed, and the installer at the end of the page.
- **All versions:** [github.com/fahmygharbia/zanzel/releases](https://github.com/fahmygharbia/zanzel/releases)
- **The file itself:** [Zanzel-1.0.0-x64.msi](https://github.com/fahmygharbia/zanzel/releases/latest/download/Zanzel-1.0.0-x64.msi) — about 159 MB, Windows 10 or 11, 64-bit.

You do not need to clone anything or build anything to use Zanzel.

## Install on Windows

1. Download **`Zanzel-Setup-1.0.0-x64.msi`** and double-click it.
2. Windows may warn first: "Windows protected your PC". Choose **More info**, then
   **Run anyway**. That is because the file is not signed with a code-signing certificate
   yet, not because of anything in the app.
3. The installer puts Zanzel in `C:\Program Files\Zanzel`, adds a **Zanzel** shortcut to the
   Desktop and the Start menu, and registers itself in **Add or remove programs**.

Then there is nothing to configure: click the shortcut, a normal window opens, paste a link,
press **Inspect**, choose what you want, and add it to the downloads. The window has a tray
icon with **Exit**.

### Uninstall

**Settings → Apps → Installed apps → Zanzel → Uninstall** (or *Add or remove programs*). It
removes the program, the shortcuts and its entry in the list, and leaves your downloaded
files exactly where they are.

### Browser extension (optional)

The app has an **Extension** tab that does the first three steps for you: it finds Chrome, Edge or
Brave, opens that browser's extensions page, shows the folder to pick and copies it, and turns from
"Not connected yet" to "Connected" only after the extension has actually called the app.

1. Open `chrome://extensions` (or `edge://extensions`).
2. Turn on **Developer mode**.
3. Choose **Load unpacked** and pick `C:\Program Files\Zanzel\extension`.
4. A **Download** button appears on pages that have a video.

The extension only talks to Zanzel on `127.0.0.1`. It never contacts the internet.

### Nothing else to install

`ffmpeg`, `ffprobe` and `yt-dlp` ship **inside the app**, in its `bin` folder, and Zanzel looks
there before anywhere else on the machine. No winget, no Python, no separate setup step.

### What is new in 1.0.2

- A failed download now shows the downloader's own reason, with a **Copy** button, instead of a
  generic failure.
- The file name is shown before the download starts and can be edited; a line under it says what
  was changed and why.
- The quality control is drawn by Zanzel, so it opens when clicked and is the same size in every
  language.
- Playlist rows show a thumbnail, the item's length and a size estimate; totals sit above the list,
  and a bar with **Select all**, **Clear** and **Download selected** appears once you pick something.
- A new **Extension** tab walks through installing the browser button and shows whether it is
  connected.

## What it does

- Any public link: video, audio, image, document, archive, application. Zanzel detects the
  type and files it into `Video`, `Audio`, `Images`, `Documents`, `Applications` or `Other`.
- Video and audio: pick a quality, a segment by minute and second, audio only, or subtitles by
  language name.
- Playlists: inspect the list, choose single items, or take the whole thing.
- Pause and resume, including across a restart; retry a failed job; cancel a running one.
- Compress after download: video becomes MP4/H.264, audio becomes MP3 or AAC.
- Schedule a download for a later time; limit the speed; run several at once.
- Watch the clipboard, and show a notification when a download finishes.
- Four languages: Arabic, English, Spanish, French. Theme and timezone follow the system.

## Size

| File | Size | What you need |
|---|---|---|
| `Zanzel-Setup-1.0.0-x64.msi` | **about 159 MB** | nothing: one file, double-click |
| portable folder build | about the same unpacked | nothing |

Nearly all of that is FFmpeg and the .NET runtime inside the app, so the user installs nothing
else. The bundled components are listed in [THIRD-PARTY.md](THIRD-PARTY.md).

## Build from source

You need the .NET 10 SDK, and on Linux or macOS also `wixl` (from `msitools`) if you want the
installer.

```bash
git clone https://github.com/fahmygharbia/zanzel
cd zanzel
scripts/fetch-tools.sh            # downloads yt-dlp and the FFmpeg build into src/Zanzel.Api/tools-win
scripts/package.sh                # icons -> publish (win-x64, self-contained) -> portable zip -> MSI
```

Run it from source while developing:

```bash
dotnet run --project src/Zanzel.Api      # serves http://127.0.0.1:8731
./start-zanzel.sh                        # same, and opens the browser
```

The Windows window is a WebView2 host, so it only exists in the Windows build; on other
systems the UI is the same page in a browser.

### The installer

```bash
python3 scripts/make-installer.py          # writes installer/Zanzel.wxs from the published folder
wixl -a x64 -o release/Zanzel-1.0.0-x64.msi installer/Zanzel.wxs
```

`installer/Zanzel.wxs` is WiX v3 syntax, so it also builds on Windows with WiX 3.14. WiX 4 and
later cannot build an MSI on Linux at all: they call the Windows installer API.

## Tests

```bash
dotnet test                                  # 131 unit tests
python3 scripts/e2e-test.py                  # live checks against a running service
```

`.github/workflows/windows-smoke.yml` runs the real thing on a Windows runner: it starts the
app, requires a window titled Zanzel, screenshots it, exercises the API, and downloads a real
file into its category folder. [TESTED.md](TESTED.md) records what was checked and what still
needs a person in front of a Windows machine.

## Privacy

No account, no telemetry, no analytics, no crash reporting, no server of ours. Read
[PRIVACY.md](PRIVACY.md).

## License

Zanzel's own code is **MIT** ([LICENSE](LICENSE)). The bundled components keep their own
licenses; [THIRD-PARTY.md](THIRD-PARTY.md) names every one, its version, its license and where
its source is published.

## Documents

Every document that a person reads has the four languages, with the language bar at the top of each:
the README, [what was tested](TESTED.md), [privacy](PRIVACY.md) and [third-party components](THIRD-PARTY.md).

How the code is built is written for developers, in English: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Repository layout

```
src/Zanzel.Api        the local service, the web UI and the Windows window
src/Zanzel.Core       downloads, ffmpeg, yt-dlp, settings, localization
src/Zanzel.Tray       a small tray app, built from source
extension/            the Chrome/Edge extension
installer/            WiX source for the MSI
scripts/              packaging, installer generation, live tests, Windows smoke test
tests/                unit tests
docs/                 screenshots and the signing application draft
```
