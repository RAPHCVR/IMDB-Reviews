using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Infrastructure;

public sealed class TitleDetailsService(
    ILibraryRepository libraryRepository,
    ISyncJobService syncJobService) : ITitleDetailsService
{
    public Task<TitleDetails?> GetAsync(
        string titleId,
        ReviewSortOption reviewSort = ReviewSortOption.HelpfulnessDescending,
        string? reviewKeyword = null,
        CancellationToken cancellationToken = default)
    {
        return libraryRepository.GetTitleDetailsAsync(titleId, reviewSort, reviewKeyword, cancellationToken);
    }

    public Task<SyncJobRecord> RefreshTitleAsync(
        string titleId,
        CancellationToken cancellationToken = default)
    {
        return syncJobService.SyncTitleAsync(titleId, cancellationToken);
    }

    public Task<SyncJobRecord> RefreshReviewsAsync(
        string titleId,
        ReviewSyncOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return syncJobService.SyncReviewsAsync(titleId, options, cancellationToken);
    }

    public Task<DeleteLocalTitleResult> DeleteLocalDataAsync(
        string titleId,
        CancellationToken cancellationToken = default)
    {
        return libraryRepository.DeleteTitleLocalDataAsync(titleId, cancellationToken);
    }
}
