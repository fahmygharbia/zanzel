#!/usr/bin/env bash
# Builds everything a person downloads:
#   release/Zanzel-1.0.0-x64.msi   the installer (one thing to double-click)
#   release/Zanzel-win-x64.zip     the portable folder, for anyone who prefers it
#   release/Zanzel-source.zip      the repository, to push to GitHub
set -e
cd "$(dirname "$0")/.."
ROOT=$(pwd)
OUT="$ROOT/release"
PAYLOAD="$OUT/payload"

export DOTNET_ROOT=${DOTNET_ROOT:-$HOME/.dotnet}
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"

rm -rf "$OUT" "$ROOT/.stage"
mkdir -p "$OUT" "$PAYLOAD/app" "$PAYLOAD/docs"

echo "== icons =="
python3 scripts/make-icons.py

echo "== publish (win-x64, self-contained, single file, trimmed) =="
dotnet publish src/Zanzel.Api -c Release -f net10.0-windows -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -o "$PAYLOAD/app" -v q --nologo 2>&1 | grep -E " error " | head -5 || true

# ffmpeg and yt-dlp travel inside the app folder: the app looks there first, never at PATH.
mkdir -p "$PAYLOAD/app/bin"
cp src/Zanzel.Api/tools-win/* "$PAYLOAD/app/bin/"

rm -f "$PAYLOAD/app"/*.pdb "$PAYLOAD/app"/*.xml "$PAYLOAD/app/web.config" "$PAYLOAD/app/Zanzel.Api.staticwebassets.endpoints.json"
cp src/Zanzel.Api/app.ico "$PAYLOAD/app/app.ico"

cp -r extension "$PAYLOAD/extension"
cp README.md TESTED.md LICENSE "$PAYLOAD/docs/"
cp THIRD-PARTY.md PRIVACY.md docs/signpath-application.md "$PAYLOAD/docs/"
cp licenses/FFMPEG-GPL-LICENSE.txt "$PAYLOAD/docs/"
cp scripts/install-shortcut.ps1 "$PAYLOAD/docs/"
cp docs/screenshot-ar.png "$PAYLOAD/docs/" 2>/dev/null || true

echo "== portable folder =="
STAGE="$ROOT/.stage/Zanzel-win-x64"
mkdir -p "$STAGE"
cp -r "$PAYLOAD"/* "$STAGE/"
cp "Install Zanzel.bat" "Start Zanzel.bat" "$STAGE/"
(cd "$ROOT/.stage" && zip -qr9 "$OUT/Zanzel-win-x64.zip" Zanzel-win-x64)

echo "== installer source =="
python3 scripts/make-installer.py

echo "== MSI =="
# wixl is from msitools: "apt install wixl" (Debian/Ubuntu) or "pacman -S msitools" (MSYS2).
if command -v wixl >/dev/null 2>&1; then
  wixl -a x64 -o "$OUT/Zanzel-1.0.0-x64.msi" installer/Zanzel.wxs 2>&1 | tail -8
else
  echo "wixl not found - skipping the MSI (install wixl, or build on Windows with WiX 3.14)"
fi

echo "== source archive =="
git archive --format=zip -o "$OUT/Zanzel-source.zip" HEAD 2>/dev/null || true

echo
ls -l "$OUT"
du -sh "$PAYLOAD"
rm -rf "$ROOT/.stage"
