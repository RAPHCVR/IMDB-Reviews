using ImdbAiDesktop.Infrastructure.Support;

namespace ImdbAiDesktop.Tests;

public sealed class WorkerCommandResolverTests
{
    [Fact]
    public void ResolveRuntimeWorkerCommand_prefers_python_when_source_worker_is_available_and_bundled_worker_is_configured()
    {
        var root = Path.Combine(Path.GetTempPath(), "ImdbAiDesktopTests", Guid.NewGuid().ToString("N"));
        var workerModuleDirectory = Path.Combine(root, "worker-src");
        Directory.CreateDirectory(Path.Combine(workerModuleDirectory, AppPaths.WorkerModuleName));
        var bundledWorker = Path.Combine(root, "imdb_worker.exe");

        var resolved = WorkerCommandResolver.ResolveRuntimeWorkerCommand(
            bundledWorker,
            workerModuleDirectory,
            bundledWorker,
            workerDirectoryOverride: null);

        Assert.Equal("python", resolved);
    }

    [Fact]
    public void ResolveRuntimeWorkerCommand_preserves_custom_non_python_command()
    {
        var root = Path.Combine(Path.GetTempPath(), "ImdbAiDesktopTests", Guid.NewGuid().ToString("N"));
        var workerModuleDirectory = Path.Combine(root, "worker-src");
        Directory.CreateDirectory(Path.Combine(workerModuleDirectory, AppPaths.WorkerModuleName));
        var bundledWorker = Path.Combine(root, "imdb_worker.exe");
        var customCommand = Path.Combine(root, "custom-worker.exe");

        var resolved = WorkerCommandResolver.ResolveRuntimeWorkerCommand(
            customCommand,
            workerModuleDirectory,
            bundledWorker,
            workerDirectoryOverride: null);

        Assert.Equal(customCommand, resolved);
    }
}
