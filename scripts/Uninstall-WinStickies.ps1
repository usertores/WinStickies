[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\WinStickies"),
    [switch]$PurgeData
)

$ErrorActionPreference = "SilentlyContinue"

foreach ($procName in @("WinStickies", "WinStickies.App")) {
    Get-Process -Name $procName | Stop-Process -Force
}
Start-Sleep -Milliseconds 400

$shortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\WinStickies.lnk"
if (Test-Path $shortcutPath) {
    Remove-Item -Path $shortcutPath -Force
}

Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "WinStickies"
Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WinStickies" -Recurse -Force

if ($PurgeData) {
    $dataDir = Join-Path $env:LOCALAPPDATA "WinStickies"
    if (Test-Path $dataDir) {
        Remove-Item -Path $dataDir -Recurse -Force
    }
}

if (Test-Path $InstallDir) {
    # Defer removal briefly if invoked from inside $InstallDir
    $cmd = "Start-Sleep -Milliseconds 500; Remove-Item -LiteralPath '$InstallDir' -Recurse -Force -ErrorAction SilentlyContinue"
    Start-Process -FilePath "powershell.exe" -ArgumentList @("-NoProfile", "-WindowStyle", "Hidden", "-Command", $cmd)
}

Write-Host "WinStickies has been uninstalled."
