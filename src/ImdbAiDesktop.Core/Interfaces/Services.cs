using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Core.Interfaces;

public interface IWorkerProcessHost
{
    Task<WorkerCommandResult> RunAsync(
        WorkerCommandRequest request,
        Func<WorkerEvent, Task>? onEvent = null,
        CancellationToken cancellationToken = default);
}

public interface ILibraryRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<DashboardSummary> GetDashboardSummaryAsync(CancellationToken cancellationToken = default);

    Task<LibrarySearchResult> SearchLibraryAsync(
        LibrarySearchQuery query,
        CancellationToken cancellationToken = default);

    Task<TitleDetails?> GetTitleDetailsAsync(
        string titleId,
        ReviewSortOption reviewSort = ReviewSortOption.HelpfulnessDescending,
        string? reviewKeyword = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, TitleSummary>> GetTitleSummariesAsync(
        IEnumerable<string> titleIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SyncJobRecord>> GetRecentJobsAsync(
        int limit,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SyncJobRecord>> GetJobsAsync(CancellationToken cancellationToken = default);

    Task<SyncJobRecord?> GetJobAsync(long jobId, CancellationToken cancellationToken = default);

    Task<long> CreateJobAsync(
        string command,
        string argumentsJson,
        string? message = null,
        CancellationToken cancellationToken = default);

    Task UpdateJobAsync(
        long jobId,
        SyncJobStatus status,
        string? message = null,
        string? errorText = null,
        int? processedCount = null,
        int? exitCode = null,
        bool appendLog = false,
        CancellationToken cancellationToken = default);

    Task AppendJobLogAsync(
        long jobId,
        string logLine,
        CancellationToken cancellationToken = default);

    Task<IReadOnlySet<string>> GetExistingTitleIdsAsync(
        IEnumerable<string> titleIds,
        CancellationToken cancellationToken = default);

    Task<DeleteLocalTitleResult> DeleteTitleLocalDataAsync(
        string titleId,
        CancellationToken cancellationToken = default);

    Task<StorageSnapshot> GetStorageSnapshotAsync(CancellationToken cancellationToken = default);

    Task<StorageSnapshot> CompactDatabaseAsync(CancellationToken cancellationToken = default);
}

public interface ISearchService
{
    Task<IReadOnlyList<DiscoverResult>> DiscoverAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiscoverResult>> AdvancedSearchAsync(
        AdvancedSearchOptions options,
        CancellationToken cancellationToken = default);

    Task<LibrarySearchResult> SearchLibraryAsync(
        LibrarySearchQuery query,
        CancellationToken cancellationToken = default);
}

public interface ITitleDetailsService
{
    Task<TitleDetails?> GetAsync(
        string titleId,
        ReviewSortOption reviewSort = ReviewSortOption.HelpfulnessDescending,
        string? reviewKeyword = null,
        CancellationToken cancellationToken = default);

    Task<SyncJobRecord> RefreshTitleAsync(
        string titleId,
        CancellationToken cancellationToken = default);

    Task<SyncJobRecord> RefreshReviewsAsync(
        string titleId,
        ReviewSyncOptions? options = null,
        CancellationToken cancellationToken = default);

    Task<DeleteLocalTitleResult> DeleteLocalDataAsync(
        string titleId,
        CancellationToken cancellationToken = default);
}

public interface ISyncJobService
{
    bool IsBusy { get; }

    Task<SyncJobRecord> SyncChartAsync(
        string chart,
        int limit,
        CancellationToken cancellationToken = default);

    Task<SyncJobRecord> SyncListAsync(
        string listId,
        int? limit = null,
        CancellationToken cancellationToken = default);

    Task<SyncJobRecord> SyncTitleAsync(
        string titleId,
        CancellationToken cancellationToken = default);

    Task<SyncJobRecord> SyncReviewsAsync(
        string titleId,
        ReviewSyncOptions? options = null,
        CancellationToken cancellationToken = default);

    Task<SyncJobRecord> RetryAsync(long jobId, CancellationToken cancellationToken = default);

    Task CancelAsync(long jobId, CancellationToken cancellationToken = default);
}

public interface ISettingsService
{
    Task<AppSettings> GetAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);

    Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken = default);

    Task SaveSecretAsync(
        string secretName,
        string? value,
        CancellationToken cancellationToken = default);
}

public interface ILLMProvider
{
    Task<LlmResponse> AskAsync(LlmRequest request, CancellationToken cancellationToken = default);
}

public interface IRetrievalService
{
    Task<RetrievalContextResult> GetContextBlocksAsync(
        string titleId,
        string query,
        int limit = 6,
        CancellationToken cancellationToken = default);
}
