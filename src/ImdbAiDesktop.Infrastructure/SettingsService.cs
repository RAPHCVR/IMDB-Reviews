using System.Text.Json;
using System.Runtime.Versioning;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Infrastructure.Support;
using System.Security.Cryptography;

namespace ImdbAiDesktop.Infrastructure;

[SupportedOSPlatform("windows")]
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<AppSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var settingsPath = AppPaths.GetDefaultSettingsPath();
            var settings = await TryLoadJsonAsync<PersistedSettings>(settingsPath, cancellationToken);
            if (settings is null)
            {
                var defaults = CreateDefaults();
                await SaveCoreAsync(defaults, cancellationToken);
                return defaults;
            }

            var persisted = settings.ToModel();
            if (ShouldMigrateLegacyRegionalDefaults(settings))
            {
                persisted = persisted with
                {
                    Locale = AppLocalization.ResolveDefaultLocale(),
                    Country = AppLocalization.ResolveDefaultCountry(),
                };
            }

            var normalized = NormalizeSettings(persisted);
            if (normalized != persisted || string.IsNullOrWhiteSpace(settings.UiLanguage) || ShouldMigrateLegacyRegionalDefaults(settings))
            {
                await SaveCoreAsync(normalized, cancellationToken);
            }

            return normalized;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await SaveCoreAsync(settings, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var secrets = await LoadSecretsAsync(cancellationToken);
            return secrets.TryGetValue(secretName, out var protectedValue)
                ? TryUnprotectSecret(protectedValue)
                : null;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveSecretAsync(
        string secretName,
        string? value,
        CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var secrets = await LoadSecretsAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(value))
            {
                secrets.Remove(secretName);
            }
            else
            {
                secrets[secretName] = DpapiSecretProtector.Protect(value);
            }

            var secretsPath = AppPaths.GetDefaultSecretsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(secretsPath)!);
            await WriteTextAtomicallyAsync(
                secretsPath,
                JsonSerializer.Serialize(secrets, JsonOptions),
                cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private static AppSettings CreateDefaults()
    {
        var bundledWorker = AppPaths.GetBundledWorkerExecutablePath();
        var workerModuleDirectory = AppPaths.GetDefaultWorkerModuleDirectory();

        return new AppSettings(
            DatabasePath: AppPaths.GetDefaultDatabasePath(),
            WorkerPythonCommand: WorkerCommandResolver.GetDefaultWorkerCommand(workerModuleDirectory, bundledWorker),
            WorkerModuleDirectory: workerModuleDirectory,
            Locale: AppLocalization.ResolveDefaultLocale(),
            Country: AppLocalization.ResolveDefaultCountry(),
            UiLanguage: AppLocalization.DefaultUiLanguage,
            RequestTimeoutSeconds: 30,
            RequestDelayMilliseconds: 200,
            MaxConcurrentRequests: 1,
            PreferredOpenAiModel: OpenAiModels.DefaultPreferredModel,
            PreferredGeminiModel: null);
    }

    private static async Task SaveCoreAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var settingsPath = AppPaths.GetDefaultSettingsPath();
        Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
        var persisted = PersistedSettings.FromModel(NormalizeSettings(settings));
        await WriteTextAtomicallyAsync(
            settingsPath,
            JsonSerializer.Serialize(persisted, JsonOptions),
            cancellationToken);
    }

    private static async Task<Dictionary<string, string>> LoadSecretsAsync(CancellationToken cancellationToken)
    {
        var path = AppPaths.GetDefaultSecretsPath();
        return await TryLoadJsonAsync<Dictionary<string, string>>(path, cancellationToken)
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private static AppSettings NormalizeSettings(AppSettings settings)
    {
        var defaults = CreateDefaults();
        var normalizedWorkerModuleDirectory = NormalizeAbsolutePath(settings.WorkerModuleDirectory, defaults.WorkerModuleDirectory);
        return new AppSettings(
            DatabasePath: NormalizeAbsolutePath(settings.DatabasePath, defaults.DatabasePath),
            WorkerPythonCommand: WorkerCommandResolver.NormalizeWorkerCommand(
                settings.WorkerPythonCommand,
                normalizedWorkerModuleDirectory,
                AppPaths.GetBundledWorkerExecutablePath()),
            WorkerModuleDirectory: normalizedWorkerModuleDirectory,
            Locale: string.IsNullOrWhiteSpace(settings.Locale) ? defaults.Locale : settings.Locale,
            Country: string.IsNullOrWhiteSpace(settings.Country) ? defaults.Country : settings.Country.ToUpperInvariant(),
            UiLanguage: AppLocalization.Normalize(settings.UiLanguage),
            RequestTimeoutSeconds: Math.Max(5, settings.RequestTimeoutSeconds),
            RequestDelayMilliseconds: Math.Max(0, settings.RequestDelayMilliseconds),
            MaxConcurrentRequests: Math.Max(1, settings.MaxConcurrentRequests),
            PreferredOpenAiModel: NormalizePreferredOpenAiModel(settings.PreferredOpenAiModel, defaults.PreferredOpenAiModel!),
            PreferredGeminiModel: string.IsNullOrWhiteSpace(settings.PreferredGeminiModel) ? null : settings.PreferredGeminiModel);
    }

    private static string NormalizePreferredOpenAiModel(string? preferredModel, string fallbackModel)
    {
        return OpenAiModels.NormalizePreferredModel(preferredModel ?? fallbackModel);
    }

    private static string NormalizeAbsolutePath(string? path, string fallbackPath)
    {
        var candidate = string.IsNullOrWhiteSpace(path) ? fallbackPath : path.Trim();
        return Path.GetFullPath(candidate);
    }

    private static bool ShouldMigrateLegacyRegionalDefaults(PersistedSettings settings)
    {
        return string.IsNullOrWhiteSpace(settings.UiLanguage) &&
            string.Equals(settings.Locale, "en-US", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(settings.Country, "US", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<T?> TryLoadJsonAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            await BackupCorruptFileAsync(path, cancellationToken);
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static async Task BackupCorruptFileAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var directory = Path.GetDirectoryName(path)!;
        var backupPath = Path.Combine(
            directory,
            $"{Path.GetFileNameWithoutExtension(path)}.corrupt.{DateTime.UtcNow:yyyyMMddHHmmssfff}{Path.GetExtension(path)}");

        await Task.Run(() => File.Move(path, backupPath, overwrite: false), cancellationToken);
    }

    private static async Task WriteTextAtomicallyAsync(string path, string content, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(directory, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        await File.WriteAllTextAsync(tempPath, content, cancellationToken);

        if (File.Exists(path))
        {
            File.Replace(tempPath, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(tempPath, path);
        }
    }

    private static string? TryUnprotectSecret(string protectedValue)
    {
        try
        {
            return DpapiSecretProtector.Unprotect(protectedValue);
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private sealed class PersistedSettings
    {
        public string DatabasePath { get; init; } = string.Empty;

        public string WorkerPythonCommand { get; init; } = "python";

        public string WorkerModuleDirectory { get; init; } = string.Empty;

        public string Locale { get; init; } = "en-US";

        public string Country { get; init; } = "US";

        public string? UiLanguage { get; init; }

        public int RequestTimeoutSeconds { get; init; } = 30;

        public int RequestDelayMilliseconds { get; init; } = 200;

        public int MaxConcurrentRequests { get; init; } = 1;

        public string? PreferredOpenAiModel { get; init; }

        public string? PreferredGeminiModel { get; init; }

        public AppSettings ToModel()
        {
            return new AppSettings(
                DatabasePath,
                WorkerPythonCommand,
                WorkerModuleDirectory,
                Locale,
                Country,
                AppLocalization.Parse(UiLanguage),
                RequestTimeoutSeconds,
                RequestDelayMilliseconds,
                MaxConcurrentRequests,
                PreferredOpenAiModel,
                PreferredGeminiModel);
        }

        public static PersistedSettings FromModel(AppSettings settings)
        {
            return new PersistedSettings
            {
                DatabasePath = settings.DatabasePath,
                WorkerPythonCommand = settings.WorkerPythonCommand,
                WorkerModuleDirectory = settings.WorkerModuleDirectory,
                Locale = settings.Locale,
                Country = settings.Country,
                UiLanguage = AppLocalization.ToStorageValue(settings.UiLanguage),
                RequestTimeoutSeconds = settings.RequestTimeoutSeconds,
                RequestDelayMilliseconds = settings.RequestDelayMilliseconds,
                MaxConcurrentRequests = settings.MaxConcurrentRequests,
                PreferredOpenAiModel = settings.PreferredOpenAiModel,
                PreferredGeminiModel = settings.PreferredGeminiModel,
            };
        }
    }
}
