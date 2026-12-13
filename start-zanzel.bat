@echo off
chcp 65001 >nul
setlocal enableextensions
cd /d "%~dp0"
echo.
echo   Zanzel - download anything from any public link
echo   ------ 

rem 1) The packaged build: the service exe sits in api\ next to this file.
if exist "%~dp0api\Zanzel.Api.exe" (
  echo   Zanzel is starting. The app opens in your browser in a moment.
  start "" /min cmd /c "timeout /t 2 >nul & start http://127.0.0.1:8731"
  "%~dp0api\Zanzel.Api.exe"
  pause
  exit /b 0
)
rem 2) The optional tray build, if it was published next to this file.
if exist "%~dp0Zanzel.exe" (
  start "" "%~dp0Zanzel.exe"
  exit /b 0
)

rem 3) Running from source: needs the .NET SDK.
where dotnet >nul 2>nul
if errorlevel 1 (
  echo   .NET غير مثبت. نزّل الحزمة الجاهزة أو ثبّت .NET 10 SDK من:
  echo   https://dotnet.microsoft.com/download/dotnet/10.0
  echo.
  pause
  exit /b 1
)

echo   بدء الخدمة على http://127.0.0.1:8731
start "" cmd /c "timeout /t 3 >nul & start http://127.0.0.1:8731"
dotnet run --project "%~dp0src\Zanzel.Api" -c Release
pause
