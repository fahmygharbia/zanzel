# Third-party components shipped with Zanzel

Zanzel's own code is MIT (see LICENSE). The Windows package also carries two programs
that do the actual downloading and converting. They are copied into the app folder at
`bin/`, and Zanzel resolves them there first, before anything on PATH.

| Component | Version in this build | License | Where the source is |
|---|---|---|---|
| yt-dlp (`bin/yt-dlp.exe`) | latest release at build time (23,676,803 bytes) | Unlicense (public domain) | https://github.com/yt-dlp/yt-dlp |
| FFmpeg (`bin/ffmpeg.exe`, `bin/ffprobe.exe` and the `av*.dll` files beside them) | BtbN win64 GPL shared build, master-latest at build time | GPL v3 | https://github.com/BtbN/FFmpeg-Builds , https://ffmpeg.org |

Because the FFmpeg build is GPL, redistributing this package means the GPL applies to
those binaries: the license text is in `bin/FFMPEG-LICENSE.txt`, and the complete
corresponding source is available from the links above. Zanzel itself does not link
against FFmpeg; it runs it as a separate program.
