# Third-party components in Zanzel

Zanzel's own source code is MIT licensed (see `LICENSE`). The Windows installer also
carries the programs Zanzel uses to download and convert files. They live inside the
application folder, in `app\bin`, and Zanzel runs them as separate programs from there.
Nothing is installed on the system, nothing is added to PATH.

| Component | Files | Version in this release | License | Source |
|---|---|---|---|---|
| yt-dlp | `yt-dlp.exe` | 2026.12.12 | Unlicense (public domain) | https://github.com/yt-dlp/yt-dlp |
| FFmpeg | `ffmpeg.exe`, `ffprobe.exe`, `avcodec-63.dll`, `avfilter-12.dll`, `avformat-63.dll`, `avutil-61.dll`, `swresample-7.dll`, `swscale-10.dll` | BtbN FFmpeg-Builds, `master-latest`, `win64-lgpl-shared`, downloaded 2026-12-13 | LGPL v3 (full text in `bin\FFMPEG-LICENSE.txt`) | https://github.com/BtbN/FFmpeg-Builds and https://ffmpeg.org |
| .NET runtime | inside `Zanzel.Api.exe` (self-contained build) | 10.0 | MIT | https://github.com/dotnet/runtime |
| Microsoft Edge WebView2 SDK | inside `Zanzel.Api.exe` | 1.0.4370.26 | Microsoft's WebView2 SDK license, a BSD-style license | https://learn.microsoft.com/microsoft-edge/webview2/ |

## Why these choices

- **LGPL FFmpeg, not the GPL build.** Zanzel does not link against FFmpeg; it starts
  `ffmpeg.exe` and `ffprobe.exe` as separate processes. Even so, shipping an LGPL build
  keeps the distributed package free of GPL-only code and leaves Zanzel's own MIT license
  untouched. The LGPL build has no libx264, so the compression feature encodes VP9 into
  `.webm` instead of H.264 into `.mp4`; Zanzel detects which encoders the FFmpeg in front
  of it actually has and picks accordingly.
- **The WebView2 runtime is not redistributed.** It ships as part of Windows 10 and 11.
  Zanzel only uses the SDK to host its own window.

## Checksums of the exact binaries in this release

```
4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6  bin/yt-dlp.exe
e448429bd8c2a8e66b1622d3f8ec481ab9564a36b20933fe076de47706cc8c73  bin/ffmpeg.exe
444e4cc2863c2184fbd5274db36aa959ed967c444baa2e66a82de9c435acb670  bin/ffprobe.exe
```

`scripts/fetch-tools.sh` downloads exactly these components when building from source, so a
rebuild from a clean checkout carries the same set.
