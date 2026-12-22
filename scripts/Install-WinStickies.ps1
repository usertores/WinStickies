[CmdletBinding()]
param(
    [string]$SourceDir = "",
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\WinStickies"),
    [string]$AppVersion = "1.0.1",
    [switch]$Launch
)

$ErrorActionPreference = "Stop"

# If no SourceDir was provided, build/publish from the repository root
if ([string]::IsNullOrWhiteSpace($SourceDir)) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $csproj = Join-Path $repoRoot "src\WinStickies.App\WinStickies.App.csproj"
    if (-not (Test-Path $csproj)) {
        throw "No se encontro $csproj. Especifica -SourceDir con una carpeta publicada."
    }

    # The compiled TipTap editor is not versioned: build it when missing or older than its sources,
    # otherwise notes would open without an editor.
    $editorIndex = Join-Path $repoRoot "src\WinStickies.App\Assets\editor\index.html"
    $editorSource = Join-Path $repoRoot "src\editor-web"
    $newestSource = Get-ChildItem -Path (Join-Path $editorSource "src"), (Join-Path $editorSource "index.html"), (Join-Path $editorSource "package-lock.json") -Recurse -File |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    if (-not (Test-Path $editorIndex) -or (Get-Item $editorIndex).LastWriteTimeUtc -lt $newestSource.LastWriteTimeUtc) {
        if (-not (Get-Command npm.cmd -ErrorAction SilentlyContinue)) {
            throw "Falta compilar el editor (src\editor-web) y no se encontro npm. Instala Node.js 20 o posterior y vuelve a ejecutar el instalador."
        }

        Write-Host "Compilando el editor (src\editor-web)..."
        Push-Location $editorSource
        try {
            & npm.cmd ci --no-audit --no-fund
            if ($LASTEXITCODE -ne 0) { throw "Error en npm ci (codigo $LASTEXITCODE)." }
            & npm.cmd run build
            if ($LASTEXITCODE -ne 0) { throw "Error al compilar el editor (codigo $LASTEXITCODE)." }
        }
        finally {
            Pop-Location
        }
    }

    Write-Host "Publicando WinStickies (Release win-x64)..."
    & dotnet publish $csproj -c Release -r win-x64 --self-contained false
    if ($LASTEXITCODE -ne 0) {
        throw "Error en dotnet publish (codigo $LASTEXITCODE)."
    }

    $SourceDir = Join-Path $repoRoot "src\WinStickies.App\bin\Release\net10.0-windows\win-x64\publish"
}

$sourceExe = Join-Path $SourceDir "WinStickies.exe"
if (-not (Test-Path $sourceExe)) {
    throw "No se encontro WinStickies.exe en '$SourceDir'."
}

# Stop running instances cleanly before replacing files
foreach ($procName in @("WinStickies", "WinStickies.App")) {
    $running = Get-Process -Name $procName -ErrorAction SilentlyContinue
    if ($running) {
        Write-Host "Cerrando instancias activas de $procName..."
        $running | Stop-Process -Force
        Start-Sleep -Milliseconds 400
    }
}

# Copy files into clean per-user install folder
if (Test-Path $InstallDir) {
    Remove-Item -Path $InstallDir -Recurse -Force
}
New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Copy-Item -Path (Join-Path $SourceDir "*") -Destination $InstallDir -Recurse -Force

# Copy uninstaller alongside installed binaries
$localUninstall = Join-Path $PSScriptRoot "Uninstall-WinStickies.ps1"
$installedUninstall = Join-Path $InstallDir "Uninstall-WinStickies.ps1"
if (Test-Path $localUninstall) {
    Copy-Item -Path $localUninstall -Destination $installedUninstall -Force
}

$installedExe = Join-Path $InstallDir "WinStickies.exe"

# Create Start Menu shortcut
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
New-Item -ItemType Directory -Path $startMenuDir -Force | Out-Null
$shortcutPath = Join-Path $startMenuDir "WinStickies.lnk"

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $installedExe
$shortcut.WorkingDirectory = $InstallDir
$shortcut.IconLocation = "$installedExe,0"
$shortcut.Description = "WinStickies - Notas adhesivas nativas para Windows 11"
$shortcut.Save()

# Register in Windows Installed Apps (per-user HKCU\...\Uninstall\WinStickies)
$uninstallRegPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WinStickies"
New-Item -Path $uninstallRegPath -Force | Out-Null

$sizeBytes = (Get-ChildItem -Path $InstallDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
$sizeKb = [int][Math]::Ceiling($sizeBytes / 1KB)

Set-ItemProperty -Path $uninstallRegPath -Name "DisplayName" -Value "WinStickies"
Set-ItemProperty -Path $uninstallRegPath -Name "DisplayVersion" -Value $AppVersion
Set-ItemProperty -Path $uninstallRegPath -Name "Publisher" -Value "WinStickies"
Set-ItemProperty -Path $uninstallRegPath -Name "DisplayIcon" -Value "$installedExe,0"
Set-ItemProperty -Path $uninstallRegPath -Name "InstallLocation" -Value $InstallDir
Set-ItemProperty -Path $uninstallRegPath -Name "InstallDate" -Value (Get-Date -Format "yyyyMMdd")
Set-ItemProperty -Path $uninstallRegPath -Name "EstimatedSize" -Type DWord -Value $sizeKb
Set-ItemProperty -Path $uninstallRegPath -Name "NoModify" -Type DWord -Value 1
Set-ItemProperty -Path $uninstallRegPath -Name "NoRepair" -Type DWord -Value 1
Set-ItemProperty -Path $uninstallRegPath -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$installedUninstall`""

# If auto-start with Windows was already enabled, update it to the installed exe path
$runRegPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$existingRun = (Get-ItemProperty -Path $runRegPath -Name "WinStickies" -ErrorAction SilentlyContinue).WinStickies
if (-not [string]::IsNullOrWhiteSpace($existingRun)) {
    Set-ItemProperty -Path $runRegPath -Name "WinStickies" -Value "`"$installedExe`""
}

Write-Host "WinStickies v$AppVersion instalado correctamente en: $InstallDir"
Write-Host "Acceso directo en Menu Inicio: $shortcutPath"

if ($Launch) {
    Start-Process -FilePath $installedExe -WorkingDirectory $InstallDir
}
