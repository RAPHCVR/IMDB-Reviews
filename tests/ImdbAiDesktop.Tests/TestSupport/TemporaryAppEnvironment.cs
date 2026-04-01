using ImdbAiDesktop.Infrastructure.Support;

namespace ImdbAiDesktop.Tests.TestSupport;

internal sealed class TemporaryAppEnvironment : IDisposable
{
    private readonly string? originalAppDataRoot;
    private readonly string? originalWorkerDirectory;

    public TemporaryAppEnvironment()
    {
        originalAppDataRoot = Environment.GetEnvironmentVariable(AppPaths.AppDataRootEnvironmentVariable);
        originalWorkerDirectory = Environment.GetEnvironmentVariable(AppPaths.WorkerDirectoryEnvironmentVariable);

        RootPath = Path.Combine(Path.GetTempPath(), "ImdbAiDesktopTests", Guid.NewGuid().ToString("N"));
        WorkerDirectory = Path.Combine(RootPath, "worker-src");

        Directory.CreateDirectory(RootPath);
        Directory.CreateDirectory(WorkerDirectory);

        Environment.SetEnvironmentVariable(AppPaths.AppDataRootEnvironmentVariable, RootPath);
        Environment.SetEnvironmentVariable(AppPaths.WorkerDirectoryEnvironmentVariable, WorkerDirectory);
    }

    public string RootPath { get; }

    public string WorkerDirectory { get; }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(AppPaths.AppDataRootEnvironmentVariable, originalAppDataRoot);
        Environment.SetEnvironmentVariable(AppPaths.WorkerDirectoryEnvironmentVariable, originalWorkerDirectory);

        if (Directory.Exists(RootPath))
        {
            try
            {
                Directory.Delete(RootPath, recursive: true);
            }
            catch (IOException)
            {
                // Ignore test cleanup races with SQLite background handles.
            }
            catch (UnauthorizedAccessException)
            {
                // Ignore test cleanup races with SQLite background handles.
            }
        }
    }
}
