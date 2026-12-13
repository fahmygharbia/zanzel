<p align="center">
  <b>English</b> ·
  <a href="THIRD-PARTY.ar.md">العربية</a> ·
  <a href="THIRD-PARTY.es.md">Español</a> ·
  <a href="THIRD-PARTY.fr.md">Français</a>
</p>

# Third-party components in Zanzel

Zanzel's own source code is MIT licensed (see `LICENSE`). The Windows installer also
carries the programs Zanzel uses to download and convert files. They live inside the
application folder, in `app\bin`, and Zanzel starts them as separate programs from there.
Nothing is installed on the system and nothing is added to PATH.

| Component | Files | Version in this release | License | Source |
|---|---|---|---|---|
| yt-dlp | `yt-dlp.exe` | 2026.12.12 | Unlicense (public domain) | https://github.com/yt-dlp/yt-dlp |
| FFmpeg | `ffmpeg.exe`, `ffprobe.exe`, `avcodec-63.dll`, `avfilter-12.dll`, `avformat-63.dll`, `avutil-61.dll`, `swresample-7.dll`, `swscale-10.dll` | BtbN FFmpeg-Builds, `master-latest`, `win64-gpl-shared`, downloaded 2026-12-13 | **GPL v3** (full text in `licenses/FFMPEG-GPL-LICENSE.txt`) | https://github.com/BtbN/FFmpeg-Builds and https://ffmpeg.org |
| .NET runtime | inside `Zanzel.Api.exe` (self-contained build) | 10.0 | MIT | https://github.com/dotnet/runtime |
| Microsoft Edge WebView2 SDK | inside `Zanzel.Api.exe` | 1.0.4370.26 | Microsoft's WebView2 SDK license, a BSD-style license | https://learn.microsoft.com/microsoft-edge/webview2/ |

## FFmpeg: the GPL build, and what that means here

Zanzel does not link against FFmpeg and contains none of its code. It starts
`ffmpeg.exe` and `ffprobe.exe` as separate programs, unmodified, from their own folder.
The package is therefore an aggregate of independent programs, and Zanzel's own MIT
license is unaffected: nothing in Zanzel's source becomes GPL.

The FFmpeg binaries themselves stay under GPL v3. Their obligations are met by:

- shipping the complete license text in `licenses/FFMPEG-GPL-LICENSE.txt`;
- stating the exact build above, with the exact upstream releases it comes from;
- **a written offer**: the corresponding source for these binaries is published by
  BtbN FFmpeg-Builds at https://github.com/BtbN/FFmpeg-Builds (build scripts and patches)
  and by FFmpeg at https://ffmpeg.org/download.html, and any recipient who asks can be
  given the source of the exact revision used, at no charge, by writing to the maintainer
  listed in `LICENSE`.

The GPL build is the one that carries libx264, which is why compressed videos come out as
MP4 with H.264. Zanzel detects the encoders the FFmpeg in front of it actually has: libx264
when present, otherwise VP9 into `.webm`, otherwise MPEG-4. With the FFmpeg shipped in this
package, it is libx264.

## The WebView2 runtime

It ships as part of Windows 10 and 11 and is not redistributed here. Zanzel only uses the
SDK to host its own window.

## Checksums of the exact binaries in this release

```
4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6  bin/yt-dlp.exe
b42aa1decdd8727266e2337aa2bba89de64356e2ab8a3571c899732dc6a6ed4f  bin/ffmpeg.exe
bbbd289c4f3b9d870a9360837e09326cf2362a0730213d05acc2680759d339fb  bin/ffprobe.exe
```

`scripts/fetch-tools.sh` downloads exactly these components when building from source, so a
rebuild from a clean checkout carries the same set.
