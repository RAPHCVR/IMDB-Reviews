param(
    [string]$Configuration = "Release",
    [string]$RuntimeIdentifier = "win-x64",
    [string]$OutputRoot = "",
    [string]$WorkerExePath = "",
    [switch]$DisablePortableDataMode
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $projectRoot "ImdbAiDesktop.csproj"

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $projectRoot "artifacts\app"
}

$publishDir = Join-Path $OutputRoot $RuntimeIdentifier

if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

New-Item -ItemType Directory -Path $publishDir -Force | Out-Null

Write-Host "Publishing WinUI app to $publishDir ..."
dotnet publish $projectFile `
    -c $Configuration `
    -r $RuntimeIdentifier `
    --self-contained true `
    -p:Platform=x64 `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true `
    -p:DebugSymbols=false `
    -p:DebugType=None `
    -p:CopyOutputSymbolsToPublishDirectory=false `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed."
}

if ([string]::IsNullOrWhiteSpace($WorkerExePath)) {
    $defaultWorkerExe = Join-Path $projectRoot "artifacts\worker\dist\imdb_worker.exe"
    if (Test-Path $defaultWorkerExe) {
        $WorkerExePath = $defaultWorkerExe
    }
}

if (-not [string]::IsNullOrWhiteSpace($WorkerExePath)) {
    if (-not (Test-Path $WorkerExePath)) {
        throw "Worker executable not found: $WorkerExePath"
    }

    Copy-Item $WorkerExePath (Join-Path $publishDir "imdb_worker.exe") -Force
    Write-Host "Copied worker sidecar into publish output."
}
else {
    Write-Host "No worker executable supplied. Development builds can still use python -m imdb_worker."
}

Get-ChildItem -Path $publishDir -Filter *.pdb -File -ErrorAction SilentlyContinue | Remove-Item -Force

if (-not $DisablePortableDataMode) {
    $portableMarkerPath = Join-Path $publishDir ".portable"
    $portableDataDir = Join-Path $publishDir "portable-data"
    New-Item -ItemType Directory -Path $portableDataDir -Force | Out-Null
    Set-Content -Path $portableMarkerPath -Value "portable-data" -Encoding ASCII
    Set-Content -Path (Join-Path $portableDataDir "README.txt") -Value @"
IMDb AI Desktop portable data

The app stores its local database, settings, and secrets in this folder when
the portable bundle is launched.
"@ -Encoding ASCII
    Write-Host "Portable data mode enabled in publish output."
}

Write-Host "App published to $publishDir"
