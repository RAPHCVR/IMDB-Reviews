using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Tests;

public sealed class WorkerCommandFailuresTests
{
    [Fact]
    public void BuildMessage_extracts_payload_error_when_worker_message_is_generic()
    {
        var result = new WorkerCommandResult(
            ExitCode: 1,
            Events:
            [
                new WorkerEvent(
                    EventType: "failed",
                    Timestamp: DateTimeOffset.UtcNow,
                    Message: "Worker command failed",
                    PayloadJson: """{"error":"IMDb request failed: 400 Client Error for url: https://caching.graphql.imdb.com/"}"""),
            ]);

        var message = WorkerCommandFailures.BuildMessage(result, "Syncing reviews");

        Assert.Equal(
            "Syncing reviews: IMDb request failed: 400 Client Error for url: https://caching.graphql.imdb.com/",
            message);
    }
}
