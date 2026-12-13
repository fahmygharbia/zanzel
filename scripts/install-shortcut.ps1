# Creates the Zanzel shortcuts: one on the Desktop, one in the Start menu.
# Run by "Install Zanzel.bat". Nothing is installed system-wide and nothing is registered.

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root 'app\Zanzel.Api.exe'

if (-not (Test-Path -LiteralPath $exe)) {
    Write-Host ""
    Write-Host "  Zanzel.Api.exe was not found in the app folder next to this script." -ForegroundColor Red
    Write-Host "  Unpack the whole zip again, then run Install Zanzel.bat."
    Write-Host ""
    exit 1
}

$shell = New-Object -ComObject WScript.Shell

function New-ZanzelShortcut([string]$path) {
    $shortcut = $shell.CreateShortcut($path)
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = Split-Path -Parent $exe
    $shortcut.IconLocation = "$exe,0"
    $shortcut.Description = 'Zanzel - download anything from any public link'
    $shortcut.WindowStyle = 7           # start minimised, the app opens in the browser
    $shortcut.Save()
    Write-Host "  created $path"
}

$desktop = [Environment]::GetFolderPath('Desktop')
$programs = [Environment]::GetFolderPath('Programs')

New-ZanzelShortcut (Join-Path $desktop 'Zanzel.lnk')

if ($programs -and (Test-Path -LiteralPath $programs)) {
    $startFolder = Join-Path $programs 'Zanzel'
    if (-not (Test-Path -LiteralPath $startFolder)) { New-Item -ItemType Directory -Path $startFolder | Out-Null }
    New-ZanzelShortcut (Join-Path $startFolder 'Zanzel.lnk')
}

Write-Host ""
Write-Host "  Done. Zanzel is on your Desktop and in the Start menu."
Write-Host ""
