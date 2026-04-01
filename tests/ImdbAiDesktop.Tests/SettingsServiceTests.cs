using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Infrastructure;
using ImdbAiDesktop.Infrastructure.Support;
using ImdbAiDesktop.Tests.TestSupport;
using ImdbAiDesktop.ViewModels;

namespace ImdbAiDesktop.Tests;

public sealed class SettingsServiceTests
{
    [Fact]
    public async Task SettingsService_persists_settings_and_dpapi_secrets()
    {
        using var environment = new TemporaryAppEnvironment();
        var service = new SettingsService();

        var defaults = await service.GetAsync();
        Assert.StartsWith(environment.RootPath, defaults.DatabasePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(GetExpectedDefaultWorkerCommand(), defaults.WorkerPythonCommand);
        Assert.Equal(OpenAiModels.DefaultPreferredModel, defaults.PreferredOpenAiModel);

        var updated = defaults with
        {
            DatabasePath = Path.Combine(environment.RootPath, "custom", "library.db"),
            WorkerPythonCommand = "python3",
            Locale = "fr-FR",
            Country = "FR",
            RequestTimeoutSeconds = 45,
            RequestDelayMilliseconds = 500,
            MaxConcurrentRequests = 2,
            PreferredOpenAiModel = "gpt-4.1",
            PreferredGeminiModel = "gemini-2.0-flash",
        };
        var expected = updated with
        {
            PreferredOpenAiModel = OpenAiModels.DefaultPreferredModel,
        };

        await service.SaveAsync(updated);
        await service.SaveSecretAsync("openai_api_key", "test-secret-key");

        var reloaded = await service.GetAsync();
        var secret = await service.GetSecretAsync("openai_api_key");

        Assert.Equal(expected, reloaded);
        Assert.Equal("test-secret-key", secret);
        Assert.True(File.Exists(Path.Combine(environment.RootPath, "settings.json")));
        Assert.True(File.Exists(Path.Combine(environment.RootPath, "secrets.json")));
    }

    [Fact]
    public async Task SettingsService_removes_secret_when_saved_with_empty_value()
    {
        using var environment = new TemporaryAppEnvironment();
        var service = new SettingsService();

        await service.SaveSecretAsync("openai_api_key", "temporary-secret");
        Assert.Equal("temporary-secret", await service.GetSecretAsync("openai_api_key"));

        await service.SaveSecretAsync("openai_api_key", string.Empty);

        Assert.Null(await service.GetSecretAsync("openai_api_key"));
    }

    [Fact]
    public async Task SettingsService_recovers_from_corrupt_settings_and_secrets_files()
    {
        using var environment = new TemporaryAppEnvironment();
        var service = new SettingsService();
        var settingsPath = AppPaths.GetDefaultSettingsPath();
        var secretsPath = AppPaths.GetDefaultSecretsPath();

        Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
        await File.WriteAllTextAsync(settingsPath, "{ definitely-not-json");
        await File.WriteAllTextAsync(secretsPath, "{ also-not-json");

        var settings = await service.GetAsync();
        var secret = await service.GetSecretAsync("openai_api_key");

        Assert.StartsWith(environment.RootPath, settings.DatabasePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(GetExpectedDefaultWorkerCommand(), settings.WorkerPythonCommand);
        Assert.Null(secret);
        Assert.True(File.Exists(settingsPath));
        Assert.Contains(
            Directory.GetFiles(environment.RootPath, "settings.corrupt.*.json", SearchOption.TopDirectoryOnly),
            path => Path.GetFileName(path).StartsWith("settings.corrupt.", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            Directory.GetFiles(environment.RootPath, "secrets.corrupt.*.json", SearchOption.TopDirectoryOnly),
            path => Path.GetFileName(path).StartsWith("secrets.corrupt.", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SettingsService_returns_null_for_invalid_dpapi_secret_without_throwing()
    {
        using var environment = new TemporaryAppEnvironment();
        var service = new SettingsService();
        var secretsPath = AppPaths.GetDefaultSecretsPath();

        Directory.CreateDirectory(Path.GetDirectoryName(secretsPath)!);
        await File.WriteAllTextAsync(secretsPath, """{"openai_api_key":"not-a-valid-dpapi-payload"}""");

        var secret = await service.GetSecretAsync("openai_api_key");

        Assert.Null(secret);
    }

    [Fact]
    public async Task SettingsService_migrates_legacy_default_openai_model_to_gpt_5_4_mini()
    {
        using var environment = new TemporaryAppEnvironment();
        var service = new SettingsService();

        var settings = await service.GetAsync();
        await service.SaveAsync(settings with
        {
            PreferredOpenAiModel = OpenAiModels.LegacyDefaultPreferredModel,
        });

        var reloaded = await service.GetAsync();
        var persistedJson = await File.ReadAllTextAsync(AppPaths.GetDefaultSettingsPath());

        Assert.Equal(OpenAiModels.DefaultPreferredModel, reloaded.PreferredOpenAiModel);
        Assert.Contains(OpenAiModels.DefaultPreferredModel, persistedJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsService_forces_any_openai_model_back_to_gpt_5_4_mini()
    {
        using var environment = new TemporaryAppEnvironment();
        var service = new SettingsService();

        var settings = await service.GetAsync();
        await service.SaveAsync(settings with
        {
            PreferredOpenAiModel = "gpt-4.1",
        });

        var reloaded = await service.GetAsync();

        Assert.Equal(OpenAiModels.DefaultPreferredModel, reloaded.PreferredOpenAiModel);
    }

    [Fact]
    public async Task SettingsService_normalizes_relative_paths_to_absolute_paths()
    {
        using var environment = new TemporaryAppEnvironment();
        var service = new SettingsService();
        var settingsPath = AppPaths.GetDefaultSettingsPath();

        await File.WriteAllTextAsync(
            settingsPath,
            """
            {
              "databasePath": ".\\relative\\library.db",
              "workerPythonCommand": "python",
              "workerModuleDirectory": ".\\relative\\worker-src",
              "locale": "en-US",
              "country": "us",
              "requestTimeoutSeconds": 30,
              "requestDelayMilliseconds": 200,
              "maxConcurrentRequests": 1,
              "preferredOpenAiModel": "gpt-5.4-mini"
            }
            """);

        var reloaded = await service.GetAsync();
        var persistedJson = await File.ReadAllTextAsync(settingsPath);

        Assert.Equal(Path.GetFullPath(".\\relative\\library.db"), reloaded.DatabasePath);
        Assert.Equal(Path.GetFullPath(".\\relative\\worker-src"), reloaded.WorkerModuleDirectory);
        Assert.Contains(Path.GetFullPath(".\\relative\\library.db").Replace("\\", "\\\\"), persistedJson, StringComparison.Ordinal);
        Assert.Contains(Path.GetFullPath(".\\relative\\worker-src").Replace("\\", "\\\\"), persistedJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsService_defaults_to_python_when_source_worker_module_is_available()
    {
        using var environment = new TemporaryAppEnvironment();
        Directory.CreateDirectory(Path.Combine(environment.WorkerDirectory, AppPaths.WorkerModuleName));
        var service = new SettingsService();

        var defaults = await service.GetAsync();

        Assert.Equal("python", defaults.WorkerPythonCommand);
    }

    [Fact]
    public async Task SettingsService_migrates_bundled_worker_to_python_when_source_worker_module_is_available()
    {
        using var environment = new TemporaryAppEnvironment();
        Directory.CreateDirectory(Path.Combine(environment.WorkerDirectory, AppPaths.WorkerModuleName));
        var service = new SettingsService();
        var bundledWorker = AppPaths.GetBundledWorkerExecutablePath();
        Assert.NotNull(bundledWorker);

        await service.SaveAsync((await service.GetAsync()) with
        {
            WorkerPythonCommand = bundledWorker!,
            WorkerModuleDirectory = environment.WorkerDirectory,
        });

        var reloaded = await service.GetAsync();

        Assert.Equal("python", reloaded.WorkerPythonCommand);
    }

    [Fact]
    public async Task SettingsViewModel_RunDoctorAsync_uses_current_unsaved_form_values_as_override()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                0,
                new[]
                {
                    new WorkerEvent("completed", DateTimeOffset.UtcNow, "Doctor completed"),
                }));
        var viewModel = new SettingsViewModel(settingsService, workerHost, new FakeLibraryRepository())
        {
            DatabasePath = Path.Combine(environment.RootPath, "draft", "library.db"),
            WorkerPythonCommand = "py-custom",
            WorkerModuleDirectory = Path.Combine(environment.RootPath, "worker-draft"),
            Locale = "fr-FR",
            Country = "fr",
            RequestTimeoutSeconds = 42,
            RequestDelayMilliseconds = 123,
            MaxConcurrentRequests = 3,
            PreferredOpenAiModel = "gpt-4.1",
            PreferredGeminiModel = "gemini-2.5-flash",
            OpenAiApiKey = "draft-secret",
        };

        await viewModel.RunDoctorAsync();

        var request = Assert.Single(workerHost.Requests);
        Assert.Equal("db-doctor", request.Command);
        Assert.NotNull(request.SettingsOverride);
        Assert.Equal(viewModel.DatabasePath, request.SettingsOverride!.DatabasePath);
        Assert.Equal(viewModel.WorkerPythonCommand, request.SettingsOverride.WorkerPythonCommand);
        Assert.Equal(viewModel.WorkerModuleDirectory, request.SettingsOverride.WorkerModuleDirectory);
        Assert.Equal("fr-FR", request.SettingsOverride.Locale);
        Assert.Equal("FR", request.SettingsOverride.Country);
        Assert.Equal(42, request.SettingsOverride.RequestTimeoutSeconds);
        Assert.Equal(123, request.SettingsOverride.RequestDelayMilliseconds);
        Assert.Equal(3, request.SettingsOverride.MaxConcurrentRequests);
        Assert.Equal(OpenAiModels.DefaultPreferredModel, request.SettingsOverride.PreferredOpenAiModel);
        Assert.Equal("Doctor completed", viewModel.StatusMessage);
    }

    [Fact]
    public async Task SettingsViewModel_RunDoctorAsync_normalizes_relative_paths_before_invoking_worker()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                0,
                new[]
                {
                    new WorkerEvent("completed", DateTimeOffset.UtcNow, "Doctor completed"),
                }));
        var viewModel = new SettingsViewModel(settingsService, workerHost, new FakeLibraryRepository())
        {
            DatabasePath = ".\\draft\\library.db",
            WorkerPythonCommand = "python",
            WorkerModuleDirectory = ".\\draft\\worker-src",
        };

        await viewModel.RunDoctorAsync();

        var request = Assert.Single(workerHost.Requests);
        Assert.Equal(Path.GetFullPath(".\\draft\\library.db"), request.SettingsOverride!.DatabasePath);
        Assert.Equal(Path.GetFullPath(".\\draft\\worker-src"), request.SettingsOverride.WorkerModuleDirectory);
        Assert.Equal(Path.GetFullPath(".\\draft\\library.db"), viewModel.DatabasePath);
        Assert.Equal(Path.GetFullPath(".\\draft\\worker-src"), viewModel.WorkerModuleDirectory);
    }

    [Fact]
    public async Task SettingsViewModel_RunDoctorAsync_surfaces_worker_failures()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                1,
                new[]
                {
                    new WorkerEvent("failed", DateTimeOffset.UtcNow, "Schema mismatch detected"),
                }));
        var viewModel = new SettingsViewModel(settingsService, workerHost, new FakeLibraryRepository())
        {
            DatabasePath = Path.Combine(environment.RootPath, "draft", "library.db"),
            WorkerPythonCommand = "python",
            WorkerModuleDirectory = Path.Combine(environment.RootPath, "worker"),
        };

        await viewModel.RunDoctorAsync();

        Assert.Equal("Database check failed: Schema mismatch detected", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task SettingsViewModel_RefreshStorageSnapshotAsync_updates_storage_summary()
    {
        using var culture = new CultureScope("en-US");
        var settingsService = new FakeSettingsService();
        var workerHost = new FakeWorkerProcessHost();
        var libraryRepository = new FakeLibraryRepository
        {
            StorageSnapshot = new StorageSnapshot("library.db", true, 4096, 1024, 512, 6, 2130, 0, 0, "wal"),
        };
        var viewModel = new SettingsViewModel(settingsService, workerHost, libraryRepository);

        await viewModel.LoadAsync();
        libraryRepository.StorageSnapshot = new StorageSnapshot("library.db", true, 8192, 0, 1024, 7, 2400, 1, 1, "wal");

        await viewModel.RefreshStorageSnapshotAsync();

        Assert.NotNull(viewModel.StorageSnapshot);
        Assert.Equal("8 KiB", viewModel.StorageFootprintText);
        Assert.Equal(
            AppText.Format("Settings.StorageSnapshotCountsFormat", 7, 2400, 1, 1),
            viewModel.StorageCountsText);
        Assert.Equal(AppText.Get("Settings.StorageSnapshotRefreshed"), viewModel.StatusMessage);
    }

    [Fact]
    public async Task SettingsViewModel_CompactDatabaseAsync_updates_snapshot_and_reports_reclaimed_space()
    {
        using var culture = new CultureScope("en-US");
        var settingsService = new FakeSettingsService();
        var workerHost = new FakeWorkerProcessHost();
        var beforeSnapshot = new StorageSnapshot("library.db", true, 4096, 1024, 512, 6, 2130, 0, 0, "wal");
        var afterSnapshot = new StorageSnapshot("library.db", true, 2048, 0, 0, 6, 2130, 0, 0, "wal");
        var libraryRepository = new FakeLibraryRepository
        {
            StorageSnapshot = beforeSnapshot,
            CompactedStorageSnapshot = afterSnapshot,
        };
        var viewModel = new SettingsViewModel(settingsService, workerHost, libraryRepository);

        await viewModel.LoadAsync();
        await viewModel.CompactDatabaseAsync();

        Assert.Equal(afterSnapshot, viewModel.StorageSnapshot);
        Assert.Equal("2 KiB", viewModel.StorageFootprintText);
        Assert.Equal(
            AppText.Format("Settings.StorageCompacted", "2 KiB", "3 KiB"),
            viewModel.StatusMessage);
    }

    private static string GetExpectedDefaultWorkerCommand()
    {
        var workerModuleDirectory = AppPaths.GetDefaultWorkerModuleDirectory();
        return AppPaths.ContainsWorkerModule(workerModuleDirectory)
            ? "python"
            : AppPaths.GetBundledWorkerExecutablePath() ?? "python";
    }
}
