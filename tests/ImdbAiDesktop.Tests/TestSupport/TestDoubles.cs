using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Tests.TestSupport;

internal sealed class FakeWorkerProcessHost : IWorkerProcessHost
{
    private readonly Queue<WorkerCommandResult> responses;

    public FakeWorkerProcessHost(params WorkerCommandResult[] responses)
    {
        this.responses = new Queue<WorkerCommandResult>(responses);
    }

    public List<WorkerCommandRequest> Requests { get; } = [];

    public async Task<WorkerCommandResult> RunAsync(
        WorkerCommandRequest request,
        Func<WorkerEvent, Task>? onEvent = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        var result = responses.Count > 0
            ? responses.Dequeue()
            : new WorkerCommandResult(0, Array.Empty<WorkerEvent>());

        if (onEvent is not null)
        {
            foreach (var workerEvent in result.Events)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await onEvent(workerEvent);
            }
        }

        return result;
    }
}

internal sealed class BlockingWorkerProcessHost : IWorkerProcessHost
{
    public TaskCompletionSource<bool> Started { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<WorkerCommandRequest> Requests { get; } = [];

    public async Task<WorkerCommandResult> RunAsync(
        WorkerCommandRequest request,
        Func<WorkerEvent, Task>? onEvent = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        Started.TrySetResult(true);

        if (onEvent is not null)
        {
            await onEvent(new WorkerEvent("started", DateTimeOffset.UtcNow, "Blocking worker host started"));
        }

        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return new WorkerCommandResult(0, Array.Empty<WorkerEvent>());
    }
}

internal sealed class FakeLibraryRepository : ILibraryRepository
{
    private static readonly StorageSnapshot EmptyStorageSnapshot =
        new("library.db", false, 0, 0, 0, 0, 0, 0, 0, "missing");

    public IReadOnlySet<string> ExistingIds { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, TitleSummary> TitleSummaries { get; init; } =
        new Dictionary<string, TitleSummary>(StringComparer.OrdinalIgnoreCase);

    public DashboardSummary DashboardSummary { get; init; } =
        new(0, 0, 0, 0, null, Array.Empty<SyncJobRecord>());

    public LibrarySearchResult LibrarySearchResult { get; init; } =
        new(Array.Empty<TitleSummary>(), 0);

    public TitleDetails? TitleDetails { get; init; }

    public IReadOnlyList<SyncJobRecord> Jobs { get; init; } = Array.Empty<SyncJobRecord>();

    public DeleteLocalTitleResult DeleteLocalTitleResult { get; set; } = new(false, 0, 0, 0);

    public StorageSnapshot StorageSnapshot { get; set; } = EmptyStorageSnapshot;

    public StorageSnapshot? CompactedStorageSnapshot { get; set; }

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<DashboardSummary> GetDashboardSummaryAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(DashboardSummary);

    public Task<LibrarySearchResult> SearchLibraryAsync(LibrarySearchQuery query, CancellationToken cancellationToken = default)
        => Task.FromResult(LibrarySearchResult);

    public Task<TitleDetails?> GetTitleDetailsAsync(
        string titleId,
        ReviewSortOption reviewSort = ReviewSortOption.HelpfulnessDescending,
        string? reviewKeyword = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(TitleDetails);

    public Task<IReadOnlyDictionary<string, TitleSummary>> GetTitleSummariesAsync(
        IEnumerable<string> titleIds,
        CancellationToken cancellationToken = default)
    {
        var requestedIds = titleIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (requestedIds.Count == 0)
        {
            return Task.FromResult<IReadOnlyDictionary<string, TitleSummary>>(
                new Dictionary<string, TitleSummary>(StringComparer.OrdinalIgnoreCase));
        }

        if (TitleSummaries.Count > 0)
        {
            return Task.FromResult<IReadOnlyDictionary<string, TitleSummary>>(
                TitleSummaries
                    .Where(pair => requestedIds.Contains(pair.Key))
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase));
        }

        var fallback = LibrarySearchResult.Items
            .Where(item => requestedIds.Contains(item.Id))
            .ToDictionary(item => item.Id, item => item, StringComparer.OrdinalIgnoreCase);

        if (TitleDetails is not null && requestedIds.Contains(TitleDetails.Summary.Id))
        {
            fallback[TitleDetails.Summary.Id] = TitleDetails.Summary;
        }

        return Task.FromResult<IReadOnlyDictionary<string, TitleSummary>>(fallback);
    }

    public Task<IReadOnlyList<SyncJobRecord>> GetRecentJobsAsync(int limit, CancellationToken cancellationToken = default)
        => Task.FromResult(Jobs);

    public Task<IReadOnlyList<SyncJobRecord>> GetJobsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Jobs);

