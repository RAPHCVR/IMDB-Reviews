param(
    [string]$PackageName = ""
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $projectRoot "Package.appxmanifest"

if ([string]::IsNullOrWhiteSpace($PackageName)) {
    [xml]$manifest = Get-Content -Path $manifestPath
    $PackageName = $manifest.Package.Identity.Name
}

Get-Process ImdbAiDesktop -ErrorAction SilentlyContinue | Stop-Process -Force

$packages = Get-AppxPackage -Name $PackageName -ErrorAction SilentlyContinue
if (-not $packages) {
    Write-Host "No installed package found for $PackageName"
    exit 0
}

foreach ($package in $packages) {
    Remove-AppxPackage -Package $package.PackageFullName
    Write-Host "Removed package $($package.PackageFullName)"
}
