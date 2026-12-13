<#
  Real smoke test of Zanzel on Windows.

  Starts the built app, waits for its local service, checks the process is alive, finds its
  top-level window, screenshots it, exercises the HTTP API, runs one real download and checks
  the file landed in the right category folder. Writes the screenshot and the app's own log
  to -OutDir, and exits non-zero if anything fails, so CI fails with it.

  This is the only place the real thing runs: the development box is Linux and cannot execute
  the exe, the MSI or WebView2.
#>
param(
    [Parameter(Mandatory = $true)][string]$AppDir,
    [string]$OutDir = "artifacts",
    [string]$DownloadUrl = "https://www.gstatic.com/webp/gallery/1.jpg",
    [int]$StartupTimeoutSeconds = 90,
    [int]$DownloadTimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$work = Join-Path (Resolve-Path $OutDir) "work"
New-Item -ItemType Directory -Force -Path $work | Out-Null

$script:failures = @()
$script:checks = @()

function Check([string]$name, [bool]$ok, [string]$detail = "") {
    $script:checks += [pscustomobject]@{ check = $name; ok = $ok; detail = $detail }
    if ($ok) { Write-Host "PASS  $name  $detail" } else { Write-Host "FAIL  $name  $detail"; $script:failures += $name }
}

Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class ZanzelWin32 {
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@

function Get-TopLevelWindows([int]$ProcessId) {
    $found = New-Object System.Collections.ArrayList
    $callback = [ZanzelWin32+EnumWindowsProc]{
        param($hWnd, $lParam)
        $procId = 0
        [void][ZanzelWin32]::GetWindowThreadProcessId($hWnd, [ref]$procId)
        if ($procId -eq $ProcessId -and [ZanzelWin32]::IsWindowVisible($hWnd)) {
            $text = New-Object System.Text.StringBuilder 512
            [void][ZanzelWin32]::GetWindowText($hWnd, $text, $text.Capacity)
            $title = $text.ToString()
            if ($title) { [void]$found.Add([pscustomobject]@{ Handle = $hWnd; Title = $title }) }
        }
        return $true
    }
    [void][ZanzelWin32]::EnumWindows($callback, [IntPtr]::Zero)
    return $found
}

function Save-WindowScreenshot([IntPtr]$Handle, [string]$Path) {
    $rect = New-Object ZanzelWin32+RECT
    [void][ZanzelWin32]::GetWindowRect($Handle, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -le 0 -or $height -le 0) { return $false }

    Add-Type -AssemblyName System.Drawing
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    # 2 = PW_RENDERFULLCONTENT, which is what captures WebView2 content.
    $ok = [ZanzelWin32]::PrintWindow($Handle, $hdc, 2)
    $graphics.ReleaseHdc($hdc)
    $graphics.Dispose()
    if ($ok) { $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png) }
    $bitmap.Dispose()
    return $ok
}

$exe = Join-Path $AppDir "Zanzel.Api.exe"
if (-not (Test-Path $exe)) { Write-Host "FAIL  the app was not built: $exe"; exit 1 }

$env:ZANZEL_DATA = Join-Path $work "data"
$downloads = Join-Path $work "downloads"
New-Item -ItemType Directory -Force -Path $env:ZANZEL_DATA, $downloads | Out-Null
$logPath = Join-Path $env:ZANZEL_DATA "zanzel.log"

Write-Host "starting $exe"
$process = Start-Process -FilePath $exe -PassThru
Check "process started" ($null -ne $process) "pid $($process.Id)"

# --- the service comes up, and the port it chose is read from the app's own log ---
$baseUrl = $null
$deadline = (Get-Date).AddSeconds($StartupTimeoutSeconds)
while ((Get-Date) -lt $deadline) {
    if ($process.HasExited) { break }
    if (Test-Path $logPath) {
        $match = Select-String -Path $logPath -Pattern 'listening on (http://127\.0\.0\.1:\d+)' | Select-Object -First 1
        if ($match) {
            $baseUrl = $match.Matches[0].Groups[1].Value
            try {
                $health = Invoke-RestMethod -Uri "$baseUrl/api/health" -TimeoutSec 5
                break
            } catch { $baseUrl = $null }
        }
    }
    Start-Sleep -Seconds 1
}

Check "process still alive after startup" (-not $process.HasExited) $(if ($process.HasExited) { "exit code $($process.ExitCode)" } else { "" })
Check "service answered on a local port" ($null -ne $baseUrl) "$baseUrl"

if ($process.HasExited -or -not $baseUrl) {
    if (Test-Path $logPath) { Copy-Item $logPath (Join-Path $OutDir "zanzel.log") -Force; Get-Content $logPath | Write-Host }
    Write-Host "no point continuing without a running app"
    exit 1
}

# --- the window, which is the whole point of the desktop build ---
$window = $null
$deadline = (Get-Date).AddSeconds($StartupTimeoutSeconds)
while ((Get-Date) -lt $deadline -and -not $window) {
    $windows = Get-TopLevelWindows -ProcessId $process.Id
    $window = $windows | Where-Object { $_.Title -like "Zanzel*" } | Select-Object -First 1
    if (-not $window) { Start-Sleep -Seconds 1 }
}
$allTitles = (Get-TopLevelWindows -ProcessId $process.Id | ForEach-Object { $_.Title }) -join " | "
Check "a top-level window titled Zanzel exists" ($null -ne $window) "windows: $allTitles"

if ($window) {
    Start-Sleep -Seconds 3
    $shot = Join-Path $OutDir "window.png"
    $captured = Save-WindowScreenshot -Handle $window.Handle -Path $shot
    Check "window screenshot captured" ($captured -and (Test-Path $shot)) $shot
    if (Test-Path $shot) {
        # Report the colour a few pixels in from the left edge, so a strip beside the web
        # content shows up in the numbers and not only to a pair of eyes.
        Add-Type -AssemblyName System.Drawing
        $img = [System.Drawing.Bitmap]::FromFile((Resolve-Path $shot))
        $leftEdge = $img.GetPixel(2, [int]($img.Height / 2))
        $inside = $img.GetPixel(12, [int]($img.Height / 2))
        $img.Dispose()
        $same = ([math]::Abs($leftEdge.R - $inside.R) -lt 24) -and ([math]::Abs($leftEdge.G - $inside.G) -lt 24) -and ([math]::Abs($leftEdge.B - $inside.B) -lt 24)
        Check "left edge matches the page" $same ("edge rgb({0},{1},{2}) vs page rgb({3},{4},{5})" -f $leftEdge.R, $leftEdge.G, $leftEdge.B, $inside.R, $inside.G, $inside.B)
    }
}

# --- the API ---
try {
    $health = Invoke-RestMethod -Uri "$baseUrl/api/health" -TimeoutSec 10
    Check "GET /api/health" ($health.ok -eq $true) "version $($health.version), port $($health.port)"
    Check "health reports the bundled tools" (($health.missingTools | Measure-Object).Count -eq 0) "missing: $($health.missingTools -join ', ')"
} catch {
    Check "GET /api/health" $false $_.Exception.Message
}

try {
    $settings = Invoke-RestMethod -Uri "$baseUrl/api/settings" -TimeoutSec 10
    Check "GET /api/settings" ($null -ne $settings.projectFolder) $settings.projectFolder
    $settings.projectFolder = $downloads
    $settings.downloadFolder = $downloads
    Invoke-RestMethod -Uri "$baseUrl/api/settings" -Method Put -ContentType "application/json" `
        -Body ($settings | ConvertTo-Json -Depth 6) -TimeoutSec 10 | Out-Null
    Check "PUT /api/settings" $true "downloads -> $downloads"
} catch {
    Check "GET/PUT /api/settings" $false $_.Exception.Message
}

# --- one real download through the app ---
try {
    $inspectBody = @{ url = $DownloadUrl } | ConvertTo-Json
    $inspect = Invoke-RestMethod -Uri "$baseUrl/api/inspect" -Method Post -ContentType "application/json" -Body $inspectBody -TimeoutSec 60
    $title = $inspect.fileName
    if (-not $title) { $title = [System.IO.Path]::GetFileName(([uri]$DownloadUrl).AbsolutePath) }
    $body = @{ url = $DownloadUrl; kind = "file"; title = $title } | ConvertTo-Json
    $job = Invoke-RestMethod -Uri "$baseUrl/api/jobs" -Method Post -ContentType "application/json" -Body $body -TimeoutSec 30
    $jobId = $job.jobs[0].id
    Check "job accepted" ($null -ne $jobId) "id $jobId"

    $deadline = (Get-Date).AddSeconds($DownloadTimeoutSeconds)
    $final = $null
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 2
        $final = Invoke-RestMethod -Uri "$baseUrl/api/jobs/$jobId" -TimeoutSec 10
        if ($final.status -in @("done", "failed", "canceled")) { break }
    }
    Check "download finished" ($final.status -eq "done") "status $($final.status) $($final.error)"
    $filePath = $final.filePath
    Check "file exists on disk" (($filePath) -and (Test-Path $filePath)) "$filePath"
    Check "file landed in the Images category folder" ($filePath -like "*\Images\*") "$filePath"
} catch {
    Check "real download" $false $_.Exception.Message
}

# --- evidence, then shutdown ---
if (Test-Path $logPath) { Copy-Item $logPath (Join-Path $OutDir "zanzel.log") -Force }
$script:checks | ConvertTo-Json | Set-Content (Join-Path $OutDir "checks.json")

try { $process.CloseMainWindow() | Out-Null } catch { }
Start-Sleep -Seconds 2
if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }

Write-Host ""
Write-Host "$($script:checks.Count - $script:failures.Count)/$($script:checks.Count) checks passed"
if ($script:failures.Count -gt 0) {
    Write-Host "failed: $($script:failures -join ', ')"
    exit 1
}
exit 0
