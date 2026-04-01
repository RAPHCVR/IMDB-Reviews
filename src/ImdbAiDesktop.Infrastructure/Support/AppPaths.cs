namespace ImdbAiDesktop.Infrastructure.Support;

public static class AppPaths
{
    public const string AppFolderName = "ImdbAiDesktop";
    public const string WorkerModuleName = "imdb_worker";
    public const string AppDataRootEnvironmentVariable = "IMDB_AI_DESKTOP_APPDATA_ROOT";
    public const string WorkerDirectoryEnvironmentVariable = "IMDB_AI_DESKTOP_WORKER_DIR";
    public const string BundledWorkerExecutableName = "imdb_worker.exe";
    public const string PortableModeMarkerFileName = ".portable";
    public const string PortableDataDirectoryName = "portable-data";

    public static string GetAppDataRoot()
    {
        var overriddenRoot = Environment.GetEnvironmentVariable(AppDataRootEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overriddenRoot))
        {
            return Path.GetFullPath(overriddenRoot);
        }

        var portableRoot = TryResolvePortableAppDataRoot(AppContext.BaseDirectory);
        if (!string.IsNullOrWhiteSpace(portableRoot))
        {
            return portableRoot;
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppFolderName);
    }

    public static string GetDefaultDatabasePath()
    {
        return Path.Combine(GetAppDataRoot(), "data", "imdb.db");
    }

    public static string GetDefaultSettingsPath()
    {
        return Path.Combine(GetAppDataRoot(), "settings.json");
    }

    public static string GetDefaultSecretsPath()
    {
        return Path.Combine(GetAppDataRoot(), "secrets.json");
    }

    public static string GetDefaultWorkerModuleDirectory()
    {
        var overriddenWorkerDirectory = Environment.GetEnvironmentVariable(WorkerDirectoryEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overriddenWorkerDirectory))
        {
            return Path.GetFullPath(overriddenWorkerDirectory);
        }

        var bundledWorker = GetBundledWorkerExecutablePath();
        if (bundledWorker is not null)
        {
            return Path.GetDirectoryName(bundledWorker)!;
        }

        var repoRoot = ResolveRepoRoot();
        if (repoRoot is null)
        {
            return Path.Combine(AppContext.BaseDirectory, "tools", "imdb_worker", "src");
        }

        return Path.Combine(repoRoot, "tools", "imdb_worker", "src");
    }

    public static string? ResolveRepoRoot()
    {
        var candidates = new[]
        {
            new DirectoryInfo(AppContext.BaseDirectory),
            new DirectoryInfo(Environment.CurrentDirectory),
        };

        foreach (var candidate in candidates)
        {
            var current = candidate;
            while (current is not null)
            {
                var workerPath = Path.Combine(current.FullName, "tools", "imdb_worker", "src", WorkerModuleName);
                var solutionPath = Path.Combine(current.FullName, $"{AppFolderName}.slnx");
                if (Directory.Exists(workerPath) || File.Exists(solutionPath))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }
        }

        return null;
    }

    public static string? GetBundledWorkerExecutablePath()
    {
        var candidate = Path.Combine(AppContext.BaseDirectory, BundledWorkerExecutableName);
        return File.Exists(candidate) ? candidate : null;
    }

    public static bool ContainsWorkerModule(string? workerModuleDirectory)
    {
        if (string.IsNullOrWhiteSpace(workerModuleDirectory))
        {
            return false;
        }

        var candidate = Path.Combine(Path.GetFullPath(workerModuleDirectory), WorkerModuleName);
        return Directory.Exists(candidate);
    }

    internal static string? TryResolvePortableAppDataRoot(string? baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return null;
        }

        var normalizedBaseDirectory = Path.GetFullPath(baseDirectory);
        var portableDataDirectory = Path.Combine(normalizedBaseDirectory, PortableDataDirectoryName);
        var portableMarkerPath = Path.Combine(normalizedBaseDirectory, PortableModeMarkerFileName);

        return File.Exists(portableMarkerPath) || Directory.Exists(portableDataDirectory)
            ? portableDataDirectory
            : null;
    }
}
