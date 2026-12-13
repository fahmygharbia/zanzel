<#
  Real smoke test of Zanzel on Windows.

  Starts the built app, waits for its local service, checks the process is alive, finds its
  top-level window, exercises the HTTP API, runs one real download, and then captures the
  window in each language (and both themes for English) into <OutDir>/screenshots.

  Everything it writes goes to -OutDir, and it exits non-zero if anything fails, so CI fails
  with it. This is the only place the real thing runs: the development box is Linux and
  cannot execute the exe, the MSI or WebView2.
#>
param(
    [Parameter(Mandatory = $true)][string]$AppDir,
    [string]$OutDir = "artifacts",
    [string]$DownloadUrl = "https://www.gstatic.com/webp/gallery/1.jpg",
    [int]$StartupTimeoutSeconds = 90,
    [int]$DownloadTimeoutSeconds = 180,
    [switch]$SkipCaptures
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$work = Join-Path (Resolve-Path $OutDir) "work"
New-Item -ItemType Directory -Force -Path $work | Out-Null
$shots = Join-Path (Resolve-Path $OutDir) "screenshots"
New-Item -ItemType Directory -Force -Path $shots | Out-Null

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
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public struct POINT { public int X; public int Y; }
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

# Captures the client area only: no window frame, no title bar, no shadow, no strip.
function Save-ClientScreenshot([IntPtr]$Handle, [string]$Path) {
    Add-Type -AssemblyName System.Drawing

    $windowRect = New-Object ZanzelWin32+RECT
    $clientRect = New-Object ZanzelWin32+RECT
    if (-not [ZanzelWin32]::GetWindowRect($Handle, [ref]$windowRect)) { return $false }
    if (-not [ZanzelWin32]::GetClientRect($Handle, [ref]$clientRect)) { return $false }

    $origin = New-Object ZanzelWin32+POINT
    $origin.X = 0; $origin.Y = 0
    if (-not [ZanzelWin32]::ClientToScreen($Handle, [ref]$origin)) { return $false }

    $windowWidth = $windowRect.Right - $windowRect.Left
    $windowHeight = $windowRect.Bottom - $windowRect.Top
    $clientWidth = $clientRect.Right - $clientRect.Left
    $clientHeight = $clientRect.Bottom - $clientRect.Top
    if ($windowWidth -le 0 -or $windowHeight -le 0 -or $clientWidth -le 0 -or $clientHeight -le 0) { return $false }

    $full = New-Object System.Drawing.Bitmap $windowWidth, $windowHeight
    $graphics = [System.Drawing.Graphics]::FromImage($full)
    $hdc = $graphics.GetHdc()
    $ok = [ZanzelWin32]::PrintWindow($Handle, $hdc, 2)
    $graphics.ReleaseHdc($hdc)
    $graphics.Dispose()
    if (-not $ok) { $full.Dispose(); return $false }

    $offsetX = $origin.X - $windowRect.Left
    $offsetY = $origin.Y - $windowRect.Top
    $crop = New-Object System.Drawing.Rectangle $offsetX, $offsetY, $clientWidth, $clientHeight
    $client = $full.Clone($crop, $full.PixelFormat)
    $client.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $client.Dispose()
    $full.Dispose()
    return $true
}

function Wait-ForService([int]$ProcessId, [string]$LogPath, [int]$TimeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ($null -ne (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue) -and (Test-Path $LogPath)) {
            $match = Select-String -Path $LogPath -Pattern 'listening on (http://127\.0\.0\.1:\d+)' | Select-Object -First 1
            if ($match) {
                $url = $match.Matches[0].Groups[1].Value
                try { Invoke-RestMethod -Uri "$url/api/health" -TimeoutSec 5 | Out-Null; return $url } catch { }
            }
        }
        Start-Sleep -Seconds 1
    }
    return $null
}

