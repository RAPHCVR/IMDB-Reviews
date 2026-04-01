param(
    [string]$Configuration = "Release",
    [string]$RuntimeIdentifier = "win-x64",
    [string]$OutputRoot = "",
    [string]$WorkerExePath = "",
    [string]$CertificatePassword = "ImdbAiDesktopLocal!"
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $projectRoot "ImdbAiDesktop.csproj"
$manifestPath = Join-Path $projectRoot "Package.appxmanifest"
$publishWorkerScript = Join-Path $projectRoot "scripts\publish-worker.ps1"

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $projectRoot "artifacts\msix"
}

if ([string]::IsNullOrWhiteSpace($WorkerExePath)) {
    $WorkerExePath = Join-Path $projectRoot "artifacts\worker\dist\imdb_worker.exe"
}

if (-not (Test-Path $WorkerExePath)) {
    Write-Host "Worker executable not found, publishing worker first..."
    & powershell -ExecutionPolicy Bypass -File $publishWorkerScript
    if ($LASTEXITCODE -ne 0) {
        throw "Worker publish failed before MSIX packaging."
    }
}

if (-not (Test-Path $WorkerExePath)) {
    throw "Worker executable not found: $WorkerExePath"
}

[xml]$manifest = Get-Content -Path $manifestPath
$publisher = $manifest.Package.Identity.Publisher
if ([string]::IsNullOrWhiteSpace($publisher)) {
    throw "Could not determine the package publisher from $manifestPath"
}

$certificateDirectory = Join-Path $OutputRoot "certs"
$packageDirectory = Join-Path $OutputRoot "packages"
$publishDirectory = Join-Path $OutputRoot "publish"
$certificateBaseName = "ImdbAiDesktop"
$pfxPath = Join-Path $certificateDirectory "$certificateBaseName.pfx"
$cerPath = Join-Path $certificateDirectory "$certificateBaseName.cer"

New-Item -ItemType Directory -Path $certificateDirectory -Force | Out-Null
New-Item -ItemType Directory -Path $packageDirectory -Force | Out-Null
New-Item -ItemType Directory -Path $publishDirectory -Force | Out-Null

Write-Host "Creating local code-signing certificate for $publisher ..."
$certificate = New-SelfSignedCertificate `
    -Subject $publisher `
    -CertStoreLocation "Cert:\CurrentUser\My" `
    -KeyAlgorithm RSA `
    -KeyLength 2048 `
    -HashAlgorithm SHA256 `
    -KeyExportPolicy Exportable `
    -KeyUsage DigitalSignature `
    -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3") `
    -NotAfter (Get-Date).AddYears(5)

$securePassword = ConvertTo-SecureString -String $CertificatePassword -AsPlainText -Force
Export-PfxCertificate -Cert $certificate -FilePath $pfxPath -Password $securePassword -Force | Out-Null
Export-Certificate -Cert $certificate -FilePath $cerPath -Force | Out-Null
Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\CurrentUser\TrustedPeople" | Out-Null
Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\CurrentUser\Root" | Out-Null

Write-Host "Publishing signed MSIX package..."
dotnet publish $projectFile `
    -c $Configuration `
    -r $RuntimeIdentifier `
    -p:Platform=x64 `
    -p:WindowsPackageType=MSIX `
    -p:GenerateAppxPackageOnBuild=true `
    -p:AppxBundle=Never `
    -p:UapAppxPackageBuildMode=SideloadOnly `
    -p:AppxPackageSigningEnabled=false `
    -p:AppxPackageDir="$packageDirectory\" `
    -o $publishDirectory

if ($LASTEXITCODE -ne 0) {
    throw "MSIX publish failed."
}

$msix = Get-ChildItem -Path $packageDirectory -Recurse -Filter *.msix |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if ($null -eq $msix) {
    throw "Could not find a generated MSIX package in $packageDirectory"
}

$packageFolder = Split-Path -Parent $msix.FullName
Copy-Item $cerPath (Join-Path $packageFolder ([System.IO.Path]::GetFileName($cerPath))) -Force

$signTool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Recurse -Filter signtool.exe |
    Where-Object { $_.DirectoryName -match '\\x64$' } |
    Sort-Object FullName -Descending |
    Select-Object -ExpandProperty FullName -First 1

if ([string]::IsNullOrWhiteSpace($signTool)) {
    throw "Could not find signtool.exe to sign the MSIX package."
}

Write-Host "Signing MSIX package with signtool..."
& $signTool sign /fd SHA256 /f $pfxPath /p $CertificatePassword $msix.FullName
if ($LASTEXITCODE -ne 0) {
    throw "signtool failed to sign $($msix.FullName)"
}

& $signTool verify /pa $msix.FullName
if ($LASTEXITCODE -ne 0) {
    throw "signtool verification failed for $($msix.FullName)"
}

Write-Host "MSIX package published to $($msix.FullName)"
Write-Host "Signing certificate exported to $cerPath"
