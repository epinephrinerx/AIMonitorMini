[CmdletBinding()]
param(
    [string]$IsccPath = "",
    [switch]$SkipInstaller,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$RepoRoot = $PSScriptRoot

function Get-AppVersion {
    $propsPath = Join-Path $RepoRoot "Directory.Build.props"
    [xml]$xml = Get-Content -Path $propsPath -Raw -Encoding UTF8
    $group = $xml.Project.PropertyGroup | Where-Object { $null -ne $_.PSObject.Properties['VersionPrefix'] } | Select-Object -First 1
    $version = if ($group) { $group.VersionPrefix } else { $null }
    if ([string]::IsNullOrWhiteSpace($version)) {
        throw "Could not read VersionPrefix from Directory.Build.props"
    }
    return $version.Trim()
}

function Ensure-PinnedFile {
    param(
        [string]$Name,
        [string]$Url,
        [string]$ExpectedSha256,
        [string]$DestinationPath
    )

    $destDir = Split-Path -Parent $DestinationPath
    if (-not (Test-Path $destDir)) {
        New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    }

    if (Test-Path $DestinationPath) {
        $existingHash = (Get-FileHash -Path $DestinationPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($existingHash -eq $ExpectedSha256.ToLowerInvariant()) {
            Write-Host "Using cached $Name ($existingHash)"
            return
        }
        Write-Host "Cached $Name hash mismatch; re-downloading..."
        Remove-Item -Path $DestinationPath -Force
    }

    Write-Host "Downloading $Name from $Url..."
    Invoke-WebRequest -Uri $Url -OutFile $DestinationPath -UseBasicParsing

    $actualHash = (Get-FileHash -Path $DestinationPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $ExpectedSha256.ToLowerInvariant()) {
        Remove-Item -Path $DestinationPath -Force -ErrorAction SilentlyContinue
        throw "SHA-256 mismatch for ${Name}: expected $ExpectedSha256, got $actualHash"
    }
}

function Resolve-IsccPath {
    param([string]$ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (Test-Path $ExplicitPath) { return $ExplicitPath }
        throw "ISCC.exe not found at specified path: $ExplicitPath"
    }

    $cmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
        "D:\Dev\Apps\AIMonitor\artifacts\tools\inno\compiler\ISCC.exe",
        "D:\Dev\Apps\AIMonitor2.0\artifacts\tools\inno\compiler\ISCC.exe"
    )

    foreach ($candidate in $candidates) {
        if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path $candidate)) {
            return $candidate
        }
    }

    throw "ISCC.exe not found. Install Inno Setup 6 or pass -IsccPath."
}

$appVersion = Get-AppVersion
Write-Host "Building AIMonitor Mini $appVersion"

$pinsPath = Join-Path $RepoRoot "third_party\pins.json"
$pins = Get-Content -Path $pinsPath -Raw -Encoding UTF8 | ConvertFrom-Json

$downloadsDir = Join-Path $RepoRoot "third_party\downloads"
$esptoolZip = Join-Path $downloadsDir $pins.esptool.fileName
$firmwareBin = Join-Path $downloadsDir $pins.firmware.fileName

Ensure-PinnedFile -Name $pins.esptool.fileName -Url $pins.esptool.url -ExpectedSha256 $pins.esptool.sha256 -DestinationPath $esptoolZip
Ensure-PinnedFile -Name $pins.firmware.fileName -Url $pins.firmware.url -ExpectedSha256 $pins.firmware.sha256 -DestinationPath $firmwareBin

$extractDir = Join-Path $downloadsDir "esptool-extracted"
if (Test-Path $extractDir) {
    Remove-Item -Path $extractDir -Recurse -Force
}
Expand-Archive -Path $esptoolZip -DestinationPath $extractDir -Force

$esptoolExe = Get-ChildItem -Path $extractDir -Filter "esptool.exe" -Recurse | Select-Object -First 1
if (-not $esptoolExe) {
    throw "esptool.exe not found inside $esptoolZip"
}

$slnPath = Join-Path $RepoRoot "AIMonitorMini.sln"
dotnet build $slnPath -c Release -warnaserror
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

if (-not $SkipTests) {
    dotnet test $slnPath -c Release --no-build
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed" }
}

$publishDir = Join-Path $RepoRoot "publish\win-x64"
if (Test-Path $publishDir) {
    Remove-Item -Path $publishDir -Recurse -Force
}

$trayProj = Join-Path $RepoRoot "src\AIMonitorMini.Tray\AIMonitorMini.Tray.csproj"
dotnet publish $trayProj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

$esptoolDestDir = Join-Path $publishDir "tools\esptool"
New-Item -ItemType Directory -Path $esptoolDestDir -Force | Out-Null
Copy-Item -Path $esptoolExe.FullName -Destination (Join-Path $esptoolDestDir "esptool.exe") -Force

$firmwareDestDir = Join-Path $publishDir "firmware"
New-Item -ItemType Directory -Path $firmwareDestDir -Force | Out-Null
Copy-Item -Path $firmwareBin -Destination (Join-Path $firmwareDestDir $pins.firmware.fileName) -Force

$installerOutDir = Join-Path $RepoRoot "installer_out"
if (Test-Path $installerOutDir) {
    Get-ChildItem -Path $installerOutDir -File | Where-Object { $_.Name -match '^AIMonitorMini \d+\.\d+\.\d+\.exe$' } | Remove-Item -Force
}

if (-not $SkipInstaller) {
    $iscc = Resolve-IsccPath -ExplicitPath $IsccPath
    $issPath = Join-Path $RepoRoot "installer\AIMonitorMini.iss"
    & $iscc "/DAppVersion=$appVersion" $issPath
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
}

Write-Host "Build completed successfully."
