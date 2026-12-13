#!/usr/bin/env bash
# Builds the download package and the source zip.
#
# Package layout (nothing loose at the top level except the two obvious actions):
#   Zanzel-win-x64/
#     Install Zanzel.bat      -> desktop + start menu shortcut, then starts the app
#     Start Zanzel.bat        -> just runs the app
#     app/                    -> Zanzel.Api.exe (self-contained, trimmed) + wwwroot
#     extension/              -> the Chrome/Edge extension
#     docs/                   -> README, TESTED, LICENSE, screenshot, install-shortcut.ps1
set -e
cd "$(dirname "$0")/.."
ROOT=$(pwd)
OUT="$ROOT/release"
STAGE="$ROOT/.stage/Zanzel-win-x64"

rm -rf "$OUT" "$ROOT/.stage"
mkdir -p "$OUT" "$STAGE/app" "$STAGE/docs"

echo "icons"
python3 scripts/make-icons.py

echo "publishing the service (win-x64, self-contained, single file, trimmed)"
dotnet publish src/Zanzel.Api -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true \
  -o "$STAGE/app" -v q --nologo 2>&1 | grep -E " error " | head -5 || true

rm -f "$STAGE/app"/*.pdb "$STAGE/app/web.config" "$STAGE/app/Zanzel.Api.staticwebassets.endpoints.json"

cp "Install Zanzel.bat" "Start Zanzel.bat" "$STAGE/"
cp -r extension "$STAGE/extension"
cp README.md TESTED.md LICENSE scripts/install-shortcut.ps1 "$STAGE/docs/"
cp docs/screenshot-ar.png "$STAGE/docs/" 2>/dev/null || true

(cd "$ROOT/.stage" && zip -qr9 "$OUT/Zanzel-win-x64.zip" Zanzel-win-x64)

git archive --format=zip -o "$OUT/Zanzel-source.zip" HEAD 2>/dev/null || true

echo
echo "package:"
unzip -l "$OUT/Zanzel-win-x64.zip" | sed -n '4,40p'
echo
ls -l "$OUT"
du -sh "$STAGE"
rm -rf "$ROOT/.stage"
