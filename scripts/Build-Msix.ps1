[CmdletBinding()]
param(
    [string]$Version = "1.0.1.0",

    [ValidateSet("x64", "arm64")]
    [string]$Architecture = "x64",

    [string]$PackageName = "WinStickies.App",

    [string]$Publisher = "CN=WinStickiesDev",

    [string]$PublisherDisplayName = "WinStickies",

    [string]$OutputDir = "artifacts\msix",

    [switch]$SelfSign,

    [switch]$SkipEditorBuild
)

$ErrorActionPreference = "Stop"

# Normalize 3-part versions (e.g. 1.0.1) to 4-part MSIX versions (1.0.1.0)
if ($Version -match '^\d+\.\d+\.\d+$') {
    $Version = "$Version.0"
}
if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$') {
    throw "Invalid -Version '$Version'. MSIX requires a 4-part numeric version such as '1.0.1.0'."
}

function Find-WindowsSdkTool {
    param(
        [Parameter(Mandatory = $true)]
        [string]$ToolName,

        [switch]$Optional
    )

    $kitsBinRoot = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    if (Test-Path $kitsBinRoot) {
        $versionDirs = Get-ChildItem -Path $kitsBinRoot -Directory |
            Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
            Sort-Object { [version]$_.Name } -Descending

        foreach ($dir in $versionDirs) {
            foreach ($archFolder in @("x64", "arm64", "x86")) {
                $candidate = Join-Path $dir.FullName "$archFolder\$ToolName"
                if (Test-Path $candidate) {
                    return $candidate
                }
            }
        }
    }

    $fromPath = Get-Command $ToolName -ErrorAction SilentlyContinue
    if ($fromPath) {
        return $fromPath.Source
    }

    if ($Optional) {
        return $null
    }

    throw "Could not find $ToolName in Windows SDK ('$kitsBinRoot\*\x64') or PATH. Install the Windows 10/11 SDK."
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$csprojPath = Join-Path $repoRoot "src\WinStickies.App\WinStickies.App.csproj"
$manifestTemplatePath = Join-Path $repoRoot "packaging\msix\AppxManifest.xml"
$msixAssetsDir = Join-Path $repoRoot "packaging\msix\Assets"

if (-not (Test-Path $csprojPath)) {
    throw "Could not find project file at '$csprojPath'."
}
if (-not (Test-Path $manifestTemplatePath)) {
    throw "Could not find MSIX manifest template at '$manifestTemplatePath'."
}
if (-not (Test-Path $msixAssetsDir)) {
    throw "Could not find MSIX visual assets folder at '$msixAssetsDir'."
}

$resolvedOutputDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) {
    $OutputDir
}
else {
    Join-Path $repoRoot $OutputDir
}
New-Item -ItemType Directory -Path $resolvedOutputDir -Force | Out-Null

$makeAppxPath = Find-WindowsSdkTool -ToolName "makeappx.exe"
$makePriPath = Find-WindowsSdkTool -ToolName "makepri.exe" -Optional
$signToolPath = if ($SelfSign) { Find-WindowsSdkTool -ToolName "signtool.exe" } else { $null }

Write-Host "Using MakeAppx: $makeAppxPath"
if ($makePriPath) {
    Write-Host "Using MakePri : $makePriPath"
}
if ($signToolPath) {
    Write-Host "Using SignTool: $signToolPath"
}

