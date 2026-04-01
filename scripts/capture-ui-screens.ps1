param(
    [string]$AppExePath = "",
    [string]$Query = "matrix",
    [string]$ReviewKeyword = "red",
    [int]$TimeoutSeconds = 120,
    [switch]$UseFixtures,
    [string]$OutputRoot = ""
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type @"
using System;
using System.Runtime.InteropServices;

public static class NativeCapture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_SHOWWINDOW = 0x0040;
}
"@

function Resolve-AppExePath {
    param([string]$RequestedPath)

    if (-not [string]::IsNullOrWhiteSpace($RequestedPath)) {
        if (-not (Test-Path $RequestedPath)) {
            throw "App executable not found: $RequestedPath"
        }

        return (Resolve-Path $RequestedPath).Path
    }

    $candidates = @(
        (Join-Path $projectRoot "bin\x64\Debug\net8.0-windows10.0.19041.0\ImdbAiDesktop.exe"),
        (Join-Path $projectRoot "bin\Debug\net8.0-windows10.0.19041.0\ImdbAiDesktop.exe")
    )

    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) {
            return (Resolve-Path $candidate).Path
        }
    }

    $latest = Get-ChildItem -Path (Join-Path $projectRoot "bin") -Recurse -Filter ImdbAiDesktop.exe -File |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1 -ExpandProperty FullName

    if ([string]::IsNullOrWhiteSpace($latest)) {
        throw "Unable to find ImdbAiDesktop.exe under $projectRoot\bin."
    }

    return $latest
}

function Clear-AppEnvironment {
    $names = @(
        "IMDB_AI_DESKTOP_APPDATA_ROOT",
        "IMDB_AI_DESKTOP_AUTOMATION_SCENARIO",
        "IMDB_AI_DESKTOP_AUTOMATION_RESULT_PATH",
        "IMDB_AI_DESKTOP_AUTOMATION_QUERY",
        "IMDB_AI_DESKTOP_AUTOMATION_REVIEW_KEYWORD",
        "IMDB_AI_DESKTOP_AUTOMATION_EXIT_AFTER",
        "IMDB_AI_DESKTOP_START_PAGE",
        "IMDB_AI_DESKTOP_START_PARAMETER",
        "IMDB_AI_DESKTOP_TITLE_DETAILS_TAB",
        "IMDB_AI_DESKTOP_WORKER_DIR",
        "IMDB_WORKER_FIXTURE_DIR",
        "IMDB_AI_DESKTOP_DISABLE_LLM_NETWORK"
    )

    foreach ($name in $names) {
        Remove-Item "Env:$name" -ErrorAction SilentlyContinue
    }
}

function Set-AppEnvironment {
    param(
        [string]$AppDataRoot,
        [string]$Scenario,
        [string]$ResultPath,
        [string]$StartPage,
        [string]$StartParameter,
        [string]$TitleDetailsTab,
        [switch]$ExitAfter
    )

    Clear-AppEnvironment

    $env:IMDB_AI_DESKTOP_APPDATA_ROOT = $AppDataRoot
    $env:IMDB_AI_DESKTOP_AUTOMATION_SCENARIO = $Scenario
    $env:IMDB_AI_DESKTOP_AUTOMATION_RESULT_PATH = $ResultPath
    $env:IMDB_AI_DESKTOP_AUTOMATION_QUERY = $Query
    $env:IMDB_AI_DESKTOP_AUTOMATION_REVIEW_KEYWORD = $ReviewKeyword
    $env:IMDB_AI_DESKTOP_AUTOMATION_EXIT_AFTER = if ($ExitAfter) { "1" } else { "0" }
    $env:IMDB_AI_DESKTOP_DISABLE_LLM_NETWORK = "1"

    if (-not [string]::IsNullOrWhiteSpace($StartPage)) {
        $env:IMDB_AI_DESKTOP_START_PAGE = $StartPage
    }

    if (-not [string]::IsNullOrWhiteSpace($StartParameter)) {
        $env:IMDB_AI_DESKTOP_START_PARAMETER = $StartParameter
    }

    if (-not [string]::IsNullOrWhiteSpace($TitleDetailsTab)) {
        $env:IMDB_AI_DESKTOP_TITLE_DETAILS_TAB = $TitleDetailsTab
    }

    if ($UseFixtures) {
        $env:IMDB_AI_DESKTOP_WORKER_DIR = $workerSrc
        $env:IMDB_WORKER_FIXTURE_DIR = $fixtureDir

        $existingPythonPath = [Environment]::GetEnvironmentVariable("PYTHONPATH", "Process")
        $env:PYTHONPATH = if ([string]::IsNullOrWhiteSpace($existingPythonPath)) {
            $workerSrc
        }
        else {
            "$workerSrc$([IO.Path]::PathSeparator)$existingPythonPath"
        }
    }
}

