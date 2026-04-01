using System.Text.Json;
using System.Collections.Concurrent;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Infrastructure;

public sealed class SyncJobService(
    ILibraryRepository libraryRepository,
    IWorkerProcessHost workerProcessHost) : ISyncJobService
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly ConcurrentDictionary<long, CancellationTokenSource> runningJobs = new();

    public bool IsBusy => !runningJobs.IsEmpty;

    public Task<SyncJobRecord> SyncChartAsync(
        string chart,
        int limit,
        CancellationToken cancellationToken = default)
    {
        return RunJobAsync(
            command: "sync-chart",
            arguments: new[]
            {
                "--chart",
                chart,
                "--limit",
                limit.ToString(),
            },
            message: $"Syncing chart '{chart}'",
            cancellationToken: cancellationToken);
    }

    public Task<SyncJobRecord> SyncListAsync(
        string listId,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var arguments = new List<string>
        {
            "--list-id",
            listId,
        };

        if (limit.HasValue)
        {
            arguments.Add("--limit");
            arguments.Add(limit.Value.ToString());
        }

        return RunJobAsync("sync-list", arguments, $"Syncing IMDb list '{listId}'", cancellationToken);
    }

    public Task<SyncJobRecord> SyncTitleAsync(
        string titleId,
        CancellationToken cancellationToken = default)
    {
        return RunJobAsync(
            "sync-title",
            new[]
            {
                "--title-id",
                titleId,
            },
            $"Syncing title '{titleId}'",
            cancellationToken);
    }

    public Task<SyncJobRecord> SyncReviewsAsync(
        string titleId,
        ReviewSyncOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var syncOptions = options ?? new ReviewSyncOptions();
        var arguments = new List<string>
        {
            "--title-id",
            titleId,
            "--max-pages",
            syncOptions.MaxPages.ToString(),
            "--sort-by",
            syncOptions.SortBy,
            "--sort-order",
            syncOptions.SortOrder,
        };

        if (syncOptions.Resume)
        {
            arguments.Add("--resume");
        }

        if (syncOptions.MergeExisting)
        {
            arguments.Add("--merge");
        }

        return RunJobAsync(
            "sync-reviews",
            arguments,
            $"Syncing reviews for '{titleId}' ({syncOptions.SortBy}/{syncOptions.SortOrder}, {syncOptions.MaxPages} page(s))",
            cancellationToken);
    }

    public async Task<SyncJobRecord> RetryAsync(long jobId, CancellationToken cancellationToken = default)
    {
        var job = await libraryRepository.GetJobAsync(jobId, cancellationToken)
            ?? throw new InvalidOperationException($"Job {jobId} was not found.");

        var arguments = JsonSerializer.Deserialize<string[]>(job.ArgumentsJson) ?? Array.Empty<string>();
        return await RunJobAsync(job.Command, arguments, $"Retrying job {jobId}", cancellationToken);
    }

    public async Task CancelAsync(long jobId, CancellationToken cancellationToken = default)
    {
        if (!runningJobs.TryGetValue(jobId, out var cts))
        {
            throw new InvalidOperationException("Only a running job can be cancelled.");
        }

        cts.Cancel();

        await libraryRepository.AppendJobLogAsync(
            jobId,
            $"[{DateTimeOffset.UtcNow:HH:mm:ss}] cancel: Cancellation requested",
            cancellationToken);
    }

    private async Task<SyncJobRecord> RunJobAsync(
        string command,
        IReadOnlyList<string> arguments,
        string message,
        CancellationToken cancellationToken)
    {
        var argumentsJson = JsonSerializer.Serialize(arguments);
        var jobId = await libraryRepository.CreateJobAsync(command, argumentsJson, message, cancellationToken);

        await gate.WaitAsync(cancellationToken);
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        runningJobs[jobId] = linkedCancellation;

        try
        {
            await libraryRepository.UpdateJobAsync(
                jobId,
                SyncJobStatus.Running,
                message: message,
                cancellationToken: cancellationToken);

            var result = await workerProcessHost.RunAsync(
                new WorkerCommandRequest(command, arguments),
                onEvent: async workerEvent => await HandleWorkerEventAsync(jobId, workerEvent, cancellationToken),
                cancellationToken: linkedCancellation.Token);

            var status = linkedCancellation.IsCancellationRequested
                ? SyncJobStatus.Cancelled
                : result.ExitCode == 0
                    ? SyncJobStatus.Succeeded
                    : SyncJobStatus.Failed;

            var terminalEvent = result.Events.LastOrDefault(workerEvent =>
                workerEvent.EventType is "completed" or "failed" or "cancelled");
            var processedCount = ExtractProcessedCount(result.Events);
            var terminalMessage = ResolveTerminalMessage(terminalEvent);
            var errorText = status == SyncJobStatus.Failed
                ? BuildFailureDetail(result.Events)
                : null;

            await libraryRepository.UpdateJobAsync(
                jobId,
                status,
                message: terminalMessage ?? message,
                errorText: string.IsNullOrWhiteSpace(errorText) ? null : errorText,
                processedCount: processedCount,
                exitCode: result.ExitCode,
                cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await libraryRepository.UpdateJobAsync(
                jobId,
                SyncJobStatus.Cancelled,
                message: "Job cancelled",
                cancellationToken: CancellationToken.None);
        }
        finally
        {
            runningJobs.TryRemove(jobId, out _);
            gate.Release();
        }

        return await libraryRepository.GetJobAsync(jobId, cancellationToken)
            ?? throw new InvalidOperationException($"Job {jobId} disappeared after execution.");
    }

    private async Task HandleWorkerEventAsync(
        long jobId,
        WorkerEvent workerEvent,
        CancellationToken cancellationToken)
    {
        var payloadPreview = string.IsNullOrWhiteSpace(workerEvent.PayloadJson)
            ? string.Empty
            : $" {workerEvent.PayloadJson}";
        var logLine = $"[{workerEvent.Timestamp:HH:mm:ss}] {workerEvent.EventType}: {workerEvent.Message ?? workerEvent.Code ?? string.Empty}{payloadPreview}".Trim();
        await libraryRepository.AppendJobLogAsync(jobId, logLine, cancellationToken);

        var processedCount = ExtractProcessedCount(new[] { workerEvent });
        if (processedCount.HasValue)
        {
            await libraryRepository.UpdateJobAsync(
                jobId,
                SyncJobStatus.Running,
                processedCount: processedCount,
                cancellationToken: cancellationToken);
        }
    }

    private static int? ExtractProcessedCount(IEnumerable<WorkerEvent> workerEvents)
    {
        foreach (var workerEvent in workerEvents.Reverse())
        {
            if (string.IsNullOrWhiteSpace(workerEvent.PayloadJson))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(workerEvent.PayloadJson);
                foreach (var propertyName in new[] { "processed_count", "imported_review_count", "imported_count", "review_count", "batch_review_count", "title_count", "count" })
                {
                    if (document.RootElement.TryGetProperty(propertyName, out var property) &&
                        property.ValueKind == JsonValueKind.Number &&
                        property.TryGetInt32(out var value))
                    {
                        return value;
                    }
                }
            }
            catch (JsonException)
            {
                // Ignore invalid payloads in progress parsing.
            }
        }

        return null;
    }

    private static string? BuildFailureDetail(IReadOnlyList<WorkerEvent> workerEvents)
    {
        var warningLines = workerEvents
            .Where(item => item.EventType == "warning")
            .Select(item => ResolveTerminalMessage(item))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (warningLines.Length > 0)
        {
            return string.Join(Environment.NewLine, warningLines);
        }

        return ResolveTerminalMessage(
            workerEvents.LastOrDefault(item => item.EventType is "failed" or "cancelled"));
    }

    private static string? ResolveTerminalMessage(WorkerEvent? workerEvent)
    {
        if (workerEvent is null)
        {
            return null;
        }

        var message = workerEvent.Message?.Trim();
        var payloadError = TryGetPayloadError(workerEvent.PayloadJson);
        if (string.IsNullOrWhiteSpace(message))
        {
            return payloadError;
        }

        if (string.Equals(message, "Worker command failed", StringComparison.OrdinalIgnoreCase))
        {
            return payloadError ?? message;
        }

        if (string.IsNullOrWhiteSpace(payloadError) ||
            message.Contains(payloadError, StringComparison.OrdinalIgnoreCase))
        {
            return message;
        }

        return $"{message}: {payloadError}";
    }

    private static string? TryGetPayloadError(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            var root = document.RootElement;
            foreach (var propertyName in new[] { "error", "message", "detail" })
            {
                if (!root.TryGetProperty(propertyName, out var property) ||
                    property.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var value = property.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }
}
