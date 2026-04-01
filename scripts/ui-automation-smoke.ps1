param(
    [string]$AppExePath = "",
    [string]$Query = "matrix",
    [string]$ReviewKeyword = "red",
    [int]$TimeoutSeconds = 90,
    [switch]$UseFixtures
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$workerSrc = Join-Path $projectRoot "tools\imdb_worker\src"
$automationRoot = Join-Path $projectRoot "artifacts\ui-automation"
$appDataRoot = Join-Path $automationRoot "appdata"
$resultPath = Join-Path $automationRoot "result.json"

if ([string]::IsNullOrWhiteSpace($AppExePath)) {
    $AppExePath = Join-Path $projectRoot "bin\x64\Debug\net8.0-windows10.0.19041.0\ImdbAiDesktop.exe"
}

if (-not (Test-Path $AppExePath)) {
    throw "App executable not found: $AppExePath"
}

New-Item -ItemType Directory -Path $automationRoot -Force | Out-Null
New-Item -ItemType Directory -Path $appDataRoot -Force | Out-Null
Remove-Item $resultPath -ErrorAction SilentlyContinue

$env:IMDB_AI_DESKTOP_APPDATA_ROOT = $appDataRoot
$env:IMDB_AI_DESKTOP_AUTOMATION_SCENARIO = "full-smoke"
$env:IMDB_AI_DESKTOP_AUTOMATION_RESULT_PATH = $resultPath
$env:IMDB_AI_DESKTOP_AUTOMATION_QUERY = $Query
$env:IMDB_AI_DESKTOP_AUTOMATION_REVIEW_KEYWORD = $ReviewKeyword
$env:IMDB_AI_DESKTOP_AUTOMATION_EXIT_AFTER = "1"

if ($UseFixtures) {
    $env:IMDB_AI_DESKTOP_WORKER_DIR = $workerSrc
    $existingPythonPath = [Environment]::GetEnvironmentVariable("PYTHONPATH", "Process")
    $env:PYTHONPATH = if ([string]::IsNullOrWhiteSpace($existingPythonPath)) {
        $workerSrc
    }
    else {
        "$workerSrc$([IO.Path]::PathSeparator)$existingPythonPath"
    }

    $env:IMDB_WORKER_FIXTURE_DIR = Join-Path $projectRoot "tools\imdb_worker\tests\fixtures"
}
else {
    Remove-Item Env:IMDB_WORKER_FIXTURE_DIR -ErrorAction SilentlyContinue
}

$process = Start-Process $AppExePath -PassThru
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)

while ((Get-Date) -lt $deadline) {
    if (Test-Path $resultPath) {
        break
    }

    if ($process.HasExited) {
        break
    }

    Start-Sleep -Milliseconds 500
    $process.Refresh()
}

if (-not (Test-Path $resultPath)) {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id -Force
    }

    throw "UI automation smoke did not produce a result file in time."
}

$resultJson = Get-Content -Raw $resultPath
Write-Host $resultJson

$result = $resultJson | ConvertFrom-Json
if ($result.status -ne "passed") {
    throw "UI automation smoke failed: $($result.error)"
}