function Wait-ForWindow([int]$ProcessId, [int]$TimeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $windows = Get-TopLevelWindows -ProcessId $ProcessId
        $window = $windows | Where-Object { $_.Title -like "Zanzel*" } | Select-Object -First 1
        if ($window) { return $window }
        Start-Sleep -Seconds 1
    }
    return $null
}

$exe = Join-Path $AppDir "Zanzel.Api.exe"
if (-not (Test-Path $exe)) { Write-Host "FAIL  the app was not built: $exe"; exit 1 }

$env:ZANZEL_DATA = Join-Path $work "data"
$env:ZANZEL_UI_SELFTEST = "1"   # the app reports what would stop the quality control being used
$downloads = Join-Path $work "downloads"
New-Item -ItemType Directory -Force -Path $env:ZANZEL_DATA, $downloads | Out-Null
$logPath = Join-Path $env:ZANZEL_DATA "zanzel.log"

Write-Host "starting $exe"
$process = Start-Process -FilePath $exe -PassThru
Check "process started" ($null -ne $process) "pid $($process.Id)"

$baseUrl = Wait-ForService -ProcessId $process.Id -LogPath $logPath -TimeoutSeconds $StartupTimeoutSeconds
Check "process still alive after startup" (-not $process.HasExited) $(if ($process.HasExited) { "exit code $($process.ExitCode)" } else { "" })
Check "service answered on a local port" ($null -ne $baseUrl) "$baseUrl"

if ($process.HasExited -or -not $baseUrl) {
    if (Test-Path $logPath) { Copy-Item $logPath (Join-Path $OutDir "zanzel.log") -Force; Get-Content $logPath | Write-Host }
    Write-Host "no point continuing without a running app"
    exit 1
}

$window = Wait-ForWindow -ProcessId $process.Id -TimeoutSeconds $StartupTimeoutSeconds
$allTitles = (Get-TopLevelWindows -ProcessId $process.Id | ForEach-Object { $_.Title }) -join " | "
Check "a top-level window titled Zanzel exists" ($null -ne $window) "windows: $allTitles"

if ($window) {
    Start-Sleep -Seconds 3
    $shot = Join-Path $OutDir "window.png"
    $captured = Save-ClientScreenshot -Handle $window.Handle -Path $shot
    Check "window screenshot captured" ($captured -and (Test-Path $shot)) $shot
    if (Test-Path $shot) {
        Add-Type -AssemblyName System.Drawing
        $img = [System.Drawing.Bitmap]::FromFile((Resolve-Path $shot))
        $leftEdge = $img.GetPixel(2, [int]($img.Height / 2))
        $inside = $img.GetPixel(12, [int]($img.Height / 2))
        $img.Dispose()
        $same = ([math]::Abs($leftEdge.R - $inside.R) -lt 24) -and ([math]::Abs($leftEdge.G - $inside.G) -lt 24) -and ([math]::Abs($leftEdge.B - $inside.B) -lt 24)
        Check "left edge matches the page" $same ("edge rgb({0},{1},{2}) vs page rgb({3},{4},{5})" -f $leftEdge.R, $leftEdge.G, $leftEdge.B, $inside.R, $inside.G, $inside.B)
    }
}

# --- the window fits the work area, taskbar included ---
if ($window) {
    Add-Type -AssemblyName System.Windows.Forms
    $workArea = [System.Windows.Forms.SystemInformation]::WorkingArea
    $rect = New-Object ZanzelWin32+RECT
    [void][ZanzelWin32]::GetWindowRect($window.Handle, [ref]$rect)
    $inside = ($rect.Left -ge $workArea.Left) -and ($rect.Top -ge $workArea.Top) -and
              ($rect.Right -le $workArea.Right) -and ($rect.Bottom -le $workArea.Bottom)
    Check "window sits inside the work area" $inside ("window {0},{1}-{2},{3} | work area {4},{5}-{6},{7}" -f $rect.Left, $rect.Top, $rect.Right, $rect.Bottom, $workArea.Left, $workArea.Top, $workArea.Right, $workArea.Bottom)
}

