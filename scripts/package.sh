#!/usr/bin/env bash
# Builds the two download packages:
#   release/Nazzel-win-x64.zip  - ready to run on Windows, no runtime to install
#   release/Nazzel-source.zip   - the repo with its git history, to push to GitHub
set -e
cd "$(dirname "$0")/.."
ROOT=$(pwd)
OUT="$ROOT/release"
STAGE="$ROOT/.stage/Nazzel-win-x64"

rm -rf "$OUT" "$ROOT/.stage"
mkdir -p "$OUT" "$STAGE/api"

echo "publishing the service (win-x64, self-contained, single file)"
dotnet publish src/Nazzel.Api -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -o "$STAGE/api" -v q --nologo

echo "publishing the tray app (win-x64, self-contained, single file)"
dotnet publish src/Nazzel.Tray -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -o "$STAGE" -v q --nologo

# Only what a user needs.
rm -f "$STAGE"/*.pdb "$STAGE/api"/*.pdb "$STAGE/api/web.config" \
      "$STAGE/api/Nazzel.Api.staticwebassets.endpoints.json" "$STAGE/Nazzel.Core.pdb"
cp -r extension "$STAGE/extension"
cp start-nazzel.bat README.md TESTED.md LICENSE "$STAGE/"

(cd "$ROOT/.stage" && zip -qr "$OUT/Nazzel-win-x64.zip" Nazzel-win-x64)

echo "packing the source"
git archive --format=zip -o "$OUT/Nazzel-source.zip" HEAD

ls -lh "$OUT"
du -sh "$STAGE"
rm -rf "$ROOT/.stage"
