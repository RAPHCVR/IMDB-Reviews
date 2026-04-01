using System.Collections.ObjectModel;
using ImdbAiDesktop.Core.Localization;

namespace ImdbAiDesktop.Core.Models;

public enum SearchMode
{
    Discover,
    Library,
}

public enum ReviewSortOption
{
    HelpfulnessDescending,
    SubmissionDateDescending,
    AuthorRatingDescending,
    AuthorRatingAscending,
}

public enum AskResponseProfile
{
    Fast,
    Balanced,
    Deep,
}

public enum AppUiLanguage
{
    Auto,
    English,
    French,
}

public enum SyncJobStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
    Cancelled,
}

public sealed record AppSettings(
    string DatabasePath,
    string WorkerPythonCommand,
    string WorkerModuleDirectory,
    string Locale,
    string Country,
    AppUiLanguage UiLanguage,
    int RequestTimeoutSeconds,
    int RequestDelayMilliseconds,
    int MaxConcurrentRequests,
    string? PreferredOpenAiModel,
    string? PreferredGeminiModel);

public sealed record WorkerCommandRequest(
    string Command,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory = null,
    AppSettings? SettingsOverride = null);

public sealed record WorkerEvent(
    string EventType,
    DateTimeOffset Timestamp,
    string? Message = null,
    string? Code = null,
    string? PayloadJson = null);

public sealed record WorkerCommandResult(
    int ExitCode,
    IReadOnlyList<WorkerEvent> Events);

public sealed record DiscoverResult(
    string Id,
    string Name,
    string ResultType,
    int? Year,
    string? Description,
    int Rank,
    string? ImageUrl,
    bool IsInLibrary,
    double? Rating = null,
    int? VoteCount = null,
    int ReviewCount = 0,
    int? ImdbReviewCount = null,
    IReadOnlyList<string>? Charts = null,
    IReadOnlyList<string>? Genres = null,
    int? ImportableReviewCount = null);

public sealed record AdvancedSearchOptions(
    string? Query = null,
    string? Genre = null,
    int? MinYear = null,
    int? MaxYear = null,
    double? MinRating = null,
    double? MaxRating = null,
    string? Chart = null,
    string? TitleType = null,
    int Limit = 25);

public sealed record ReviewSyncOptions(
    int MaxPages = 2,
    string SortBy = "HELPFULNESS_SCORE",
    string SortOrder = "DESC",
    bool Resume = false,
    bool MergeExisting = false);

public sealed record LibrarySearchQuery(
    string? Query = null,
    string? TitleType = null,
    string? Genre = null,
    int? MinYear = null,
    int? MaxYear = null,
    double? MinRating = null,
    double? MaxRating = null,
    string? Chart = null,
    string? ReviewKeyword = null,
    int Limit = 50,
    int Offset = 0);

public sealed record TitleSummary(
    string Id,
    string Title,
    string? OriginalTitle,
    string? TitleType,
    int? Year,
    double? Rating,
    int? VoteCount,
    int ReviewCount,
    int? ImdbReviewCount,
    IReadOnlyList<string> Genres,
    string? Plot,
    string? ImageUrl,
    IReadOnlyList<string> Charts,
    DateTimeOffset? DetailsLastSyncedAt,
    DateTimeOffset? ReviewsLastSyncedAt,
    int? ImportableReviewCount = null);

public sealed record ReviewSummary(
    string Id,
    string TitleId,
    string? AuthorNickname,
    double? AuthorRating,
    int? HelpfulUpVotes,
    int? HelpfulDownVotes,
    DateOnly? SubmissionDate,
    string? Summary,
    string ReviewText);

public sealed record ListMembership(
    string ListId,
    string? Name,
    int? AbsolutePosition);

public sealed record TitleDetails(
    TitleSummary Summary,
    string? ReleaseDate,
    int? RuntimeMinutes,
    string? Certificate,
    string? ProductionStage,
    string? LatestTrailerId,
    IReadOnlyList<string> Languages,
    IReadOnlyList<string> Countries,
    IReadOnlyList<ListMembership> Lists,
    IReadOnlyList<ReviewSummary> Reviews,
    string? RawJson);

public sealed record LibrarySearchResult(
    IReadOnlyList<TitleSummary> Items,
    int TotalCount);

public sealed record SyncJobRecord(
    long Id,
    string Command,
    string ArgumentsJson,
    SyncJobStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? Message,
    string? LogText,
    string? ErrorText,
    int ProcessedCount,
    int? ExitCode)
{
    public string StatusText => Status switch
    {
        SyncJobStatus.Pending => AppText.Get("Jobs.StatusPending"),
        SyncJobStatus.Running => AppText.Get("Jobs.StatusRunning"),
        SyncJobStatus.Succeeded => AppText.Get("Jobs.StatusSucceeded"),
        SyncJobStatus.Failed => AppText.Get("Jobs.StatusFailed"),
        SyncJobStatus.Cancelled => AppText.Get("Jobs.StatusCancelled"),
        _ => Status.ToString(),
    };

    public string ProcessedCountText => AppText.Format("Jobs.ProcessedCountFormat", ProcessedCount);
}

public sealed record DashboardSummary(
    int TitleCount,
    int ReviewCount,
    int ChartCount,
    int ListCount,
    SyncJobRecord? LastSyncJob,
    IReadOnlyList<SyncJobRecord> RecentJobs);

public sealed record DeleteLocalTitleResult(
    bool HadLocalData,
    int DeletedReviewCount,
    int DeletedChartCount,
    int DeletedListMembershipCount);

public sealed record StorageSnapshot(
    string DatabasePath,
    bool DatabaseExists,
    long DatabaseSizeBytes,
    long WalSizeBytes,
    long ReclaimableBytes,
    int TitleCount,
    int ReviewCount,
    int ChartCount,
    int ListCount,
    string JournalMode);

public sealed record RetrievalContextBlock(
    string SourceType,
    string SourceId,
    string TitleId,
    string Label,
    string Content,
    double Score);

public sealed record RetrievalContextResult(
    IReadOnlyList<RetrievalContextBlock> Blocks,
    bool NeedsFocusedEvidence,
    int DirectFocusedMatchCount,
    int ImportedReviewCount,
    int? ImdbReviewCount,
    int? ImportableReviewCount = null);

public enum LlmConversationRole
{
    User,
    Assistant,
}

public sealed record LlmConversationTurn(
    LlmConversationRole Role,
    string Content,
    IReadOnlyList<string>? Citations = null,
    string? Provider = null);

public sealed record LlmRequest(
    string Question,
    string? TitleId,
    IReadOnlyList<RetrievalContextBlock> ContextBlocks,
    AskResponseProfile AskProfile = AskResponseProfile.Balanced,
    IReadOnlyList<LlmConversationTurn>? ConversationHistory = null,
    string? PreviousProviderResponseId = null);

public sealed record LlmResponse(
    string Provider,
    string Answer,
    IReadOnlyList<string> Citations,
    string? ProviderResponseId = null);