# --- the page does not scroll sideways ---
Start-Sleep -Seconds 2
if (Test-Path -LiteralPath $logPath) {
    $layoutLine = Select-String -Path $logPath -Pattern 'layout: .*"scroll":(\d+).*"client":(\d+)' | Select-Object -Last 1
    if ($layoutLine) {
        $scroll = [int]$layoutLine.Matches[0].Groups[1].Value
        $client = [int]$layoutLine.Matches[0].Groups[2].Value
        Check "page does not scroll horizontally" ($scroll -le ($client + 1)) ("scrollWidth {0} vs clientWidth {1}" -f $scroll, $client)
    } else {
        Check "page does not scroll horizontally" $false "no layout line in the log"
    }
}

# --- the page does not overflow sideways at other window widths either ---
Add-Type -Namespace ZanzelWin -Name Resize -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
'@
foreach ($size in @(@(800, 600), @(1280, 800))) {
    $before = (Select-String -Path $logPath -Pattern 'layout: ' | Select-Object -Last 1)
    try { [ZanzelWin.Resize]::MoveWindow($window.Handle, 24, 24, $size[0], $size[1], $true) | Out-Null } catch { }
    Start-Sleep -Seconds 3
    $line = $null
    for ($i = 0; $i -lt 8 -and -not $line; $i++) {
        $candidate = (Select-String -Path $logPath -Pattern 'layout: (.*)$' | Select-Object -Last 1)
        if ($candidate -and (-not $before -or $candidate.LineNumber -gt $before.LineNumber)) { $line = $candidate }
        else { Start-Sleep -Seconds 1 }
    }
    if ($line) {
        $json = $line.Matches[0].Groups[1].Value
        $layout = $json | ConvertFrom-Json
        Check ("no sideways overflow at {0}x{1}" -f $size[0], $size[1]) ($layout.scroll -le ($layout.client + 1)) ("scroll {0} vs client {1}" -f $layout.scroll, $layout.client)
    } else {
        Check ("no sideways overflow at {0}x{1}" -f $size[0], $size[1]) $false "the window did not report its width"
    }
}
try { [ZanzelWin.Resize]::MoveWindow($window.Handle, 24, 24, 976, 672, $true) | Out-Null } catch { }

