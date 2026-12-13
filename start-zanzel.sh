#!/usr/bin/env bash
set -e
cd "$(dirname "$0")"
if ! command -v dotnet >/dev/null 2>&1; then
  echo "Install the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0"
  exit 1
fi
echo "Zanzel - download anything from any public link"
echo "http://127.0.0.1:8731"
( sleep 3; (open http://127.0.0.1:8731 2>/dev/null || xdg-open http://127.0.0.1:8731 2>/dev/null || true) ) &
exec dotnet run --project src/Zanzel.Api -c Release
