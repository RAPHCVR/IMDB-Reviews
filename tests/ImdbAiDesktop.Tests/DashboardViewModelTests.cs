using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Tests.TestSupport;
using ImdbAiDesktop.ViewModels;

namespace ImdbAiDesktop.Tests;

public sealed class DashboardViewModelTests
{
    [Fact]
    public async Task LoadAsync_does_not_surface_failed_last_job_message_as_startup_status()
    {
        using var culture = new CultureScope("en-US");
        var failedJob = new SyncJobRecord(
            Id: 38,
            Command: "sync-reviews",
            ArgumentsJson: "[]",
            Status: SyncJobStatus.Failed,
            StartedAt: DateTimeOffset.UtcNow.AddMinutes(-3),
            CompletedAt: DateTimeOffset.UtcNow.AddMinutes(-2),
            Message: "Worker command failed",
            LogText: null,
            ErrorText: "IMDb request failed: 400 Client Error",
            ProcessedCount: 0,
            ExitCode: 1);
        var repository = new FakeLibraryRepository
        {
            DashboardSummary = new DashboardSummary(
                TitleCount: 5,
                ReviewCount: 458,
                ChartCount: 0,
                ListCount: 0,
                LastSyncJob: failedJob,
                RecentJobs: new[] { failedJob }),
        };
        var viewModel = new DashboardViewModel(repository, new NoOpSyncJobService());

        await viewModel.LoadAsync();

        Assert.Null(viewModel.ErrorMessage);
        Assert.Null(viewModel.StatusMessage);
    }

    [Fact]
    public async Task LoadAsync_keeps_last_success_message_available()
    {
        using var culture = new CultureScope("en-US");
        var successfulJob = new SyncJobRecord(
            Id: 35,
            Command: "sync-reviews",
            ArgumentsJson: "[]",
            Status: SyncJobStatus.Succeeded,
            StartedAt: DateTimeOffset.UtcNow.AddMinutes(-5),
            CompletedAt: DateTimeOffset.UtcNow.AddMinutes(-4),
            Message: "IMDb reviews synced",
            LogText: null,
            ErrorText: null,
            ProcessedCount: 150,
            ExitCode: 0);
        var repository = new FakeLibraryRepository
        {
            DashboardSummary = new DashboardSummary(
                TitleCount: 5,
                ReviewCount: 458,
                ChartCount: 0,
                ListCount: 0,
                LastSyncJob: successfulJob,
                RecentJobs: new[] { successfulJob }),
        };
        var viewModel = new DashboardViewModel(repository, new NoOpSyncJobService());

        await viewModel.LoadAsync();

        Assert.Equal("IMDb reviews synced", viewModel.StatusMessage);
    }

    private sealed class NoOpSyncJobService : ISyncJobService
    {
        public bool IsBusy => false;

        public Task<SyncJobRecord> SyncChartAsync(string chart, int limit, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SyncJobRecord> SyncListAsync(string listId, int? limit = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SyncJobRecord> SyncTitleAsync(string titleId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SyncJobRecord> SyncReviewsAsync(string titleId, ReviewSyncOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SyncJobRecord> RetryAsync(long jobId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task CancelAsync(long jobId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