# --- the quality control is usable: nothing covers it, it has options ---
if (Test-Path -LiteralPath $logPath) {
    $uiLine = $null
    for ($i = 0; $i -lt 70 -and -not $uiLine; $i++) {
        Start-Sleep -Seconds 2
        $uiLine = Select-String -Path $logPath -Pattern 'uitest: (.*)$' | Select-Object -Last 1
    }
    if ($uiLine) {
        $json = $uiLine.Matches[0].Groups[1].Value
        Write-Host "uitest: $json"
        $ui = $json | ConvertFrom-Json
        Check "the quality list fills up" ($ui.items -gt 1) ("{0} qualities, first label '{1}'" -f $ui.items, $ui.label)
        Check "clicking the quality control opens the list" (($ui.opened.listHidden -eq $false) -and ($ui.opened.listOnTop -eq $true) -and ($ui.opened.expanded -eq "true")) ("hidden {0}, on top {1}, aria-expanded {2}, list at {3}" -f $ui.opened.listHidden, $ui.opened.listOnTop, $ui.opened.expanded, ($ui.opened.listRect -join ","))
        Check "choosing a quality changes the value" (($ui.chosen.value -ne "best") -and ($ui.chosen.label.Length -gt 0) -and ($ui.chosen.listHiddenAfterPick -eq $true)) ("value {0}, label '{1}', list closed after picking {2}" -f $ui.chosen.value, $ui.chosen.label, $ui.chosen.listHiddenAfterPick)
    } else {
        Check "the quality control reports its state" $false "no uitest line in the log"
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

if (Test-Path $logPath) { Copy-Item $logPath (Join-Path $OutDir "zanzel.log") -Force }

# --- ffmpeg itself: does the packaged binary run, and can it merge? ---
$ffmpeg = Join-Path $AppDir "bin/ffmpeg.exe"
$ffprobe = Join-Path $AppDir "bin/ffprobe.exe"
Check "packaged ffmpeg.exe exists" (Test-Path $ffmpeg) $ffmpeg
if (Test-Path $ffmpeg) {
    $versionOutput = & $ffmpeg -hide_banner -version 2>&1 | Out-String
    $hasVersion = $versionOutput -match "ffmpeg version"
    Check "packaged ffmpeg.exe runs and prints a version" $hasVersion ($versionOutput.Split("`n")[0])
}

# The exact shape yt-dlp uses when it merges a separate video and audio stream.
if ((Test-Path $ffmpeg) -and (Test-Path $ffprobe)) {
    $mergeDir = Join-Path $work "merge"
    New-Item -ItemType Directory -Force -Path $mergeDir | Out-Null
    $videoOnly = Join-Path $mergeDir "v.mp4"
    $audioOnly = Join-Path $mergeDir "a.m4a"
    $merged = Join-Path $mergeDir "out.mp4"
    & $ffmpeg -hide_banner -v error -y -f lavfi -i "testsrc2=size=320x240:rate=15" -t 2 -c:v libx264 -pix_fmt yuv420p $videoOnly 2>&1 | Out-Null
    & $ffmpeg -hide_banner -v error -y -f lavfi -i "sine=frequency=440" -t 2 -c:a aac $audioOnly 2>&1 | Out-Null
    Check "ffmpeg produced the sample streams" ((Test-Path $videoOnly) -and (Test-Path $audioOnly)) $mergeDir

    $mergeOutput = & $ffmpeg -hide_banner -v error -y -i $videoOnly -i $audioOnly -c copy -movflags +faststart $merged 2>&1 | Out-String
    $mergeOk = (Test-Path $merged) -and ((Get-Item $merged).Length -gt 1000)
    Check "ffmpeg merged video and audio with -c copy" $mergeOk $mergeOutput.Trim()
    if ($mergeOk) {
        $probe = & $ffprobe -hide_banner -v error -show_entries stream=codec_type -of csv=p=0 $merged 2>&1 | Out-String
        Check "merged file has both a video and an audio stream" (($probe -match "video") -and ($probe -match "audio")) $probe.Trim().Replace("`n", " ")
    }
}

# --- the extension screen: the folder ships, a browser is found, and a ping flips the state ---
try {
    $ext = Invoke-RestMethod -Uri "$baseUrl/api/extension" -TimeoutSec 10
    Check "GET /api/extension names the folder" (-not [string]::IsNullOrWhiteSpace($ext.folder)) $ext.folder
    Check "the extension folder ships with the app" ($ext.folderReady -eq $true) "folderReady: $($ext.folderReady)"
    Check "the extension has not reported in yet" ($ext.connected -eq $false) "connected: $($ext.connected)"
    $foundBrowsers = @($ext.browsers | Where-Object { $_.found })
    Check "a browser that can load it is installed" ($foundBrowsers.Count -gt 0) (($ext.browsers | ForEach-Object { "$($_.id):$($_.found)" }) -join ", ")
    $pingBody = @{ browser = "edge"; version = "test" } | ConvertTo-Json
    Invoke-RestMethod -Uri "$baseUrl/api/extension/ping" -Method Post -ContentType "application/json" -Body $pingBody -TimeoutSec 10 | Out-Null
    $extAfter = Invoke-RestMethod -Uri "$baseUrl/api/extension" -TimeoutSec 10
    Check "a ping from the extension turns the screen to connected" (($extAfter.connected -eq $true) -and ($extAfter.browser -eq "edge")) ("connected {0}, browser {1}, seen {2}" -f $extAfter.connected, $extAfter.browser, $extAfter.lastSeen)
    Check "the app is still running after the extension checks" (-not $process.HasExited) ($(if ($process.HasExited) { "exited with code $($process.ExitCode)" } else { "running" }))
} catch {
    Check "GET /api/extension" $false $_.Exception.Message
}

# --- inspecting a stream is what fills the quality list, so it must answer on its own ---
try {
    $streamBody = @{ url = "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8" } | ConvertTo-Json
    $streamInfo = Invoke-RestMethod -Uri "$baseUrl/api/inspect" -Method Post -ContentType "application/json" -Body $streamBody -TimeoutSec 120
    $formatCount = ($streamInfo.formats | Measure-Object).Count
    Check "inspect of a stream lists formats" ($formatCount -gt 0) ("kind {0}, {1} formats, title {2}" -f $streamInfo.kind, $formatCount, $streamInfo.title)
} catch {
    $detail = $_.Exception.Message
    $response = $_.ErrorDetails.Message
    if ($response) { $detail = "$detail body: $response" }
    Check "inspect of a stream lists formats" $false $detail
}

# --- a real video download through the app: yt-dlp + the merge above, on Windows ---
try {
    $videoBody = @{ url = "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8"; kind = "video"; maxHeight = 240 } | ConvertTo-Json
    $videoJob = Invoke-RestMethod -Uri "$baseUrl/api/jobs" -Method Post -ContentType "application/json" -Body $videoBody -TimeoutSec 30
    $videoId = $videoJobs = $null
    $videoId = $videoJob.jobs[0].id
    $deadline = (Get-Date).AddSeconds(240)
    $videoFinal = $null
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 3
        $videoFinal = Invoke-RestMethod -Uri "$baseUrl/api/jobs/$videoId" -TimeoutSec 10
        if ($videoFinal.status -in @("done", "failed", "canceled")) { break }
    }
    Check "video download finished" ($videoFinal.status -eq "done") ("status {0} code {1} error {2}" -f $videoFinal.status, $videoFinal.errorCode, $videoFinal.error)
    if ($videoFinal.status -eq "done") {
        Check "video landed in the Video category folder" ($videoFinal.filePath -like "*\Video\*") $videoFinal.filePath
        # -LiteralPath: a download name can contain [ ] which Test-Path would treat as wildcards.
        $videoExists = (Test-Path -LiteralPath $videoFinal.filePath) -and ((Get-Item -LiteralPath $videoFinal.filePath).Length -gt 10000)
        Check "video file exists and is not empty" $videoExists $videoFinal.filePath
    }
} catch {
    Check "video download" $false $_.Exception.Message
}

# --- a name Windows forbids must be cleaned before the download, not after ---
try {
    $hostile = 'Zanzel | test : what? "quoted" <angle> *star* ' + ('long' * 40)
    $hostileBody = @{ url = "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8"; kind = "video"; maxHeight = 240; outputName = $hostile } | ConvertTo-Json
    $hostileJob = Invoke-RestMethod -Uri "$baseUrl/api/jobs" -Method Post -ContentType "application/json" -Body $hostileBody -TimeoutSec 30
    $hostileId = $hostileJob.jobs[0].id
    $deadline = (Get-Date).AddSeconds(240)
    $hostileFinal = $null
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 3
        $hostileFinal = Invoke-RestMethod -Uri "$baseUrl/api/jobs/$hostileId" -TimeoutSec 10
        if ($hostileFinal.status -in @("done", "failed", "canceled")) { break }
    }
    Check "a name with forbidden characters still downloads" ($hostileFinal.status -eq "done") ("status {0} error {1}" -f $hostileFinal.status, $hostileFinal.error)
    if ($hostileFinal.status -eq "done") {
        $savedName = Split-Path -Leaf $hostileFinal.filePath
        $clean = $savedName -notmatch '[<>:"/\\|?*]'
        Check "the saved name has no character Windows forbids" $clean $savedName
        Check "the saved name is not over-long" ($savedName.Length -le 120) ("{0} characters" -f $savedName.Length)
        Check "the file with the cleaned name exists" (Test-Path -LiteralPath $hostileFinal.filePath) $hostileFinal.filePath
    }
} catch {
    Check "a name with forbidden characters still downloads" $false $_.Exception.Message
}

