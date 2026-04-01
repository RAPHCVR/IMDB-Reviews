using System.Text.Json;

namespace ImdbAiDesktop.Core.Models;

public static class WorkerCommandFailures
{
    public static InvalidOperationException CreateException(
        WorkerCommandResult result,
        string operationLabel)
    {
        return new InvalidOperationException(BuildMessage(result, operationLabel));
    }

    public static string BuildMessage(WorkerCommandResult result, string operationLabel)
    {
        var prefix = string.IsNullOrWhiteSpace(operationLabel)
            ? "Worker command failed"
            : operationLabel.Trim();

        var detail =
            ResolveEventDetail(
                result.Events.LastOrDefault(evt => evt.EventType is "failed" or "cancelled"))
            ?? ResolveEventDetail(
                result.Events.LastOrDefault(evt => evt.EventType == "warning"))
            ?? ResolveEventDetail(
                result.Events.LastOrDefault(evt =>
                    !string.IsNullOrWhiteSpace(evt.Message) ||
                    !string.IsNullOrWhiteSpace(evt.PayloadJson)));

        return string.IsNullOrWhiteSpace(detail)
            ? $"{prefix} (exit code {result.ExitCode})."
            : $"{prefix}: {detail}";
    }

    private static string? ResolveEventDetail(WorkerEvent? workerEvent)
    {
        if (workerEvent is null)
        {
            return null;
        }

        var message = workerEvent.Message?.Trim();
        var payloadDetail = TryExtractPayloadDetail(workerEvent.PayloadJson);
        if (string.IsNullOrWhiteSpace(message))
        {
            return payloadDetail;
        }

        if (string.Equals(message, "Worker command failed", StringComparison.OrdinalIgnoreCase))
        {
            return payloadDetail ?? message;
        }

        if (string.IsNullOrWhiteSpace(payloadDetail) ||
            message.Contains(payloadDetail, StringComparison.OrdinalIgnoreCase))
        {
            return message;
        }

        return $"{message}: {payloadDetail}";
    }

    private static string? TryExtractPayloadDetail(string? payloadJson)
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
