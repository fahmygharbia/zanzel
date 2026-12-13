#!/usr/bin/env bash
set -e
cd /home/sandbox/projects/Zanzel
export DOTNET_ROOT=$HOME/.dotnet
export PATH=$HOME/.dotnet:$PATH

rm -rf release .stage
mkdir -p release .stage/Zanzel-win-x64/api

echo "== trimmed api (win-x64) =="
dotnet publish src/Zanzel.Api -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true \
  -o .stage/Zanzel-win-x64/api -v q --nologo 2>&1 | grep -E "error" | head -5 || true

echo "== trimmed tray (win-x64) =="
dotnet publish src/Zanzel.Tray -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true \
  -o .stage/Zanzel-win-x64 -v q --nologo 2>&1 | grep -E "error" | head -5 || true

rm -f .stage/Zanzel-win-x64/*.pdb .stage/Zanzel-win-x64/api/*.pdb \
      .stage/Zanzel-win-x64/api/web.config \
      .stage/Zanzel-win-x64/api/Zanzel.Api.staticwebassets.endpoints.json

cp -r extension .stage/Zanzel-win-x64/extension
cp start-zanzel.bat README.md TESTED.md LICENSE .stage/Zanzel-win-x64/

ls -la .stage/Zanzel-win-x64 .stage/Zanzel-win-x64/api
du -sh .stage/Zanzel-win-x64

(cd .stage && zip -qr9 ../release/Zanzel-win-x64.zip Zanzel-win-x64)
git archive --format=zip -o release/Zanzel-source.zip HEAD
ls -l release