# --- a job that fails: the reason must be on screen, and the screen is captured for review ---
try {
    $failUrl = "https://test-streams.mux.dev/no-such-file-$([guid]::NewGuid().ToString('N')).mp4"
    $failBody = @{ url = $failUrl; kind = "file" } | ConvertTo-Json
    $failJob = Invoke-RestMethod -Uri "$baseUrl/api/jobs" -Method Post -ContentType "application/json" -Body $failBody -TimeoutSec 30
    $failId = $failJob.jobs[0].id
    $failFinal = $null
    $deadline = (Get-Date).AddSeconds(120)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 3
        $failFinal = Invoke-RestMethod -Uri "$baseUrl/api/jobs/$failId" -TimeoutSec 10
        if ($failFinal.status -in @("done", "failed", "canceled")) { break }
    }
    Check "a download that cannot work fails" ($failFinal.status -in @("failed", "error")) ("status {0}" -f $failFinal.status)
    Check "the failure carries a reason a person can read" (-not [string]::IsNullOrWhiteSpace($failFinal.error)) ("error: {0}" -f $failFinal.error)
    Start-Sleep -Seconds 5   # let the window pick the job up on its own poll
    $failShot = Join-Path $shots "window-failure.png"
    $captured = Save-ClientScreenshot -Handle $window.Handle -Path $failShot
    Check "failure screen captured" ($captured -and (Test-Path -LiteralPath $failShot)) $failShot
} catch {
    $detail = $_.Exception.Message
    if ($process.HasExited) { $detail = "$detail (the app exited with code $($process.ExitCode))" }
    if (Test-Path -LiteralPath $logPath) {
        $tail = Get-Content -LiteralPath $logPath -Tail 25
        Write-Host "--- app log, last 25 lines ---"
        $tail | ForEach-Object { Write-Host $_ }
        Write-Host "--- end of app log ---"
    }
    Check "a download that cannot work fails" $false $detail
}

