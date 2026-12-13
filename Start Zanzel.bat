@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
if not exist "%~dp0app\Zanzel.Api.exe" (
  echo   Zanzel.Api.exe is missing from the app folder.
  echo   Unpack the whole zip again.
  pause
  exit /b 1
)
start "" /min cmd /c "timeout /t 2 >nul & start http://127.0.0.1:8731"
"%~dp0app\Zanzel.Api.exe"
pause
