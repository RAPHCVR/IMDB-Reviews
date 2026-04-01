param(
    [string]$TitleId = "tt0133093",
    [string]$Keyword = "red",
    [string]$AppExePath = "",
    [string]$WorkerExecutablePath = "",
    [switch]$UseFixtures,
    [switch]$SkipBuild,
    [switch]$KeepAppOpen
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$workerSrc = Join-Path $projectRoot "tools\imdb_worker\src"
$smokeRoot = Join-Path $projectRoot "artifacts\smoke"
$appDataRoot = Join-Path $smokeRoot "appdata"
$dbPath = Join-Path $smokeRoot "smoke.db"

New-Item -ItemType Directory -Path $smokeRoot -Force | Out-Null
New-Item -ItemType Directory -Path $appDataRoot -Force | Out-Null

$env:IMDB_AI_DESKTOP_APPDATA_ROOT = $appDataRoot

if ([string]::IsNullOrWhiteSpace($WorkerExecutablePath)) {
    $env:IMDB_AI_DESKTOP_WORKER_DIR = $workerSrc
    $existingPythonPath = [Environment]::GetEnvironmentVariable("PYTHONPATH", "Process")
    $env:PYTHONPATH = if ([string]::IsNullOrWhiteSpace($existingPythonPath)) {
        $workerSrc
    }
    else {
        "$workerSrc$([IO.Path]::PathSeparator)$existingPythonPath"
    }
}
else {
    Remove-Item Env:IMDB_AI_DESKTOP_WORKER_DIR -ErrorAction SilentlyContinue
}

if ($UseFixtures) {
    $env:IMDB_WORKER_FIXTURE_DIR = Join-Path $projectRoot "tools\imdb_worker\tests\fixtures"
}
else {
    Remove-Item Env:IMDB_WORKER_FIXTURE_DIR -ErrorAction SilentlyContinue
}

if (-not $SkipBuild) {
    Write-Host "Building WinUI app..."
    dotnet build (Join-Path $projectRoot "ImdbAiDesktop.csproj") -c Debug -p:Platform=x64
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build failed."
    }
}

function Invoke-WorkerCommand {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    if ([string]::IsNullOrWhiteSpace($WorkerExecutablePath)) {
        & python -m imdb_worker @Arguments
    }
    else {
        if (-not (Test-Path $WorkerExecutablePath)) {
            throw "Worker executable path does not exist: $WorkerExecutablePath"
        }

        & $WorkerExecutablePath @Arguments
    }
}

Write-Host "Running worker smoke commands..."
Invoke-WorkerCommand @("--json", "--db", $dbPath, "db-doctor") | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw "Worker db-doctor command failed."
}

Invoke-WorkerCommand @("--json", "--db", $dbPath, "discover", "--query", "matrix", "--limit", "5") | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw "Worker discover command failed."
}

Invoke-WorkerCommand @("--json", "--db", $dbPath, "advanced-search", "--query", "matrix", "--genre", "Sci-Fi", "--title-type", "movie", "--limit", "5") | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw "Worker advanced-search command failed."
}

Invoke-WorkerCommand @("--json", "--db", $dbPath, "sync-title", "--title-id", $TitleId) | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw "Worker sync-title command failed."
}

Invoke-WorkerCommand @("--json", "--db", $dbPath, "sync-reviews", "--title-id", $TitleId, "--max-pages", "1") | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw "Worker sync-reviews command failed."
}

Invoke-WorkerCommand @("--json", "--db", $dbPath, "sync-chart", "--chart", "top", "--limit", "5") | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw "Worker sync-chart command failed."
}

$queryScript = @'
import sqlite3
import sys

db_path = sys.argv[1]
keyword = sys.argv[2]
con = sqlite3.connect(db_path)
row = con.execute(
    "SELECT review_id FROM review_search WHERE review_search MATCH ? LIMIT 1",
    (f"{keyword}*",),
).fetchone()
if row is None:
    raise SystemExit("No FTS review match found during smoke test.")
print(f"FTS match: {row[0]}")
'@

$queryScript | python - $dbPath $Keyword | Out-Host

if ([string]::IsNullOrWhiteSpace($AppExePath)) {
    $candidatePaths = @(
        (Join-Path $projectRoot "bin\x64\Debug\net8.0-windows10.0.19041.0\ImdbAiDesktop.exe"),
        (Join-Path $projectRoot "bin\Debug\net8.0-windows10.0.19041.0\ImdbAiDesktop.exe")
    )

    $appExe = $candidatePaths | Where-Object { Test-Path $_ } | Select-Object -First 1
}
else {
    $appExe = $AppExePath
}

if ([string]::IsNullOrWhiteSpace($appExe)) {
    throw "App executable not found."
}

if (-not (Test-Path $appExe)) {
    throw "App executable path does not exist: $appExe"
}

Write-Host "Launching WinUI app..."
$process = Start-Process $appExe -PassThru
Start-Sleep -Seconds 8
$process.Refresh()

if ($process.HasExited) {
    throw "Smoke test failed: the WinUI process exited early with code $($process.ExitCode)."
}

$windowTitle = $process.MainWindowTitle
if ([string]::IsNullOrWhiteSpace($windowTitle)) {
    Start-Sleep -Seconds 4
    $process.Refresh()
    $windowTitle = $process.MainWindowTitle
}

if ([string]::IsNullOrWhiteSpace($windowTitle)) {
    throw "Smoke test failed: the WinUI window did not expose a title in time."
}

Write-Host "WinUI window detected: $windowTitle"

if (-not $KeepAppOpen) {
    Stop-Process -Id $process.Id -Force
    Write-Host "Closed smoke test app instance."
}
