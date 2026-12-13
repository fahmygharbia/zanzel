#!/usr/bin/env bash
# Downloads the two Windows programs Zanzel ships inside its own folder, so the app never
# depends on what happens to be installed on the machine. Run once before packaging.
set -e
cd "$(dirname "$0")/.."
DEST="src/Zanzel.Api/tools-win"
mkdir -p "$DEST"

echo "== yt-dlp =="
curl -sL -o "$DEST/yt-dlp.exe" "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe"

echo "== ffmpeg (win64 shared) =="
TMP=$(mktemp -d)
curl -sL -o "$TMP/ffmpeg.zip" "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl-shared.zip"
(cd "$TMP" && unzip -q ffmpeg.zip)
BIN=$(echo "$TMP"/ffmpeg-master-latest-win64-gpl-shared/bin)
cp "$BIN"/ffmpeg.exe "$BIN"/ffprobe.exe "$BIN"/*.dll "$DEST/"
cp "$TMP"/ffmpeg-master-latest-win64-gpl-shared/LICENSE.txt "$DEST/FFMPEG-LICENSE.txt"
rm -rf "$TMP"

ls -l "$DEST"
du -sh "$DEST"
