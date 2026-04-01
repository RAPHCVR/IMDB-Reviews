param(
    [string]$PythonCommand = "python",
    [string]$Configuration = "Release",
    [string]$OutputRoot = ""
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$workerRoot = Join-Path $projectRoot "tools\imdb_worker"

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $projectRoot "artifacts\worker"
}

$venvPath = Join-Path $workerRoot ".venv-build"
$venvPython = Join-Path $venvPath "Scripts\python.exe"
$distPath = Join-Path $OutputRoot "dist"
$workPath = Join-Path $OutputRoot "build"

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

Write-Host "Creating worker build virtual environment..."
& $PythonCommand -m venv $venvPath

Write-Host "Installing worker build dependencies..."
& $venvPython -m pip install --upgrade pip
& $venvPython -m pip install -e "$workerRoot[build]"

if (Test-Path $distPath) {
    Remove-Item $distPath -Recurse -Force
}

if (Test-Path $workPath) {
    Remove-Item $workPath -Recurse -Force
}

Push-Location $workerRoot
try {
    Write-Host "Building imdb_worker.exe with PyInstaller..."
    & $venvPython -m PyInstaller `
        --noconfirm `
        --clean `
        --onefile `
        --name imdb_worker `
        --paths src `
        --distpath $distPath `
        --workpath $workPath `
        --specpath $OutputRoot `
        src\imdb_worker\__main__.py
}
finally {
    Pop-Location
}

$workerExe = Join-Path $distPath "imdb_worker.exe"
if (-not (Test-Path $workerExe)) {
    throw "Worker publish failed. Expected output not found: $workerExe"
}

Write-Host "Worker executable published to $workerExe"
