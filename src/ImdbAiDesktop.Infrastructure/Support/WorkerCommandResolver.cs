namespace ImdbAiDesktop.Infrastructure.Support;

internal static class WorkerCommandResolver
{
    private const string PythonCommand = "python";

    public static string GetDefaultWorkerCommand(string workerModuleDirectory, string? bundledWorkerPath)
        => AppPaths.ContainsWorkerModule(workerModuleDirectory) ? PythonCommand : bundledWorkerPath ?? PythonCommand;

    public static string NormalizeWorkerCommand(
        string? configuredCommand,
        string workerModuleDirectory,
        string? bundledWorkerPath)
    {
        var normalized = string.IsNullOrWhiteSpace(configuredCommand)
            ? GetDefaultWorkerCommand(workerModuleDirectory, bundledWorkerPath)
            : configuredCommand.Trim();

        return ShouldUsePythonSourceWorker(normalized, workerModuleDirectory, bundledWorkerPath)
            ? PythonCommand
            : normalized;
    }

    public static string ResolveRuntimeWorkerCommand(
        string configuredCommand,
        string workerModuleDirectory,
        string? bundledWorkerPath,
        string? workerDirectoryOverride)
    {
        if (ShouldUsePythonSourceWorker(configuredCommand, workerModuleDirectory, bundledWorkerPath))
        {
            return PythonCommand;
        }

        if (!string.IsNullOrWhiteSpace(workerDirectoryOverride) ||
            bundledWorkerPath is null ||
            !IsPythonCommand(configuredCommand))
        {
            return configuredCommand;
        }

        return bundledWorkerPath;
    }

    public static bool IsPythonCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return true;
        }

        var fileName = Path.GetFileNameWithoutExtension(command).ToLowerInvariant();
        return fileName is "python" or "python3" or "py";
    }

    private static bool ShouldUsePythonSourceWorker(
        string configuredCommand,
        string workerModuleDirectory,
        string? bundledWorkerPath)
    {
        if (!AppPaths.ContainsWorkerModule(workerModuleDirectory))
        {
            return false;
        }

        if (IsPythonCommand(configuredCommand))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(bundledWorkerPath) &&
            PathsEqual(configuredCommand, bundledWorkerPath);
    }

    private static bool PathsEqual(string left, string right)
    {
        try
        {
            return string.Equals(
                Path.GetFullPath(left),
                Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }
}
