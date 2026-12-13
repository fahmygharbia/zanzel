@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
echo.
echo   Zanzel - creating your shortcuts
echo   ---------------------------------
if not exist "%~dp0app\Zanzel.Api.exe" (
  echo   Zanzel.Api.exe is missing from the app folder.
  echo   Unpack the whole zip again, then run this file.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0docs\install-shortcut.ps1"
if errorlevel 1 (
  echo   The shortcut could not be created. You can still start Zanzel with "Start Zanzel.bat".
  pause
  exit /b 1
)
echo   Starting Zanzel...
start "" "%~dp0app\Zanzel.Api.exe"
echo   Zanzel is running. Look for it in your browser at http://127.0.0.1:8731
timeout /t 3 >nul
exit /b 0