function Wait-ForResultFile {
    param(
        [string]$ResultPath,
        [System.Diagnostics.Process]$Process,
        [int]$Seconds
    )

    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path $ResultPath) {
            return
        }

        if ($Process.HasExited) {
            break
        }

        Start-Sleep -Milliseconds 300
        $Process.Refresh()
    }

    throw "Timed out waiting for automation result file: $ResultPath"
}

function Wait-ForMainWindow {
    param(
        [System.Diagnostics.Process]$Process,
        [int]$Seconds
    )

    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $Process.Refresh()
        if ($Process.MainWindowHandle -ne 0) {
            return $Process.MainWindowHandle
        }

        Start-Sleep -Milliseconds 250
    }

    throw "Timed out waiting for the app main window."
}

function Assert-AutomationSucceeded {
    param([string]$ResultPath)

    $resultJson = Get-Content -Raw $ResultPath
    $result = $resultJson | ConvertFrom-Json
    if ($result.status -ne "passed") {
        throw "Automation failed: $($result.error)"
    }
}

function Get-LatestImportedTitleId {
    param([string]$DatabasePath)

    if (-not (Test-Path $DatabasePath)) {
        throw "Database not found after smoke prep: $DatabasePath"
    }

    $queryRoot = Join-Path $OutputRoot "query-db"
    New-Item -ItemType Directory -Path $queryRoot -Force | Out-Null

    $copiedDatabasePath = Join-Path $queryRoot "imdb.db"
    Copy-Item $DatabasePath $copiedDatabasePath -Force

    foreach ($suffix in @("-wal", "-shm")) {
        $source = "$DatabasePath$suffix"
        if (Test-Path $source) {
            Copy-Item $source "$copiedDatabasePath$suffix" -Force
        }
    }

    $env:CAPTURE_DB_PATH = $copiedDatabasePath
    $python = "import os, sqlite3; conn = sqlite3.connect(os.environ['CAPTURE_DB_PATH']); row = conn.execute('select id from titles order by coalesce(details_last_synced_at, source_updated_at) desc limit 1').fetchone(); print(row[0] if row else '')"
    $titleId = (& python -c $python).Trim()
    Remove-Item Env:CAPTURE_DB_PATH -ErrorAction SilentlyContinue
    if ([string]::IsNullOrWhiteSpace($titleId)) {
        throw "No title id was found in the prepared database."
    }

    return $titleId
}

function Save-WindowCapture {
    param(
        [IntPtr]$WindowHandle,
        [string]$Path
    )

    $rect = New-Object NativeCapture+RECT
    if (-not [NativeCapture]::GetWindowRect($WindowHandle, [ref]$rect)) {
        throw "Unable to read the window bounds for capture."
    }

    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top

    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)

    try {
        $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bitmap.Size)
        $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

function Get-WindowPromotionFlags {
    return [uint32]([NativeCapture]::SWP_NOMOVE -bor [NativeCapture]::SWP_NOSIZE -bor [NativeCapture]::SWP_SHOWWINDOW)
}

function Promote-WindowForCapture {
    param(
        [IntPtr]$WindowHandle,
        [int]$ProcessId
    )

    [NativeCapture]::ShowWindowAsync($WindowHandle, 9) | Out-Null
    Start-Sleep -Milliseconds 150

    try {
        [Microsoft.VisualBasic.Interaction]::AppActivate($ProcessId) | Out-Null
    }
    catch {
        # Best-effort activation only.
    }

    [NativeCapture]::SetWindowPos($WindowHandle, [NativeCapture]::HWND_TOPMOST, 0, 0, 0, 0, (Get-WindowPromotionFlags)) | Out-Null
    Start-Sleep -Milliseconds 200
    [NativeCapture]::SetForegroundWindow($WindowHandle) | Out-Null
    Start-Sleep -Milliseconds 350
}

