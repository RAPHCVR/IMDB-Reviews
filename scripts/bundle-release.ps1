param(
    [string]$Configuration = "Release",
    [string]$RuntimeIdentifier = "win-x64",
    [string]$OutputRoot = "",
    [switch]$SkipMsix
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $projectRoot "artifacts\release"
}

$publishWorkerScript = Join-Path $projectRoot "scripts\publish-worker.ps1"
$publishAppScript = Join-Path $projectRoot "scripts\publish-app.ps1"
$publishMsixScript = Join-Path $projectRoot "scripts\publish-msix.ps1"

$portableSource = Join-Path $projectRoot ("artifacts\app\" + $RuntimeIdentifier)
$msixPackagesRoot = Join-Path $projectRoot "artifacts\msix\packages"
$msixCertPath = Join-Path $projectRoot "artifacts\msix\certs\ImdbAiDesktop.cer"

$portableReleaseDir = Join-Path $OutputRoot "portable"
$msixReleaseDir = Join-Path $OutputRoot "msix"
$portableZipPath = Join-Path $OutputRoot ("ImdbAiDesktop-" + $RuntimeIdentifier + "-portable.zip")
$msixZipPath = Join-Path $OutputRoot ("ImdbAiDesktop-" + $RuntimeIdentifier + "-msix.zip")
$readmePath = Join-Path $OutputRoot "README.txt"

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

Write-Host "Publishing worker executable..."
& $publishWorkerScript -Configuration $Configuration
if ($LASTEXITCODE -ne 0) {
    throw "Worker publish failed."
}

Write-Host "Publishing self-contained app..."
& $publishAppScript -Configuration $Configuration -RuntimeIdentifier $RuntimeIdentifier
if ($LASTEXITCODE -ne 0) {
    throw "App publish failed."
}

if (-not $SkipMsix) {
    Write-Host "Publishing signed MSIX package..."
    & $publishMsixScript -Configuration $Configuration -RuntimeIdentifier $RuntimeIdentifier
    if ($LASTEXITCODE -ne 0) {
        throw "MSIX publish failed."
    }
}

if (Test-Path $portableReleaseDir) {
    Remove-Item $portableReleaseDir -Recurse -Force
}

if (Test-Path $msixReleaseDir) {
    Remove-Item $msixReleaseDir -Recurse -Force
}

if (Test-Path $portableZipPath) {
    Remove-Item $portableZipPath -Force
}

if (Test-Path $msixZipPath) {
    Remove-Item $msixZipPath -Force
}

New-Item -ItemType Directory -Path $portableReleaseDir -Force | Out-Null
if (-not $SkipMsix) {
    New-Item -ItemType Directory -Path $msixReleaseDir -Force | Out-Null
}

Write-Host "Copying portable publish output..."
Copy-Item $portableSource (Join-Path $portableReleaseDir "ImdbAiDesktop") -Recurse -Force

if (-not $SkipMsix) {
    $latestMsixPackageDir = Get-ChildItem -Path $msixPackagesRoot -Directory |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($null -eq $latestMsixPackageDir) {
        throw "No MSIX package directory found in $msixPackagesRoot"
    }

    Write-Host "Copying MSIX package bundle..."
    Copy-Item $latestMsixPackageDir.FullName (Join-Path $msixReleaseDir $latestMsixPackageDir.Name) -Recurse -Force

    if (Test-Path $msixCertPath) {
        Copy-Item $msixCertPath (Join-Path $msixReleaseDir "ImdbAiDesktop.cer") -Force
    }
}

$readme = @"
IMDb AI Desktop release bundle

Portable:
1. Open the portable folder.
2. Extract the portable folder anywhere you can write files.
3. Run ImdbAiDesktop.exe.

Notes:
- This bundle targets $RuntimeIdentifier.
- The portable build is self-contained and includes imdb_worker.exe.
- The portable build keeps its local database, settings, and secrets in the portable-data folder next to the exe.
"@

if (-not $SkipMsix) {
    $readme += @"

MSIX install:
1. Open the msix folder.
2. Run Add-AppDevPackage.ps1 or Install.ps1.
3. If Windows asks for the certificate, install ImdbAiDesktop.cer for the current user.

MSIX note:
- The MSIX package is better for a cleaner, more permanent install.
"@
}

Set-Content -Path $readmePath -Value $readme -Encoding ASCII

Write-Host "Creating zip archives..."
Compress-Archive -Path (Join-Path $portableReleaseDir "*") -DestinationPath $portableZipPath -Force
if (-not $SkipMsix) {
    Compress-Archive -Path (Join-Path $msixReleaseDir "*") -DestinationPath $msixZipPath -Force
}

Write-Host "Release bundle ready in $OutputRoot"
