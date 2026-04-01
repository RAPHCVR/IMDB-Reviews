using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Infrastructure;
using ImdbAiDesktop.Tests.TestSupport;

namespace ImdbAiDesktop.Tests;

public sealed class SyncJobServiceTests
{
    [Fact]
    public async Task SyncChartAsync_records_progress_logs_and_success_state()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();

        var events = new[]
        {
            new WorkerEvent("started", DateTimeOffset.UtcNow, "Starting chart sync"),
            new WorkerEvent("progress", DateTimeOffset.UtcNow, "Fetched page", PayloadJson: """{"count":3}"""),
            new WorkerEvent("completed", DateTimeOffset.UtcNow, "Chart synced", PayloadJson: """{"title_count":3}"""),
        };
        var workerHost = new FakeWorkerProcessHost(new WorkerCommandResult(0, events));
        var service = new SyncJobService(repository, workerHost);

        var job = await service.SyncChartAsync("top", 3);
        var storedJob = await repository.GetJobAsync(job.Id);

        Assert.NotNull(storedJob);
        Assert.Equal(SyncJobStatus.Succeeded, storedJob!.Status);
        Assert.Equal(3, storedJob.ProcessedCount);
        Assert.Equal(0, storedJob.ExitCode);
        Assert.Contains("progress: Fetched page", storedJob.LogText);
        Assert.Contains("completed: Chart synced", storedJob.LogText);

        var request = Assert.Single(workerHost.Requests);
        Assert.Equal("sync-chart", request.Command);
        Assert.Equal(new[] { "--chart", "top", "--limit", "3" }, request.Arguments);
    }

    [Fact]
    public async Task SyncReviewsAsync_forwards_richer_review_sync_options_to_worker()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();

        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                0,
                new[]
                {
                    new WorkerEvent("started", DateTimeOffset.UtcNow, "Starting review sync"),
                    new WorkerEvent("completed", DateTimeOffset.UtcNow, "Reviews synced", PayloadJson: """{"imported_review_count":7}"""),
                }));
        var service = new SyncJobService(repository, workerHost);

        var job = await service.SyncReviewsAsync(
            "tt0133093",
            new ReviewSyncOptions(
                MaxPages: 5,
                SortBy: "SUBMISSION_DATE",
                SortOrder: "ASC",
                Resume: true,
                MergeExisting: true));
        var storedJob = await repository.GetJobAsync(job.Id);

        Assert.NotNull(storedJob);
        Assert.Equal(SyncJobStatus.Succeeded, storedJob!.Status);
        Assert.Equal(7, storedJob.ProcessedCount);
        Assert.Equal("Reviews synced", storedJob.Message);
        Assert.Contains("completed: Reviews synced", storedJob.LogText);

        var request = Assert.Single(workerHost.Requests);
        Assert.Equal("sync-reviews", request.Command);
        Assert.Equal(
            new[]
            {
                "--title-id", "tt0133093",
                "--max-pages", "5",
                "--sort-by", "SUBMISSION_DATE",
                "--sort-order", "ASC",
                "--resume",
                "--merge",
            },
            request.Arguments);
    }

    [Fact]
    public async Task RetryAsync_reuses_original_job_command_and_arguments()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();

        var originalJobId = await repository.CreateJobAsync("sync-title", """["--title-id","tt0133093"]""", "Original job");
        await repository.UpdateJobAsync(originalJobId, SyncJobStatus.Failed, message: "Failed", errorText: "boom", exitCode: 1);

        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                0,
                new[]
                {
                    new WorkerEvent("completed", DateTimeOffset.UtcNow, "Retry succeeded", PayloadJson: """{"title_count":1}"""),
                }));
        var service = new SyncJobService(repository, workerHost);

        var retriedJob = await service.RetryAsync(originalJobId);

        Assert.Equal(SyncJobStatus.Succeeded, retriedJob.Status);
        var request = Assert.Single(workerHost.Requests);
        Assert.Equal("sync-title", request.Command);
        Assert.Equal(new[] { "--title-id", "tt0133093" }, request.Arguments);
    }

    [Fact]
    public async Task SyncReviewsAsync_persists_failure_detail_from_worker_payload()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();

        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                1,
                new[]
                {
                    new WorkerEvent("started", DateTimeOffset.UtcNow, "Starting review sync"),
                    new WorkerEvent(
                        "failed",
                        DateTimeOffset.UtcNow,
                        "Worker command failed",
                        PayloadJson: """{"error":"IMDb request failed: 400 Client Error for url: https://caching.graphql.imdb.com/"}"""),
                }));
        var service = new SyncJobService(repository, workerHost);

        var job = await service.SyncReviewsAsync("tt0133093");

        Assert.Equal(SyncJobStatus.Failed, job.Status);
        Assert.Equal("IMDb request failed: 400 Client Error for url: https://caching.graphql.imdb.com/", job.Message);
        Assert.Equal("IMDb request failed: 400 Client Error for url: https://caching.graphql.imdb.com/", job.ErrorText);
        Assert.Equal(1, job.ExitCode);
    }

    [Fact]
    public async Task CancelAsync_throws_for_completed_job_and_preserves_terminal_state()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();

        var originalJobId = await repository.CreateJobAsync("sync-chart", """["--chart","top","--limit","3"]""", "Completed job");
        await repository.UpdateJobAsync(originalJobId, SyncJobStatus.Succeeded, message: "Done", processedCount: 3, exitCode: 0);

        var service = new SyncJobService(repository, new FakeWorkerProcessHost());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CancelAsync(originalJobId));

        var stored = await repository.GetJobAsync(originalJobId);
        Assert.NotNull(stored);
        Assert.Equal(SyncJobStatus.Succeeded, stored!.Status);
        Assert.Equal("Done", stored.Message);
        Assert.Equal(3, stored.ProcessedCount);
    }

    [Fact]
    public async Task CancelAsync_cancels_running_job_without_rewriting_history_of_other_jobs()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();

        var workerHost = new BlockingWorkerProcessHost();
        var service = new SyncJobService(repository, workerHost);

        var runningTask = service.SyncChartAsync("top", 5);
        await workerHost.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var runningJob = await WaitForJobAsync(repository, SyncJobStatus.Running);
        Assert.NotNull(runningJob);

        await service.CancelAsync(runningJob!.Id);
        var finishedJob = await runningTask;

        Assert.Equal(SyncJobStatus.Cancelled, finishedJob.Status);
        var stored = await repository.GetJobAsync(runningJob.Id);
        Assert.NotNull(stored);
        Assert.Equal(SyncJobStatus.Cancelled, stored!.Status);
        Assert.Contains("Cancellation requested", stored.LogText ?? string.Empty);
    }

    private static async Task<SyncJobRecord?> WaitForJobAsync(
        SqliteLibraryRepository repository,
        SyncJobStatus expectedStatus)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var job = (await repository.GetJobsAsync()).FirstOrDefault(record => record.Status == expectedStatus);
            if (job is not null)
            {
                return job;
            }

            await Task.Delay(100);
        }

        return null;
    }
}