# --- shutdown the first run ---
try { $process.CloseMainWindow() | Out-Null } catch { }
Start-Sleep -Seconds 2
if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }

# --- a playlist shows its length, its size, its totals, and an action bar when something is picked ---
$plLine = $null
if (Test-Path -LiteralPath $logPath) {
    for ($i = 0; $i -lt 90 -and -not $plLine; $i++) {
        $plLine = Select-String -Path $logPath -Pattern 'playlisttest: (.*)$' | Select-Object -Last 1
        if (-not $plLine) { Start-Sleep -Seconds 2 }
    }
}
if ($plLine) {
    $json = $plLine.Matches[0].Groups[1].Value
    Write-Host "playlisttest: $json"
    $pl = $json | ConvertFrom-Json
    Check "every playlist row shows a length" ($pl.withDuration -eq $pl.rows) ("{0} of {1} rows" -f $pl.withDuration, $pl.rows)
    Check "a playlist row shows a size when the source reports a bitrate" (($pl.withSize -eq 0) -or ($pl.withSize -eq $pl.rows)) ("{0} of {1} rows" -f $pl.withSize, $pl.rows)
    Check "playlist rows show a thumbnail where the feed has one" ($pl.withThumb -gt 0) ("{0} of {1} rows" -f $pl.withThumb, $pl.rows)
    Check "the playlist totals are shown" (-not [string]::IsNullOrWhiteSpace($pl.totals)) $pl.totals
    Check "the action bar appears only when something is picked" (($pl.barHiddenBefore -eq $true) -and ($pl.afterPick.barHiddenAfterPick -eq $false) -and ($pl.afterPick.selectedRows -eq 1)) ("before {0}, after {1}, picked rows {2}, count '{3}'" -f $pl.barHiddenBefore, $pl.afterPick.barHiddenAfterPick, $pl.afterPick.selectedRows, $pl.afterPick.count)
    Check "select all and clear work" (($pl.selectAll.picked -eq $pl.rows) -and ($pl.selectAll.afterClear -eq 0) -and ($pl.selectAll.barHiddenAfterClear -eq $true)) ("picked {0} of {1}, cleared to {2}" -f $pl.selectAll.picked, $pl.rows, $pl.selectAll.afterClear)
} else {
    Check "the playlist reports its state" $false "no playlisttest line in the log"
}

