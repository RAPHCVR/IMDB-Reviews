param(
    [string]$MsixPath = "",
    [string]$CertificatePath = "",
    [string]$PackageName = "",
    [switch]$RequireInstall,
    [switch]$KeepInstalled
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $projectRoot "Package.appxmanifest"

if ([string]::IsNullOrWhiteSpace($MsixPath)) {
    $MsixPath = Get-ChildItem -Path (Join-Path $projectRoot "artifacts\msix\packages") -Recurse -Filter *.msix |
        Sort-Object LastWriteTime -Descending |
        Select-Object -ExpandProperty FullName -First 1
}

if ([string]::IsNullOrWhiteSpace($CertificatePath)) {
    $CertificatePath = Join-Path $projectRoot "artifacts\msix\certs\ImdbAiDesktop.cer"
}

if ([string]::IsNullOrWhiteSpace($PackageName)) {
    [xml]$manifest = Get-Content -Path $manifestPath
    $PackageName = $manifest.Package.Identity.Name
}

if (-not (Test-Path $MsixPath)) {
    throw "MSIX package not found: $MsixPath"
}

if (-not (Test-Path $CertificatePath)) {
    throw "Certificate not found: $CertificatePath"
}

$packageFolder = Split-Path -Parent $MsixPath
$appDevInstallScript = Join-Path $packageFolder "Add-AppDevPackage.ps1"

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($MsixPath)
try {
    $hasWorkerSidecar = $archive.Entries.FullName -contains "imdb_worker.exe"
}
finally {
    $archive.Dispose()
}

if (-not $hasWorkerSidecar) {
    throw "MSIX validation failed: imdb_worker.exe is missing from the package."
}

$signature = Get-AuthenticodeSignature -FilePath $MsixPath
if ($signature.Status -ne "Valid") {
    throw "MSIX validation failed: package signature status is $($signature.Status)."
}

if (-not (Test-Path $appDevInstallScript)) {
    throw "MSIX validation failed: Add-AppDevPackage.ps1 is missing from $packageFolder"
}

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).
    IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    if ($RequireInstall) {
        throw "Full MSIX install validation requires an elevated PowerShell session or a trusted production signing certificate."
    }

    Write-Host "MSIX package, signature, worker sidecar, certificate, and Add-AppDevPackage script all validated."
    Write-Host "Full install validation was skipped because the current PowerShell session is not elevated."
    exit 0
}

Get-Process ImdbAiDesktop -ErrorAction SilentlyContinue | Stop-Process -Force

$existingPackages = Get-AppxPackage -Name $PackageName -ErrorAction SilentlyContinue
foreach ($existingPackage in $existingPackages) {
    Remove-AppxPackage -Package $existingPackage.PackageFullName -ErrorAction SilentlyContinue
}

& powershell -ExecutionPolicy Bypass -File $appDevInstallScript -Force
if ($LASTEXITCODE -ne 0) {
    throw "Add-AppDevPackage.ps1 failed to install the MSIX package."
}

$package = Get-AppxPackage -Name $PackageName |
    Sort-Object Version -Descending |
    Select-Object -First 1

if ($null -eq $package) {
    throw "Installed package $PackageName was not found after Add-AppxPackage."
}

$aumid = "$($package.PackageFamilyName)!App"
Start-Process explorer.exe "shell:AppsFolder\$aumid"

$windowProcess = $null
for ($attempt = 0; $attempt -lt 100; $attempt++) {
    Start-Sleep -Milliseconds 200
    $windowProcess = Get-Process ImdbAiDesktop -ErrorAction SilentlyContinue |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_.MainWindowTitle) } |
        Select-Object -First 1
    if ($null -ne $windowProcess) {
        break
    }
}

if ($null -eq $windowProcess) {
    throw "Installed MSIX package did not open a visible IMDb AI Desktop window."
}

Write-Host "Installed MSIX package launched successfully with window '$($windowProcess.MainWindowTitle)'."

if (-not $KeepInstalled) {
    Stop-Process -Id $windowProcess.Id -Force -ErrorAction SilentlyContinue
    Remove-AppxPackage -Package $package.PackageFullName
    Write-Host "Removed validation package $($package.PackageFullName)."
}
