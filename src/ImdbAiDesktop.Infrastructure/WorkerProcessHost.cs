using System.Diagnostics;
using System.Text.Json;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Infrastructure.Support;

namespace ImdbAiDesktop.Infrastructure;

public sealed class WorkerProcessHost(ISettingsService settingsService) : IWorkerProcessHost
{
    public async Task<WorkerCommandResult> RunAsync(
        WorkerCommandRequest request,
        Func<WorkerEvent, Task>? onEvent = null,
        CancellationToken cancellationToken = default)
    {
        var settings = request.SettingsOverride ?? await settingsService.GetAsync(cancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(settings.DatabasePath)!);
        var workerCommand = ResolveWorkerCommand(settings);
        var workerWorkingDirectory = ResolveWorkerWorkingDirectory(settings, request, workerCommand);
        var runAsPythonModule = IsPythonCommand(workerCommand);

        var startInfo = new ProcessStartInfo
        {
            FileName = workerCommand,
            WorkingDirectory = workerWorkingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        if (runAsPythonModule)
        {
            startInfo.ArgumentList.Add("-m");
            startInfo.ArgumentList.Add("imdb_worker");
        }

        startInfo.ArgumentList.Add("--json");
        startInfo.ArgumentList.Add("--db");
        startInfo.ArgumentList.Add(settings.DatabasePath);
        startInfo.ArgumentList.Add("--locale");
        startInfo.ArgumentList.Add(settings.Locale);
        startInfo.ArgumentList.Add("--country");
        startInfo.ArgumentList.Add(settings.Country);
        startInfo.ArgumentList.Add("--timeout");
        startInfo.ArgumentList.Add(settings.RequestTimeoutSeconds.ToString());
        startInfo.ArgumentList.Add("--delay-ms");
        startInfo.ArgumentList.Add(settings.RequestDelayMilliseconds.ToString());
        startInfo.ArgumentList.Add("--max-concurrent");
        startInfo.ArgumentList.Add(settings.MaxConcurrentRequests.ToString());
        startInfo.ArgumentList.Add(request.Command);

        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var events = new List<WorkerEvent>();

        if (!process.Start())
        {
            throw new InvalidOperationException($"Could not start worker process for command '{request.Command}'.");
        }

        using var registration = cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore cancellation races.
            }
        });

        async Task CaptureStdOutAsync()
        {
            while (await process.StandardOutput.ReadLineAsync(cancellationToken) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var workerEvent = ParseEvent(line);
                events.Add(workerEvent);
                if (onEvent is not null)
                {
                    await onEvent(workerEvent);
                }
            }
        }

        async Task CaptureStdErrAsync()
        {
            while (await process.StandardError.ReadLineAsync(cancellationToken) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var workerEvent = new WorkerEvent(
                    EventType: "warning",
                    Timestamp: DateTimeOffset.UtcNow,
                    Message: line);
                events.Add(workerEvent);
                if (onEvent is not null)
                {
                    await onEvent(workerEvent);
                }
            }
        }

        await Task.WhenAll(CaptureStdOutAsync(), CaptureStdErrAsync(), process.WaitForExitAsync(cancellationToken));
        return new WorkerCommandResult(process.ExitCode, events);
    }

    private static string ResolveWorkerCommand(AppSettings settings)
    {
        var bundledWorker = AppPaths.GetBundledWorkerExecutablePath();
        var workerDirectoryOverride = Environment.GetEnvironmentVariable(AppPaths.WorkerDirectoryEnvironmentVariable);
        var configuredCommand = settings.WorkerPythonCommand;
        return WorkerCommandResolver.ResolveRuntimeWorkerCommand(
            configuredCommand,
            settings.WorkerModuleDirectory,
            bundledWorker,
            workerDirectoryOverride);
    }

    private static string ResolveWorkerWorkingDirectory(
        AppSettings settings,
        WorkerCommandRequest request,
        string workerCommand)
    {
        if (!IsPythonCommand(workerCommand))
        {
            return request.WorkingDirectory
                ?? Path.GetDirectoryName(workerCommand)
                ?? AppContext.BaseDirectory;
        }

        return request.WorkingDirectory ?? settings.WorkerModuleDirectory;
    }

    private static bool IsPythonCommand(string command)
        => WorkerCommandResolver.IsPythonCommand(command);

    private static WorkerEvent ParseEvent(string line)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        return new WorkerEvent(
            EventType: root.TryGetProperty("event", out var eventProperty) ? eventProperty.GetString() ?? "unknown" : "unknown",
            Timestamp: root.TryGetProperty("timestamp", out var timestampProperty)
                && DateTimeOffset.TryParse(timestampProperty.GetString(), out var timestamp)
                    ? timestamp
                    : DateTimeOffset.UtcNow,
            Message: root.TryGetProperty("message", out var messageProperty) ? messageProperty.GetString() : null,
            Code: root.TryGetProperty("code", out var codeProperty) ? codeProperty.GetString() : null,
            PayloadJson: root.TryGetProperty("data", out var payloadProperty) ? payloadProperty.GetRawText() : null);
    }
}