# --- captures: the app as a person sees it, one image per language, plus both themes ---
if (-not $SkipCaptures) {
    $template = $null
    $templatePath = Join-Path $env:ZANZEL_DATA "settings.json"
    if (Test-Path $templatePath) { $template = Get-Content $templatePath -Raw | ConvertFrom-Json }

    $variants = @(
        @{ name = "app-en-light"; language = "en"; theme = "light" },
        @{ name = "app-en-dark";  language = "en"; theme = "dark" },
        @{ name = "app-ar-light"; language = "ar"; theme = "light" },
        @{ name = "app-es-light"; language = "es"; theme = "light" },
        @{ name = "app-fr-light"; language = "fr"; theme = "light" }
    )

    foreach ($variant in $variants) {
        $dataDir = Join-Path $work ("cap-" + $variant.name)
        New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
        if ($null -ne $template) {
            $copy = $template.PSObject.Copy()
            $copy | Add-Member -NotePropertyName language -NotePropertyValue $variant.language -Force
            $copy | Add-Member -NotePropertyName theme -NotePropertyValue $variant.theme -Force
            foreach ($name in @("projectFolder", "downloadFolder")) {
                if ($copy.PSObject.Properties[$name]) { $copy.$name = $downloads }
            }
            $copy | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $dataDir "settings.json") -Encoding UTF8
        }

        $env:ZANZEL_DATA = $dataDir
        $capLog = Join-Path $dataDir "zanzel.log"
        $cap = Start-Process -FilePath $exe -PassThru
        $capUrl = Wait-ForService -ProcessId $cap.Id -LogPath $capLog -TimeoutSeconds $StartupTimeoutSeconds
        $capWindow = Wait-ForWindow -ProcessId $cap.Id -TimeoutSeconds $StartupTimeoutSeconds
        if ($capUrl -and $capWindow) {
            Start-Sleep -Seconds 4
            $target = Join-Path $shots ($variant.name + ".png")
            $okShot = Save-ClientScreenshot -Handle $capWindow.Handle -Path $target
            Check ("capture " + $variant.name) $okShot $target
        } else {
            Check ("capture " + $variant.name) $false "app or window did not come up"
        }
        try { $cap.CloseMainWindow() | Out-Null } catch { }
        Start-Sleep -Seconds 1
        if (-not $cap.HasExited) { Stop-Process -Id $cap.Id -Force }
        Start-Sleep -Seconds 1
    }
}

$script:checks | ConvertTo-Json | Set-Content (Join-Path $OutDir "checks.json")

# The app has no console, so its own log is the only place a crash shows up.
if (Test-Path -LiteralPath $logPath) {
    Write-Host ""
    Write-Host "--- app log, last 15 lines ---"
    Get-Content -LiteralPath $logPath -Tail 15 | ForEach-Object { Write-Host $_ }
    Write-Host "--- end of app log ---"
}

Write-Host ""
Write-Host "$($script:checks.Count - $script:failures.Count)/$($script:checks.Count) checks passed"
if ($script:failures.Count -gt 0) {
    Write-Host "failed: $($script:failures -join ', ')"
    exit 1
}
exit 0