function Restore-WindowAfterCapture {
    param([IntPtr]$WindowHandle)

    [NativeCapture]::SetWindowPos($WindowHandle, [NativeCapture]::HWND_NOTOPMOST, 0, 0, 0, 0, (Get-WindowPromotionFlags)) | Out-Null
}

function Get-CaptureBounds {
    param(
        [int]$RequestedWidth,
        [int]$RequestedHeight
    )

    $workingArea = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $maxWidth = [Math]::Max(720, $workingArea.Width - 32)
    $maxHeight = [Math]::Max(720, $workingArea.Height - 32)

    $width = [Math]::Min($RequestedWidth, $maxWidth)
    $height = [Math]::Min($RequestedHeight, $maxHeight)

    $x = $workingArea.X + [Math]::Max(16, [Math]::Floor(($workingArea.Width - $width) / 2))
    $y = $workingArea.Y + [Math]::Max(16, [Math]::Floor(($workingArea.Height - $height) / 2))

    return @{
        X = $x
        Y = $y
        Width = $width
        Height = $height
        WorkingAreaWidth = $workingArea.Width
        WorkingAreaHeight = $workingArea.Height
    }
}

function Invoke-PreparationSmoke {
    param([string]$ResultPath)

    Remove-Item $ResultPath -ErrorAction SilentlyContinue
    Set-AppEnvironment -AppDataRoot $appDataRoot -Scenario "full-smoke" -ResultPath $ResultPath -StartPage "" -StartParameter "" -ExitAfter

    $process = Start-Process $appExe -PassThru
    try {
        Wait-ForResultFile -ResultPath $ResultPath -Process $process -Seconds $TimeoutSeconds
        Assert-AutomationSucceeded -ResultPath $ResultPath
    }
    finally {
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id -Force
        }
    }
}

