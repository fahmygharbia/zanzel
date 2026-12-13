@echo off
chcp 65001 >nul
setlocal enableextensions
cd /d "%~dp0"
echo.
echo   Nazzel
echo   ------ 

rem 1) The packaged build: Nazzel.exe sits next to this file.
if exist "%~dp0Nazzel.exe" (
  start "" "%~dp0Nazzel.exe"
  exit /b 0
)
if exist "%~dp0dist\Nazzel.exe" (
  start "" "%~dp0dist\Nazzel.exe"
  exit /b 0
)

rem 2) Running from source: needs the .NET SDK.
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
dotnet run --project "%~dp0src\Nazzel.Api" -c Release
pause
