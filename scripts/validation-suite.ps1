param(
    [switch]$SkipLiveSmoke,
    [switch]$KeepPublishedAppOpen,
    [switch]$SkipMsixValidation,
    [switch]$KeepInstalledMsix
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $projectRoot "ImdbAiDesktop.slnx"
$smokeScript = Join-Path $projectRoot "scripts\smoke-test.ps1"
$uiAutomationSmokeScript = Join-Path $projectRoot "scripts\ui-automation-smoke.ps1"
$publishWorkerScript = Join-Path $projectRoot "scripts\publish-worker.ps1"
$publishAppScript = Join-Path $projectRoot "scripts\publish-app.ps1"
$publishMsixScript = Join-Path $projectRoot "scripts\publish-msix.ps1"
$validateMsixScript = Join-Path $projectRoot "scripts\validate-msix.ps1"
$workerExe = Join-Path $projectRoot "artifacts\worker\dist\imdb_worker.exe"
$publishedExe = Join-Path $projectRoot "artifacts\app\win-x64\ImdbAiDesktop.exe"
$portableDataRoot = Join-Path $projectRoot "artifacts\app\win-x64\portable-data"

Write-Host "Stopping existing ImdbAiDesktop processes..."
Get-Process ImdbAiDesktop -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host "Building solution..."
dotnet build $solutionPath -c Debug
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed."
}

Write-Host "Running .NET tests..."
dotnet test $solutionPath -c Debug
if ($LASTEXITCODE -ne 0) {
    throw "dotnet test failed."
}

Write-Host "Running Python worker tests..."
python -m unittest discover -s (Join-Path $projectRoot "tools\imdb_worker\tests") -v
if ($LASTEXITCODE -ne 0) {
    throw "Python worker tests failed."
}

Write-Host "Running fixture smoke validation..."
& powershell -ExecutionPolicy Bypass -File $smokeScript -UseFixtures
if ($LASTEXITCODE -ne 0) {
    throw "Fixture smoke validation failed."
}

Write-Host "Running UI automation smoke validation..."
& powershell -ExecutionPolicy Bypass -File $uiAutomationSmokeScript -UseFixtures
if ($LASTEXITCODE -ne 0) {
    throw "UI automation smoke validation failed."
}

if (-not $SkipLiveSmoke) {
    Write-Host "Running live IMDb smoke validation..."
    & powershell -ExecutionPolicy Bypass -File $smokeScript
    if ($LASTEXITCODE -ne 0) {
        throw "Live IMDb smoke validation failed."
    }
}

Write-Host "Publishing worker sidecar..."
& powershell -ExecutionPolicy Bypass -File $publishWorkerScript
if ($LASTEXITCODE -ne 0) {
    throw "Worker publish failed."
}

if (-not (Test-Path $workerExe)) {
    throw "Expected worker executable not found: $workerExe"
}

Write-Host "Publishing WinUI app..."
& powershell -ExecutionPolicy Bypass -File $publishAppScript -WorkerExePath $workerExe
if ($LASTEXITCODE -ne 0) {
    throw "App publish failed."
}

if (-not (Test-Path $publishedExe)) {
    throw "Expected published app executable not found: $publishedExe"
}

Write-Host "Running published app + sidecar smoke validation..."
$publishedSmokeArgs = @(
    "-ExecutionPolicy", "Bypass",
    "-File", $smokeScript,
    "-UseFixtures",
    "-SkipBuild",
    "-AppExePath", $publishedExe,
    "-WorkerExecutablePath", $workerExe
)

if ($KeepPublishedAppOpen) {
    $publishedSmokeArgs += "-KeepAppOpen"
}

& powershell @publishedSmokeArgs
if ($LASTEXITCODE -ne 0) {
    throw "Published smoke validation failed."
}

Write-Host "Verifying portable data root behavior..."
$originalAppDataRoot = [Environment]::GetEnvironmentVariable("IMDB_AI_DESKTOP_APPDATA_ROOT", "Process")
$originalWorkerDir = [Environment]::GetEnvironmentVariable("IMDB_AI_DESKTOP_WORKER_DIR", "Process")
$originalFixtureDir = [Environment]::GetEnvironmentVariable("IMDB_WORKER_FIXTURE_DIR", "Process")
$portableProcess = $null

try {
    Remove-Item Env:IMDB_AI_DESKTOP_APPDATA_ROOT -ErrorAction SilentlyContinue
    Remove-Item Env:IMDB_AI_DESKTOP_WORKER_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:IMDB_WORKER_FIXTURE_DIR -ErrorAction SilentlyContinue

    if (-not (Test-Path $portableDataRoot)) {
        throw "Portable data directory is missing from publish output."
    }

    Get-ChildItem -Path $portableDataRoot -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne "README.txt" } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

    $portableProcess = Start-Process $publishedExe -PassThru
    Start-Sleep -Seconds 8
    $portableProcess.Refresh()

    if ($portableProcess.HasExited) {
        throw "Portable launch validation failed: published app exited with code $($portableProcess.ExitCode)."
    }

    if (-not (Test-Path (Join-Path $portableDataRoot "settings.json"))) {
        throw "Portable launch validation failed: settings.json was not created in portable-data."
    }
}
finally {
    if ($portableProcess -and -not $portableProcess.HasExited) {
        Stop-Process -Id $portableProcess.Id -Force
    }

    [Environment]::SetEnvironmentVariable("IMDB_AI_DESKTOP_APPDATA_ROOT", $originalAppDataRoot, "Process")
    [Environment]::SetEnvironmentVariable("IMDB_AI_DESKTOP_WORKER_DIR", $originalWorkerDir, "Process")
    [Environment]::SetEnvironmentVariable("IMDB_WORKER_FIXTURE_DIR", $originalFixtureDir, "Process")
}

if (-not $SkipMsixValidation) {
    Write-Host "Publishing signed MSIX package..."
    & powershell -ExecutionPolicy Bypass -File $publishMsixScript -WorkerExePath $workerExe
    if ($LASTEXITCODE -ne 0) {
        throw "MSIX publish failed."
    }

    $msixPath = Get-ChildItem -Path (Join-Path $projectRoot "artifacts\msix\packages") -Recurse -Filter *.msix |
        Sort-Object LastWriteTime -Descending |
        Select-Object -ExpandProperty FullName -First 1
    $certificatePath = Join-Path $projectRoot "artifacts\msix\certs\ImdbAiDesktop.cer"
    if (-not (Test-Path $msixPath)) {
        throw "Expected MSIX package not found after publish."
    }

    Write-Host "Validating installed MSIX package..."
    $msixValidationArgs = @(
        "-ExecutionPolicy", "Bypass",
        "-File", $validateMsixScript,
        "-MsixPath", $msixPath,
        "-CertificatePath", $certificatePath
    )

    if ($KeepInstalledMsix) {
        $msixValidationArgs += "-KeepInstalled"
    }

    & powershell @msixValidationArgs
    if ($LASTEXITCODE -ne 0) {
        throw "MSIX validation failed."
    }
}

Write-Host "Validation suite completed successfully."
