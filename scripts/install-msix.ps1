param(
    [string]$MsixPath = "",
    [string]$CertificatePath = "",
    [string]$PackageName = "",
    [switch]$Launch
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

$existingPackages = Get-AppxPackage -Name $PackageName -ErrorAction SilentlyContinue
foreach ($existingPackage in $existingPackages) {
    Remove-AppxPackage -Package $existingPackage.PackageFullName -ErrorAction SilentlyContinue
}

if (Test-Path $appDevInstallScript) {
    & powershell -ExecutionPolicy Bypass -File $appDevInstallScript -Force -CertificatePath $CertificatePath
    if ($LASTEXITCODE -ne 0) {
        throw "Add-AppDevPackage.ps1 failed to install the MSIX package."
    }
}
else {
    Import-Certificate -FilePath $CertificatePath -CertStoreLocation "Cert:\CurrentUser\TrustedPeople" | Out-Null
    Import-Certificate -FilePath $CertificatePath -CertStoreLocation "Cert:\CurrentUser\Root" | Out-Null
    Add-AppxPackage -Path $MsixPath -ForceApplicationShutdown
}

$package = Get-AppxPackage -Name $PackageName |
    Sort-Object Version -Descending |
    Select-Object -First 1

if ($null -eq $package) {
    throw "Package $PackageName was not found after installation."
}

Write-Host "Installed package $($package.PackageFullName)"

if ($Launch) {
    $aumid = "$($package.PackageFamilyName)!App"
    Start-Process explorer.exe "shell:AppsFolder\$aumid"
}
