#!/usr/bin/env bash
set -e
cd /home/sandbox/projects/Nazzel
export DOTNET_ROOT=$HOME/.dotnet
export PATH=$HOME/.dotnet:$PATH

rm -rf release .stage
mkdir -p release .stage/Nazzel-win-x64/api

echo "== trimmed api (win-x64) =="
dotnet publish src/Nazzel.Api -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true \
  -o .stage/Nazzel-win-x64/api -v q --nologo 2>&1 | grep -E "error" | head -5 || true

echo "== trimmed tray (win-x64) =="
dotnet publish src/Nazzel.Tray -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true \
  -o .stage/Nazzel-win-x64 -v q --nologo 2>&1 | grep -E "error" | head -5 || true

rm -f .stage/Nazzel-win-x64/*.pdb .stage/Nazzel-win-x64/api/*.pdb \
      .stage/Nazzel-win-x64/api/web.config \
      .stage/Nazzel-win-x64/api/Nazzel.Api.staticwebassets.endpoints.json

cp -r extension .stage/Nazzel-win-x64/extension
cp start-nazzel.bat README.md TESTED.md LICENSE .stage/Nazzel-win-x64/

ls -la .stage/Nazzel-win-x64 .stage/Nazzel-win-x64/api
du -sh .stage/Nazzel-win-x64

(cd .stage && zip -qr9 ../release/Nazzel-win-x64.zip Nazzel-win-x64)
git archive --format=zip -o release/Nazzel-source.zip HEAD
ls -l release
