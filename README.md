# ImdbAiDesktop

WinUI 3 desktop workstation for exploring IMDb data locally.

V1 focuses on three things:

- discover and import IMDb titles and reviews through a Python sidecar worker
- store normalized data in local SQLite plus FTS5 indexes
- browse and search the local library from a native WinUI 3 shell

The grounded Ask workspace is already available in V1. It ranks local title facts and imported reviews first, then can optionally use OpenAI to synthesize an answer without leaving that evidence pack.

## Architecture

- `ImdbAiDesktop.csproj`
  WinUI 3 unpackaged desktop shell
- `src/ImdbAiDesktop.Core`
  domain contracts, records, interfaces
- `src/ImdbAiDesktop.Infrastructure`
  SQLite repository, worker host, settings, sync jobs, retrieval
- `tools/imdb_worker`
  Python CLI sidecar that talks to IMDb and writes normalized data
- `tests/ImdbAiDesktop.Tests`
  .NET tests for repository, services, jobs, and view-model behavior
- `tools/imdb_worker/tests`
  Python unit and integration tests with frozen fixtures

## Local Data

By default the app writes to:

- `%LocalAppData%\\ImdbAiDesktop\\data\\imdb.db`
- `%LocalAppData%\\ImdbAiDesktop\\settings.json`
- `%LocalAppData%\\ImdbAiDesktop\\secrets.json`

Optional overrides:

- `IMDB_AI_DESKTOP_APPDATA_ROOT`
- `IMDB_AI_DESKTOP_WORKER_DIR`
- `IMDB_WORKER_FIXTURE_DIR`

API secrets are stored with Windows DPAPI in the unpackaged app flow.

When a published portable build contains `.portable` next to `ImdbAiDesktop.exe`, the app keeps its
database, settings, and secrets in `portable-data\` beside the executable instead of `%LocalAppData%`.

## Prerequisites

- Windows 10/11
- .NET SDK 8 or newer
- WinUI 3 / Windows App SDK toolchain
- Python 3.11 or newer

## Quick Start

### 1. Install the Python worker in editable mode

```powershell
cd tools\imdb_worker
python -m pip install -e .
```

### 2. Build the desktop app

```powershell
cd ..
dotnet build .\ImdbAiDesktop.slnx -c Debug
```

### 3. Run the unpackaged WinUI app

```powershell
dotnet run --project .\ImdbAiDesktop.csproj -c Debug -p:Platform=x64
```

The app will detect the local worker source directory automatically while you are developing inside this repository.
When a published build contains `imdb_worker.exe` next to `ImdbAiDesktop.exe`, the app now prefers that bundled sidecar automatically.

## Worker Commands

The sidecar CLI is stable and NDJSON-friendly:

```powershell
python -m imdb_worker --json --db .\scratch.db db-doctor
python -m imdb_worker --json --db .\scratch.db discover --query matrix --limit 10
python -m imdb_worker --json --db .\scratch.db advanced-search --genre Sci-Fi --title-type movie --limit 25
python -m imdb_worker --json --db .\scratch.db sync-title --title-id tt0133093
python -m imdb_worker --json --db .\scratch.db sync-reviews --title-id tt0133093 --max-pages 2
python -m imdb_worker --json --db .\scratch.db sync-chart --chart top --limit 25
python -m imdb_worker --json --db .\scratch.db sync-list --list-id ls039852437
```

## Tests

Run both stacks before publishing:

```powershell
dotnet test .\ImdbAiDesktop.slnx -c Debug
python -m unittest discover -s .\tools\imdb_worker\tests -v
```

## Smoke Verification

The smoke script builds the app, runs worker ingestion against a temp database, verifies local keyword searchability, then launches the WinUI executable.

```powershell
.\scripts\smoke-test.ps1
```

Use fixtures instead of live IMDb traffic:

```powershell
.\scripts\smoke-test.ps1 -UseFixtures
```

Validate the whole stack, including publish output:

```powershell
.\scripts\validation-suite.ps1
```

Validate the whole stack and include MSIX packaging checks:

```powershell
.\scripts\validation-suite.ps1
```

Run the in-app UI smoke that exercises Dashboard, Library, Title Details, Jobs, and Settings:

```powershell
.\scripts\ui-automation-smoke.ps1 -UseFixtures
```

## Publishing

### Publish the worker sidecar executable

```powershell
.\scripts\publish-worker.ps1
```

This creates `artifacts\worker\dist\imdb_worker.exe`.

### Publish the WinUI app

```powershell
.\scripts\publish-app.ps1
```

If the worker executable already exists, it is copied into the publish output automatically so the release build can run without a separate Python install.
The publish script now emits a true portable output by default: `portable-data\` plus a `.portable` marker are added beside `ImdbAiDesktop.exe`.

### Publish a signed MSIX sideload package

```powershell
.\scripts\publish-msix.ps1
```

This creates:

- `artifacts\msix\packages\...\ImdbAiDesktop_1.0.0.0_x64.msix`
- `artifacts\msix\certs\ImdbAiDesktop.cer`

The packaging script also copies the worker sidecar into the package and signs the package with a local development certificate.

### Install or validate the MSIX package

```powershell
.\scripts\install-msix.ps1 -Launch
.\scripts\validate-msix.ps1
```

`validate-msix.ps1` always verifies the package signature, sidecar presence, and generated install script. When the PowerShell session is elevated, it also performs a real install and launch check. For a fully trustable end-user install without elevation prompts, replace the local development certificate with your production code-signing certificate.

### Build a copy-ready release bundle

```powershell
.\scripts\bundle-release.ps1
```

This creates `artifacts\release\` with:

- a portable self-contained build zip
- an MSIX install bundle zip
- a short `README.txt` for the destination PC

The portable zip is designed to be extracted and run directly. Its local cache, settings, and secrets stay inside the extracted folder.