    public Task<SyncJobRecord?> GetJobAsync(long jobId, CancellationToken cancellationToken = default)
        => Task.FromResult(Jobs.FirstOrDefault(job => job.Id == jobId));

    public Task<long> CreateJobAsync(string command, string argumentsJson, string? message = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task UpdateJobAsync(
        long jobId,
        SyncJobStatus status,
        string? message = null,
        string? errorText = null,
        int? processedCount = null,
        int? exitCode = null,
        bool appendLog = false,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task AppendJobLogAsync(long jobId, string logLine, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<IReadOnlySet<string>> GetExistingTitleIdsAsync(IEnumerable<string> titleIds, CancellationToken cancellationToken = default)
        => Task.FromResult(ExistingIds);

    public Task<DeleteLocalTitleResult> DeleteTitleLocalDataAsync(string titleId, CancellationToken cancellationToken = default)
        => Task.FromResult(DeleteLocalTitleResult);

    public Task<StorageSnapshot> GetStorageSnapshotAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(StorageSnapshot);

    public Task<StorageSnapshot> CompactDatabaseAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CompactedStorageSnapshot ?? StorageSnapshot);
}

internal sealed class FakeSearchService : ISearchService
{
    public IReadOnlyList<DiscoverResult> DiscoverResults { get; init; } = Array.Empty<DiscoverResult>();

    public IReadOnlyList<DiscoverResult> AdvancedResults { get; init; } = Array.Empty<DiscoverResult>();

    public LibrarySearchResult LibraryResults { get; init; } = new(Array.Empty<TitleSummary>(), 0);

    public string? LastDiscoverQuery { get; private set; }

    public int LastDiscoverLimit { get; private set; }

    public AdvancedSearchOptions? LastAdvancedOptions { get; private set; }

    public LibrarySearchQuery? LastLibraryQuery { get; private set; }

    public Task<IReadOnlyList<DiscoverResult>> DiscoverAsync(string query, int limit, CancellationToken cancellationToken = default)
    {
        LastDiscoverQuery = query;
        LastDiscoverLimit = limit;
        return Task.FromResult(DiscoverResults);
    }

    public Task<IReadOnlyList<DiscoverResult>> AdvancedSearchAsync(AdvancedSearchOptions options, CancellationToken cancellationToken = default)
    {
        LastAdvancedOptions = options;
        return Task.FromResult(AdvancedResults);
    }

    public Task<LibrarySearchResult> SearchLibraryAsync(LibrarySearchQuery query, CancellationToken cancellationToken = default)
    {
        LastLibraryQuery = query;
        return Task.FromResult(LibraryResults);
    }
}

internal sealed class FakeTitleDetailsService : ITitleDetailsService
{
    public List<string> RefreshedTitleIds { get; } = [];

    public List<(string TitleId, ReviewSyncOptions Options)> RefreshedReviews { get; } = [];

    public List<(string TitleId, ReviewSortOption ReviewSort, string? ReviewKeyword)> LoadRequests { get; } = [];

    public List<string> DeletedTitleIds { get; } = [];

    public TitleDetails? Details { get; set; }

    public DeleteLocalTitleResult DeleteLocalResult { get; set; } = new(false, 0, 0, 0);

    public Func<string, ReviewSyncOptions, CancellationToken, Task>? RefreshReviewsCallback { get; set; }

    public Task<TitleDetails?> GetAsync(
        string titleId,
        ReviewSortOption reviewSort = ReviewSortOption.HelpfulnessDescending,
        string? reviewKeyword = null,
        CancellationToken cancellationToken = default)
    {
        LoadRequests.Add((titleId, reviewSort, reviewKeyword));
        return Task.FromResult(Details);
    }

    public Task<SyncJobRecord> RefreshTitleAsync(string titleId, CancellationToken cancellationToken = default)
    {
        RefreshedTitleIds.Add(titleId);
        return Task.FromResult(
            new SyncJobRecord(
                1,
                "sync-title",
                "[]",
                SyncJobStatus.Succeeded,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                "Title refreshed",
                null,
                null,
                1,
                0));
    }

    public Task<SyncJobRecord> RefreshReviewsAsync(
        string titleId,
        ReviewSyncOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var syncOptions = options ?? new ReviewSyncOptions();
        RefreshedReviews.Add((titleId, syncOptions));
        if (RefreshReviewsCallback is not null)
        {
            return RefreshReviewsCoreAsync(titleId, syncOptions, cancellationToken);
        }

        return Task.FromResult(
            new SyncJobRecord(
                2,
                "sync-reviews",
                "[]",
                SyncJobStatus.Succeeded,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                "Reviews refreshed",
                null,
                null,
                syncOptions.MaxPages,
                0));

        async Task<SyncJobRecord> RefreshReviewsCoreAsync(string currentTitleId, ReviewSyncOptions currentOptions, CancellationToken token)
        {
            await RefreshReviewsCallback!(currentTitleId, currentOptions, token);
            return new SyncJobRecord(
                2,
                "sync-reviews",
                "[]",
                SyncJobStatus.Succeeded,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                "Reviews refreshed",
                null,
                null,
                currentOptions.MaxPages,
                0);
        }
    }

    public Task<DeleteLocalTitleResult> DeleteLocalDataAsync(string titleId, CancellationToken cancellationToken = default)
    {
        DeletedTitleIds.Add(titleId);
        if (DeleteLocalResult.HadLocalData &&
            Details is not null &&
            string.Equals(Details.Summary.Id, titleId, StringComparison.OrdinalIgnoreCase))
        {
            Details = null;
        }

        return Task.FromResult(DeleteLocalResult);
    }
}

internal sealed class FakeRetrievalService : IRetrievalService
{
    public IReadOnlyList<RetrievalContextBlock> ContextBlocks { get; init; } = Array.Empty<RetrievalContextBlock>();

    public RetrievalContextResult? ContextResult { get; init; }

    public IReadOnlyList<RetrievalContextResult> ResponseSequence { get; init; } = Array.Empty<RetrievalContextResult>();

    public List<(string TitleId, string Query, int Limit)> Requests { get; } = [];

    public Task<RetrievalContextResult> GetContextBlocksAsync(
        string titleId,
        string query,
        int limit = 6,
        CancellationToken cancellationToken = default)
    {
        var responseIndex = Requests.Count;
        Requests.Add((titleId, query, limit));

        if (ResponseSequence.Count > 0)
        {
            var safeIndex = Math.Min(responseIndex, ResponseSequence.Count - 1);
            return Task.FromResult(ResponseSequence[safeIndex]);
        }

        return Task.FromResult(
            ContextResult ??
            new RetrievalContextResult(
                Blocks: ContextBlocks,
                NeedsFocusedEvidence: ContextBlocks.Any(block => block.SourceType == "query-focus"),
                DirectFocusedMatchCount: ContextBlocks.Count(block => block.SourceType == "review-focus"),
                ImportedReviewCount: 0,
                ImdbReviewCount: null));
    }
}

internal sealed class FakeLlmProvider : ILLMProvider
{
    public LlmResponse Response { get; init; } =
        new("fake-llm", "Synthetic answer", Array.Empty<string>(), null);

    public IReadOnlyList<LlmResponse> ResponseSequence { get; init; } = Array.Empty<LlmResponse>();

    public List<LlmRequest> Requests { get; } = [];

    public Task<LlmResponse> AskAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        if (ResponseSequence.Count > 0)
        {
            var safeIndex = Math.Min(Requests.Count - 1, ResponseSequence.Count - 1);
            return Task.FromResult(ResponseSequence[safeIndex]);
        }

        return Task.FromResult(Response);
    }
}

internal sealed class FakeSettingsService : ISettingsService
{
    public AppSettings Settings { get; set; } =
        new(
            DatabasePath: "library.db",
            WorkerPythonCommand: "python",
            WorkerModuleDirectory: ".",
            Locale: "en-US",
            Country: "US",
            UiLanguage: AppLocalization.DefaultUiLanguage,
            RequestTimeoutSeconds: 30,
            RequestDelayMilliseconds: 200,
            MaxConcurrentRequests: 1,
            PreferredOpenAiModel: OpenAiModels.DefaultPreferredModel,
            PreferredGeminiModel: null);

    public Dictionary<string, string?> Secrets { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<AppSettings> GetAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Settings);

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Settings = settings;
        return Task.CompletedTask;
    }

    public Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
        => Task.FromResult(Secrets.TryGetValue(secretName, out var value) ? value : null);

    public Task SaveSecretAsync(string secretName, string? value, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Secrets.Remove(secretName);
        }
        else
        {
            Secrets[secretName] = value;
        }

        return Task.CompletedTask;
    }
}