# Build the local TipTap editor if missing or stale (unless -SkipEditorBuild)
if (-not $SkipEditorBuild) {
    $editorIndex = Join-Path $repoRoot "src\WinStickies.App\Assets\editor\index.html"
    $editorSource = Join-Path $repoRoot "src\editor-web"
    $newestSource = Get-ChildItem -Path (Join-Path $editorSource "src"), (Join-Path $editorSource "index.html"), (Join-Path $editorSource "package-lock.json") -Recurse -File |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1

    if (-not (Test-Path $editorIndex) -or ($newestSource -and (Get-Item $editorIndex).LastWriteTimeUtc -lt $newestSource.LastWriteTimeUtc)) {
        if (-not (Get-Command npm.cmd -ErrorAction SilentlyContinue)) {
            throw "The rich-text editor (src\editor-web) needs to be built, but npm was not found. Install Node.js 20+ or pass -SkipEditorBuild if already built."
        }

        Write-Host "Building rich-text editor (src\editor-web)..."
        Push-Location $editorSource
        try {
            & npm.cmd ci --no-audit --no-fund
            if ($LASTEXITCODE -ne 0) { throw "npm ci failed (exit code $LASTEXITCODE)." }
            & npm.cmd run build
            if ($LASTEXITCODE -ne 0) { throw "npm run build failed (exit code $LASTEXITCODE)." }
        }
        finally {
            Pop-Location
        }
    }
    else {
        Write-Host "Editor bundle is up to date ($editorIndex)."
    }
}

$workRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("WinStickies-MSIX-" + [Guid]::NewGuid().ToString("N"))
$stagingDir = Join-Path $workRoot "staging"
$priInputDir = Join-Path $workRoot "pri-input"
$priConfigPath = Join-Path $workRoot "priconfig.xml"
$priOutputPath = Join-Path $workRoot "resources.pri"
$outputMsixPath = Join-Path $resolvedOutputDir "WinStickies-$Version-$Architecture.msix"