function Invoke-CaptureCase {
    param([hashtable]$Case)

    $resultPath = Join-Path $resultsRoot "$($Case.Name).json"
    $imagePath = Join-Path $screensRoot "$($Case.Name).png"
    $startParameter = if ($null -eq $Case.Parameter) { "" } else { [string]$Case.Parameter }
    Remove-Item $resultPath -ErrorAction SilentlyContinue
    Remove-Item $imagePath -ErrorAction SilentlyContinue

    Set-AppEnvironment `
        -AppDataRoot $appDataRoot `
        -Scenario "prime-current-page" `
        -ResultPath $resultPath `
        -StartPage $Case.Page `
        -StartParameter $startParameter `
        -TitleDetailsTab $(if ($Case.ContainsKey("Tab")) { [string]$Case.Tab } else { "" }) `
        -ExitAfter:$false

    $process = Start-Process $appExe -PassThru
    try {
        $windowHandle = Wait-ForMainWindow -Process $process -Seconds ([Math]::Min($TimeoutSeconds, 30))
        Wait-ForResultFile -ResultPath $resultPath -Process $process -Seconds $TimeoutSeconds
        Assert-AutomationSucceeded -ResultPath $resultPath

        $process.Refresh()
        if ($process.HasExited) {
            throw "The app exited before the capture could be taken for case '$($Case.Name)'."
        }

        $bounds = Get-CaptureBounds -RequestedWidth $Case.Width -RequestedHeight $Case.Height
        [NativeCapture]::ShowWindowAsync($windowHandle, 9) | Out-Null
        Start-Sleep -Milliseconds 250
        [NativeCapture]::MoveWindow($windowHandle, $bounds.X, $bounds.Y, $bounds.Width, $bounds.Height, $true) | Out-Null
        Start-Sleep -Milliseconds 350
        [NativeCapture]::MoveWindow($windowHandle, $bounds.X, $bounds.Y, $bounds.Width, $bounds.Height, $true) | Out-Null
        Promote-WindowForCapture -WindowHandle $windowHandle -ProcessId $process.Id

        try {
            Save-WindowCapture -WindowHandle $windowHandle -Path $imagePath
        }
        finally {
            Restore-WindowAfterCapture -WindowHandle $windowHandle
        }

        return [pscustomobject]@{
            name = $Case.Name
            page = $Case.Page
            requestedWidth = $Case.Width
            requestedHeight = $Case.Height
            width = $bounds.Width
            height = $bounds.Height
            workingAreaWidth = $bounds.WorkingAreaWidth
            workingAreaHeight = $bounds.WorkingAreaHeight
            image = $imagePath
            result = $resultPath
        }
    }
    finally {
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id -Force
        }
    }
}

$projectRoot = Split-Path -Parent $PSScriptRoot
$workerSrc = Join-Path $projectRoot "tools\imdb_worker\src"
$fixtureDir = Join-Path $projectRoot "tools\imdb_worker\tests\fixtures"
$appExe = Resolve-AppExePath -RequestedPath $AppExePath

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
    $OutputRoot = Join-Path $projectRoot "artifacts\ui-captures\$timestamp"
}

$appDataRoot = Join-Path $OutputRoot "appdata"
$resultsRoot = Join-Path $OutputRoot "results"
$screensRoot = Join-Path $OutputRoot "screens"

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
New-Item -ItemType Directory -Path $appDataRoot -Force | Out-Null
New-Item -ItemType Directory -Path $resultsRoot -Force | Out-Null
New-Item -ItemType Directory -Path $screensRoot -Force | Out-Null

$prepResultPath = Join-Path $resultsRoot "prep-full-smoke.json"
Invoke-PreparationSmoke -ResultPath $prepResultPath

$databasePath = Join-Path $appDataRoot "data\imdb.db"
$titleId = Get-LatestImportedTitleId -DatabasePath $databasePath

$cases = @(
    @{ Name = "dashboard-wide"; Page = "dashboard"; Width = 1560; Height = 1080; Parameter = "" }
    @{ Name = "dashboard-compact"; Page = "dashboard"; Width = 1180; Height = 920; Parameter = "" }
    @{ Name = "library-discover-wide"; Page = "library"; Width = 1560; Height = 1080; Parameter = "discover" }
    @{ Name = "library-advanced-wide"; Page = "library"; Width = 1560; Height = 1080; Parameter = "discover-filters" }
    @{ Name = "library-wide"; Page = "library"; Width = 1560; Height = 1080; Parameter = "" }
    @{ Name = "library-advanced-medium"; Page = "library"; Width = 1180; Height = 980; Parameter = "discover-filters" }
    @{ Name = "library-medium"; Page = "library"; Width = 1180; Height = 980; Parameter = "" }
    @{ Name = "library-narrow"; Page = "library"; Width = 880; Height = 980; Parameter = "" }
    @{ Name = "title-details-wide"; Page = "title-details"; Width = 1560; Height = 1080; Parameter = $titleId }
    @{ Name = "title-details-ask-wide"; Page = "title-details"; Width = 1560; Height = 1080; Parameter = $titleId; Tab = "ask" }
    @{ Name = "title-details-reviews-wide"; Page = "title-details"; Width = 1560; Height = 1080; Parameter = $titleId; Tab = "reviews" }
    @{ Name = "title-details-rating-wide"; Page = "title-details"; Width = 1560; Height = 1080; Parameter = $titleId; Tab = "rating-intelligence" }
    @{ Name = "title-details-medium"; Page = "title-details"; Width = 1260; Height = 980; Parameter = $titleId }
    @{ Name = "title-details-narrow"; Page = "title-details"; Width = 900; Height = 980; Parameter = $titleId }
    @{ Name = "jobs-wide"; Page = "jobs"; Width = 1500; Height = 1020; Parameter = "" }
    @{ Name = "jobs-medium"; Page = "jobs"; Width = 1120; Height = 960; Parameter = "" }
    @{ Name = "jobs-narrow"; Page = "jobs"; Width = 760; Height = 960; Parameter = "" }
    @{ Name = "settings-wide"; Page = "settings"; Width = 1440; Height = 1020; Parameter = "" }
    @{ Name = "settings-summary-wide"; Page = "settings"; Width = 1440; Height = 1020; Parameter = "summary" }
    @{ Name = "settings-summary-medium"; Page = "settings"; Width = 1040; Height = 960; Parameter = "summary" }
    @{ Name = "settings-medium"; Page = "settings"; Width = 1040; Height = 960; Parameter = "" }
    @{ Name = "settings-narrow"; Page = "settings"; Width = 760; Height = 960; Parameter = "" }
)

$manifest = foreach ($case in $cases) {
    Invoke-CaptureCase -Case $case
}

$manifestPath = Join-Path $OutputRoot "manifest.json"
$manifest | ConvertTo-Json -Depth 4 | Set-Content -Path $manifestPath -Encoding UTF8

Write-Host "Screens captured to $screensRoot"
Write-Host "Manifest written to $manifestPath"

Clear-AppEnvironment