try {
    New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null

    Write-Host "Publishing WinStickies (Release, win-$Architecture, self-contained)..."
    & dotnet publish $csprojPath `
        -c Release `
        -r "win-$Architecture" `
        --self-contained true `
        -p:PublishReadyToRun=false `
        -p:Version=$Version `
        -o $stagingDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed (exit code $LASTEXITCODE)."
    }

    # Verify required runtime outputs exist in staging
    if (-not (Test-Path (Join-Path $stagingDir "WinStickies.exe"))) {
        throw "Published output is missing WinStickies.exe in '$stagingDir'."
    }
    if (-not (Test-Path (Join-Path $stagingDir "Assets\editor\index.html"))) {
        throw "Published output is missing Assets\editor\index.html. Build src\editor-web first or omit -SkipEditorBuild."
    }

    # Copy MSIX visual assets into staging\Assets
    $stagingAssetsDir = Join-Path $stagingDir "Assets"
    New-Item -ItemType Directory -Path $stagingAssetsDir -Force | Out-Null
    Copy-Item -Path (Join-Path $msixAssetsDir "*") -Destination $stagingAssetsDir -Force

    # Render processed AppxManifest.xml into staging root (UTF-8 without BOM)
    $manifestXml = Get-Content -Path $manifestTemplatePath -Raw -Encoding UTF8
    $manifestXml = $manifestXml.Replace("{{PACKAGE_NAME}}", [System.Security.SecurityElement]::Escape($PackageName))
    $manifestXml = $manifestXml.Replace("{{PUBLISHER}}", [System.Security.SecurityElement]::Escape($Publisher))
    $manifestXml = $manifestXml.Replace("{{VERSION}}", [System.Security.SecurityElement]::Escape($Version))
    $manifestXml = $manifestXml.Replace("{{ARCH}}", [System.Security.SecurityElement]::Escape($Architecture))
    $manifestXml = $manifestXml.Replace("{{PUBLISHER_DISPLAY_NAME}}", [System.Security.SecurityElement]::Escape($PublisherDisplayName))

    $stagingManifestPath = Join-Path $stagingDir "AppxManifest.xml"
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($stagingManifestPath, $manifestXml, $utf8NoBom)

    # Generate resources.pri from ONLY the MSIX visual assets so Windows resolves unplated taskbar/Start icons
    # cleanly without tripping over .NET satellite culture DLL folders.
    if ($makePriPath) {
        Write-Host "Generating resources.pri for MSIX visual assets..."
        New-Item -ItemType Directory -Path (Join-Path $priInputDir "Assets") -Force | Out-Null
        Copy-Item -Path (Join-Path $msixAssetsDir "*") -Destination (Join-Path $priInputDir "Assets") -Force

        & $makePriPath createconfig /cf $priConfigPath /dq en-US /pv 10.0.0 /o | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "makepri createconfig failed (exit code $LASTEXITCODE)."
        }

        & $makePriPath new /pr $priInputDir /cf $priConfigPath /mn $stagingManifestPath /of $priOutputPath /o | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "makepri new failed (exit code $LASTEXITCODE)."
        }

        Copy-Item -Path $priOutputPath -Destination (Join-Path $stagingDir "resources.pri") -Force
    }

    Write-Host "Packing MSIX package: $outputMsixPath"
    & $makeAppxPath pack /o /d $stagingDir /p $outputMsixPath
    if ($LASTEXITCODE -ne 0) {
        throw "makeappx pack failed (exit code $LASTEXITCODE)."
    }

    if ($SelfSign) {
        Write-Host "Self-signing MSIX for local testing (Subject: $Publisher)..."
        $now = Get-Date
        $cert = Get-ChildItem -Path "Cert:\CurrentUser\My" |
            Where-Object {
                $_.Subject -eq $Publisher -and
                $_.HasPrivateKey -and
                $_.NotAfter -gt $now.AddDays(1) -and
                ($_.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq "1.3.6.1.5.5.7.3.3" })
            } |
            Sort-Object NotAfter -Descending |
            Select-Object -First 1

        if (-not $cert) {
            Write-Host "Creating local self-signed Code Signing certificate in Cert:\CurrentUser\My..."
            $cert = New-SelfSignedCertificate `
                -Type Custom `
                -Subject $Publisher `
                -KeyUsage DigitalSignature `
                -FriendlyName "WinStickies Dev Signing" `
                -CertStoreLocation "Cert:\CurrentUser\My" `
                -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
        }
        else {
            Write-Host "Reusing existing local certificate: $($cert.Thumbprint)"
        }

        & $signToolPath sign /fd SHA256 /sha1 $cert.Thumbprint /s My $outputMsixPath
        if ($LASTEXITCODE -ne 0) {
            throw "signtool sign failed (exit code $LASTEXITCODE)."
        }

        $cerPath = Join-Path $resolvedOutputDir "WinStickies-DevCert.cer"
        Export-Certificate -Cert $cert -FilePath $cerPath -Force | Out-Null
        Write-Host "Exported public certificate: $cerPath"
    }

    $msixInfo = Get-Item -Path $outputMsixPath
    $sizeMb = [Math]::Round($msixInfo.Length / 1MB, 2)
    $sha256 = (Get-FileHash -Path $outputMsixPath -Algorithm SHA256).Hash

    Write-Host ""
    Write-Host "============================================================"
    Write-Host "MSIX package created successfully"
    Write-Host "  Path   : $($msixInfo.FullName)"
    Write-Host "  Size   : $sizeMb MB ($($msixInfo.Length) bytes)"
    Write-Host "  SHA256 : $sha256"
    Write-Host "  Signed : $(if ($SelfSign) { 'Yes (local self-signed dev cert)' } else { 'No (unsigned - ready for Microsoft Store)' })"
    Write-Host "============================================================"
    Write-Host ""

    if ($SelfSign) {
        Write-Host "Local sideloading instructions:"
        Write-Host "  1. Trust the dev certificate once (Admin PowerShell):"
        Write-Host "     Import-Certificate -FilePath `"$(Join-Path $resolvedOutputDir 'WinStickies-DevCert.cer')`" -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
        Write-Host "  2. Install the package:"
        Write-Host "     Add-AppxPackage -Path `"$($msixInfo.FullName)`""
        Write-Host "  Note: Do NOT upload self-signed packages to Partner Center; rebuild without -SelfSign for Microsoft Store submission."
    }
    else {
        Write-Host "Microsoft Store submission instructions:"
        Write-Host "  - Upload this unsigned .msix directly in Partner Center (Microsoft signs Store packages automatically)."
        Write-Host "  - Make sure -PackageName, -Publisher, and -PublisherDisplayName match your Partner Center App Identity."
        Write-Host "  - For local sideloading or WACK testing, re-run with -SelfSign."
    }
}
finally {
    if (Test-Path $workRoot) {
        Remove-Item -Path $workRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
