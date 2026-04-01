using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using ImdbAiDesktop.Core.Localization;
using Microsoft.UI.Xaml;

namespace ImdbAiDesktop.ViewModels;

public partial class DashboardViewModel(
    ILibraryRepository libraryRepository,
    ISyncJobService syncJobService) : BaseViewModel
{
    public ObservableCollection<SyncJobRecord> RecentJobs { get; } = [];

    [ObservableProperty]
    public partial DashboardSummary? Summary { get; set; }

    [ObservableProperty]
    public partial string? ListIdInput { get; set; }

    public string TitleCountDisplay => Summary?.TitleCount.ToString(CultureInfo.InvariantCulture) ?? "0";
    public string ReviewCountDisplay => Summary?.ReviewCount.ToString(CultureInfo.InvariantCulture) ?? "0";
    public string ChartCountDisplay => Summary?.ChartCount.ToString(CultureInfo.InvariantCulture) ?? "0";
    public string ListCountDisplay => Summary?.ListCount.ToString(CultureInfo.InvariantCulture) ?? "0";
    public string LastSyncSummary =>
        Summary?.LastSyncJob is null
            ? AppText.Get("Dashboard.LastSyncNone")
            : AppText.Format(
                "Dashboard.LastSyncSummaryFormat",
                Summary.LastSyncJob.Command,
                Summary.LastSyncJob.StatusText,
                Summary.LastSyncJob.StartedAt.LocalDateTime);

    public async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            Title = AppText.Get("Dashboard.ViewModelTitle");
            Summary = await libraryRepository.GetDashboardSummaryAsync();
            RecentJobs.Clear();
            foreach (var job in Summary.RecentJobs)
            {
                RecentJobs.Add(job);
            }
            StatusMessage = BuildDashboardStatusMessage(Summary.LastSyncJob);
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSummaryChanged(DashboardSummary? value)
    {
        OnPropertyChanged(nameof(TitleCountDisplay));
        OnPropertyChanged(nameof(ReviewCountDisplay));
        OnPropertyChanged(nameof(ChartCountDisplay));
        OnPropertyChanged(nameof(ListCountDisplay));
        OnPropertyChanged(nameof(LastSyncSummary));
    }

    private static string? BuildDashboardStatusMessage(SyncJobRecord? lastSyncJob)
    {
        return lastSyncJob?.Status == SyncJobStatus.Succeeded
            ? lastSyncJob.Message
            : null;
    }

    public async Task SyncTopChartAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await syncJobService.SyncChartAsync("top", 25);
            await LoadAsync();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SyncPopularMoviesAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await syncJobService.SyncChartAsync("moviemeter", 25);
            await LoadAsync();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SyncListAsync()
    {
        if (string.IsNullOrWhiteSpace(ListIdInput))
        {
            ErrorMessage = AppText.Get("Dashboard.ListIdRequired");
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await syncJobService.SyncListAsync(ListIdInput.Trim());
            await LoadAsync();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

public partial class SearchResultItem : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string DisplayName => Name;
    public string ResultType { get; init; } = "Title";
    public int? Year { get; init; }
    public string? Description { get; init; }
    public int Rank { get; init; }
    public string? ImageUrl { get; init; }
    [ObservableProperty]
    public partial double? Rating { get; set; }

    [ObservableProperty]
    public partial int? VoteCount { get; set; }

    [ObservableProperty]
    public partial int ReviewCount { get; set; }

    [ObservableProperty]
    public partial int? ImdbReviewCount { get; set; }

    [ObservableProperty]
    public partial int? ImportableReviewCount { get; set; }

    public IReadOnlyList<string> Charts { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Genres { get; init; } = Array.Empty<string>();

    [ObservableProperty]
    public partial bool IsInLibrary { get; set; }

    public bool CanOpenLocalDetails => IsInLibrary;
    public bool CanDeleteLocalData => IsInLibrary;
    public Visibility ImportActionVisibility => IsInLibrary ? Visibility.Collapsed : Visibility.Visible;
    public Visibility LocalActionVisibility => IsInLibrary ? Visibility.Visible : Visibility.Collapsed;
    public string ResultTypeLabel => CatalogText.GetTitleTypeLabel(ResultType);

    public string Subtitle =>
        string.Join(" | ", new[]
        {
            Year?.ToString(CultureInfo.InvariantCulture),
            ResultTypeLabel,
            Rating is null ? null : $"{Rating:0.0}/10",
            VoteCount is null ? null : $"{FormatCompactNumber(VoteCount.Value)} {AppText.Get("Library.VotesShortSuffix")}",
            GetReviewSubtitleText(),
        }.Where(value => !string.IsNullOrWhiteSpace(value)));

    public string ChartLine => Charts.Count == 0 ? string.Empty : CatalogText.JoinChartLabels(Charts);
    public string GenresLine => Genres.Count == 0 ? string.Empty : CatalogText.JoinGenreLabels(Genres.Take(3));
    public string ImportStateText => IsInLibrary ? AppText.Get("Library.AvailableLocally") : AppText.Get("Library.NotImportedYet");
    public string RatingMetricText => Rating is null ? AppText.NotAvailable : $"{Rating:0.0}";
    public string VotesMetricText => VoteCount is null ? AppText.NotAvailable : FormatCompactNumber(VoteCount.Value);
    public string ReviewMetricLabelText =>
        IsInLibrary && ReviewCorpusState.HasKnownImdbReviewCount(ImdbReviewCount)
            ? AppText.Get("Library.ReviewCoverageLabel")
            : ReviewCorpusState.HasKnownImdbReviewCount(ImdbReviewCount)
                ? AppText.Get("Library.ImdbReviewsLabel")
                : AppText.Get("Library.LocalReviewsLabel");
    public string ReviewsMetricText
    {
        get
        {
            if (IsInLibrary && ReviewCorpusState.HasKnownImdbReviewCount(ImdbReviewCount))
            {
                if (ReviewCorpusState.HasNoImdbReviews(ImdbReviewCount))
                {
                    return "0";
                }

                if (ReviewCorpusState.IsAccessibleFeedExhausted(ReviewCount, ImdbReviewCount, ImportableReviewCount))
                {
                    return FormatCompactNumber(ReviewCorpusState.GetCompletionDisplayCount(ReviewCount, ImdbReviewCount, ImportableReviewCount));
                }

                return $"{FormatCompactNumber(ReviewCount)}/{FormatCompactNumber(ImdbReviewCount!.Value)}";
            }

            if (ReviewCorpusState.HasKnownImdbReviewCount(ImdbReviewCount) && ReviewCount == 0)
            {
                return FormatCompactNumber(ImdbReviewCount!.Value);
            }

            return ReviewCount > 0
                ? FormatCompactNumber(ReviewCount)
                : "0";
        }
    }
    public string ReviewMetricDetailText =>
        ReviewCorpusState.HasKnownImdbReviewCount(ImdbReviewCount)
            ? ReviewCorpusState.HasNoImdbReviews(ImdbReviewCount)
                ? AppText.Get("Library.ReviewMetricNoImdbReviewsDetail")
                : ReviewCorpusState.IsAccessibleFeedExhausted(ReviewCount, ImdbReviewCount, ImportableReviewCount)
                    ? AppText.Format("Library.ReviewMetricCoverageDetailAccessible", FormatCompactNumber(ReviewCount), FormatCompactNumber(ImdbReviewCount!.Value))
                    : ReviewCorpusState.IsComplete(ReviewCount, ImdbReviewCount, ImportableReviewCount)
                        ? AppText.Format(
                            "Library.ReviewMetricCoverageDetailComplete",
                            FormatCompactNumber(ReviewCorpusState.GetCompletionDisplayCount(ReviewCount, ImdbReviewCount, ImportableReviewCount)))
                        : ReviewCount > 0
                            ? AppText.Format("Library.ReviewMetricCoverageDetail", FormatCompactNumber(ReviewCount), FormatCompactNumber(ImdbReviewCount!.Value), ReviewCoveragePercentText)
                            : AppText.Format("Library.ReviewMetricImdbAvailableDetail", FormatCompactNumber(ImdbReviewCount!.Value))
            : ReviewCount > 0
                ? AppText.Format("Library.ReviewMetricLocalAvailableDetail", FormatCompactNumber(ReviewCount))
                : AppText.Get("Library.NoLocalReviewCorpus");
    public string ReviewCoveragePercentText
    {
        get
        {
            var effectiveTargetReviewCount = ReviewCorpusState.GetEffectiveTargetReviewCount(ImdbReviewCount, ImportableReviewCount);
            if (effectiveTargetReviewCount is > 0 && ReviewCount > 0)
            {
                return $"{(Math.Min(ReviewCount, effectiveTargetReviewCount.Value) / (double)effectiveTargetReviewCount.Value):0.0%}";
            }

            return "0%";
        }
    }
    public string AudienceSignalText =>
        VoteCount switch
        {
            >= 1_000_000 => AppText.Get("Library.AudienceMassive"),
            >= 100_000 => AppText.Get("Library.AudienceLarge"),
            >= 10_000 => AppText.Get("Library.AudienceDirectional"),
            > 0 => AppText.Get("Library.AudienceSmall"),
            _ => AppText.Get("Library.AudienceUnavailable"),
        };

    partial void OnIsInLibraryChanged(bool value)
    {
        OnPropertyChanged(nameof(CanOpenLocalDetails));
        OnPropertyChanged(nameof(CanDeleteLocalData));
        OnPropertyChanged(nameof(ImportActionVisibility));
        OnPropertyChanged(nameof(LocalActionVisibility));
        OnPropertyChanged(nameof(ImportStateText));
        OnReviewPresentationChanged();
    }

    partial void OnRatingChanged(double? value)
    {
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(RatingMetricText));
    }

    partial void OnVoteCountChanged(int? value)
    {
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(VotesMetricText));
        OnPropertyChanged(nameof(AudienceSignalText));
    }

    partial void OnReviewCountChanged(int value)
    {
        OnReviewPresentationChanged();
    }

    partial void OnImdbReviewCountChanged(int? value)
    {
        OnReviewPresentationChanged();
    }

    partial void OnImportableReviewCountChanged(int? value)
    {
        OnReviewPresentationChanged();
    }

    public void ApplyImportedSummary(TitleSummary summary)
    {
        Rating = summary.Rating;
        VoteCount = summary.VoteCount;
        ReviewCount = summary.ReviewCount;
        ImdbReviewCount = summary.ImdbReviewCount;
        ImportableReviewCount = summary.ImportableReviewCount;
        IsInLibrary = true;
    }

    public void ClearImportedState()
    {
        ReviewCount = 0;
        IsInLibrary = false;
    }

    private void OnReviewPresentationChanged()
    {
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(ReviewsMetricText));
        OnPropertyChanged(nameof(ReviewMetricLabelText));
        OnPropertyChanged(nameof(ReviewMetricDetailText));
        OnPropertyChanged(nameof(ReviewCoveragePercentText));
    }

    private string? GetReviewSubtitleText()
    {
        if (ReviewCorpusState.HasNoImdbReviews(ImdbReviewCount))
        {
            return AppText.Get("Library.ReviewSubtitleNoImdb");
        }

        if (ReviewCorpusState.IsAccessibleFeedExhausted(ReviewCount, ImdbReviewCount, ImportableReviewCount) && ReviewCount > 0)
        {
            return AppText.Format("Library.ReviewSubtitleAccessible", FormatCompactNumber(ReviewCount), FormatCompactNumber(ImdbReviewCount!.Value));
        }

        if (ReviewCorpusState.IsComplete(ReviewCount, ImdbReviewCount, ImportableReviewCount) && ReviewCount > 0)
        {
            return AppText.Format("Library.ReviewSubtitleComplete", FormatCompactNumber(ReviewCount));
        }

        if (ImdbReviewCount is > 0 && ReviewCount > 0)
        {
            return AppText.Format("Library.ReviewSubtitleCoverage", FormatCompactNumber(ReviewCount), FormatCompactNumber(ImdbReviewCount.Value));
        }

        if (ImdbReviewCount is > 0)
        {
            return AppText.Format("Library.ReviewSubtitleImdb", FormatCompactNumber(ImdbReviewCount.Value));
        }

        return ReviewCount > 0 ? AppText.Format("Library.ReviewSubtitleLocal", FormatCompactNumber(ReviewCount)) : null;
    }

    private static string FormatCompactNumber(int value)
    {
        return value switch
        {
            >= 1_000_000_000 => $"{value / 1_000_000_000d:0.#}B",
            >= 1_000_000 => $"{value / 1_000_000d:0.#}M",
            >= 1_000 => $"{value / 1_000d:0.#}K",
            _ => value.ToString(CultureInfo.InvariantCulture),
        };
    }
}

file static class ReviewCorpusState
{
    private const int ReviewsPerPageEstimate = 50;
    private const int UnknownTotalSafetyPassLimit = 30;
    private const int KnownTotalSafetyPassLimit = 80;

    public static bool HasKnownImdbReviewCount(int? imdbReviewCount)
        => imdbReviewCount.HasValue;

    public static bool HasNoImdbReviews(int? imdbReviewCount)
        => imdbReviewCount is 0;

    public static bool HasAccessibleGap(int? imdbReviewCount, int? importableReviewCount)
        => imdbReviewCount is int knownReviewCount &&
           importableReviewCount is int accessibleReviewCount &&
           accessibleReviewCount >= 0 &&
           accessibleReviewCount < knownReviewCount;

    public static bool IsAccessibleFeedExhausted(int importedReviewCount, int? imdbReviewCount, int? importableReviewCount)
        => HasAccessibleGap(imdbReviewCount, importableReviewCount) &&
           importableReviewCount is int accessibleReviewCount &&
           importedReviewCount >= accessibleReviewCount;

    public static int? GetEffectiveTargetReviewCount(int? imdbReviewCount, int? importableReviewCount)
    {
        if (importableReviewCount is int accessibleReviewCount && accessibleReviewCount >= 0)
        {
            return imdbReviewCount is int knownReviewCount
                ? Math.Min(accessibleReviewCount, knownReviewCount)
                : accessibleReviewCount;
        }

        return imdbReviewCount;
    }

    public static bool IsComplete(int importedReviewCount, int? imdbReviewCount, int? importableReviewCount = null)
        => GetEffectiveTargetReviewCount(imdbReviewCount, importableReviewCount) is int knownReviewCount &&
           importedReviewCount >= knownReviewCount;

    public static int GetCompletionDisplayCount(int importedReviewCount, int? imdbReviewCount, int? importableReviewCount)
        => GetEffectiveTargetReviewCount(imdbReviewCount, importableReviewCount) ?? importedReviewCount;

    public static int GetRecommendedFullImportPassLimit(int importedReviewCount, int? imdbReviewCount, int? importableReviewCount, int maxPagesPerPass)
    {
        var effectiveTargetReviewCount = GetEffectiveTargetReviewCount(imdbReviewCount, importableReviewCount);
        if (effectiveTargetReviewCount.HasValue && effectiveTargetReviewCount.Value > importedReviewCount)
        {
            var estimatedReviewsPerPass = Math.Max(1, maxPagesPerPass * ReviewsPerPageEstimate);
            var remainingReviews = effectiveTargetReviewCount.Value - importedReviewCount;
            return Math.Clamp(
                (int)Math.Ceiling(remainingReviews / (double)estimatedReviewsPerPass) + 2,
                1,
                KnownTotalSafetyPassLimit);
        }

        return UnknownTotalSafetyPassLimit;
    }

    public static string FormatCompactNumber(int value)
    {
        return value switch
        {
            >= 1_000_000_000 => $"{value / 1_000_000_000d:0.#}B",
            >= 1_000_000 => $"{value / 1_000_000d:0.#}M",
            >= 1_000 => $"{value / 1_000d:0.#}K",
            _ => value.ToString(CultureInfo.InvariantCulture),
        };
    }
}

public partial class LibraryViewModel(
    ISearchService searchService,
    ITitleDetailsService titleDetailsService) : BaseViewModel
{
    private const int FullImportBatchPageCount = 8;

    private static readonly ReviewSyncOptions DeepHelpfulImportOptions = new(
        MaxPages: FullImportBatchPageCount,
        SortBy: "HELPFULNESS_SCORE",
        SortOrder: "DESC",
        Resume: true,
        MergeExisting: true);

    private static readonly IReadOnlyList<ReviewSyncOptions> DeepImportPlan = new[]
    {
        DeepHelpfulImportOptions,
    };

    private static readonly ReviewSyncOptions QuickImportOptions = new(
        MaxPages: 2,
        SortBy: "HELPFULNESS_SCORE",
        SortOrder: "DESC",
        Resume: false,
        MergeExisting: false);

    public ObservableCollection<SearchResultItem> Results { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial SearchMode SelectedSearchMode { get; set; } = SearchMode.Discover;

    [ObservableProperty]
    public partial string? Genre { get; set; }

    [ObservableProperty]
    public partial string? TitleType { get; set; }

    [ObservableProperty]
    public partial string? Chart { get; set; }

    [ObservableProperty]
    public partial string? MinYearText { get; set; }

    [ObservableProperty]
    public partial string? MaxYearText { get; set; }

    [ObservableProperty]
    public partial string? MinRatingText { get; set; }

    [ObservableProperty]
    public partial string? MaxRatingText { get; set; }

    [ObservableProperty]
    public partial string? ReviewKeywordText { get; set; }

    [ObservableProperty]
    public partial SearchResultItem? SelectedResult { get; set; }

    public async Task LoadAsync()
    {
        Title = AppText.Get("Library.ViewModelTitle");
        if (Results.Count == 0)
        {
            await SearchAsync();
        }
    }

    public async Task SearchAsync()
    {
        await App.RunOnMainThreadAsync(() =>
        {
            IsBusy = true;
            ErrorMessage = null;
            SelectedResult = null;
            Results.Clear();
        });

        try
        {
            var searchResults = new List<SearchResultItem>();
            string statusMessage;

            if (SelectedSearchMode == SearchMode.Library)
            {
                var libraryResults = await searchService.SearchLibraryAsync(
                    new LibrarySearchQuery(
                        Query: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
                        TitleType: TitleType,
                        Genre: Genre,
                        MinYear: ParseNullableInt(MinYearText),
                        MaxYear: ParseNullableInt(MaxYearText),
                        MinRating: ParseNullableDouble(MinRatingText),
                        MaxRating: ParseNullableDouble(MaxRatingText),
                        Chart: Chart,
                        ReviewKeyword: string.IsNullOrWhiteSpace(ReviewKeywordText) ? null : ReviewKeywordText));

                foreach (var item in libraryResults.Items)
                {
                    searchResults.Add(
                        new SearchResultItem
                        {
                            Id = item.Id,
                            Name = item.Title,
                            ResultType = item.TitleType ?? "Title",
                            Year = item.Year,
                            Description = item.Plot,
                            ImageUrl = item.ImageUrl,
                            Rating = item.Rating,
                            VoteCount = item.VoteCount,
                            ReviewCount = item.ReviewCount,
                            ImdbReviewCount = item.ImdbReviewCount,
                            ImportableReviewCount = item.ImportableReviewCount,
                            Charts = item.Charts,
                            Genres = item.Genres,
                            IsInLibrary = true,
                        });
                }

                statusMessage = AppText.Format("Library.LocalResultsCount", libraryResults.TotalCount);
            }
            else
            {
                IReadOnlyList<DiscoverResult> remoteResults;
                if (!string.IsNullOrWhiteSpace(Genre) || !string.IsNullOrWhiteSpace(TitleType) || !string.IsNullOrWhiteSpace(Chart) || !string.IsNullOrWhiteSpace(MinYearText) || !string.IsNullOrWhiteSpace(MaxYearText) || !string.IsNullOrWhiteSpace(MinRatingText) || !string.IsNullOrWhiteSpace(MaxRatingText))
                {
                    remoteResults = await searchService.AdvancedSearchAsync(
                        new AdvancedSearchOptions(
                            Query: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
                            Genre: Genre,
                            MinYear: ParseNullableInt(MinYearText),
                            MaxYear: ParseNullableInt(MaxYearText),
                            MinRating: ParseNullableDouble(MinRatingText),
                            MaxRating: ParseNullableDouble(MaxRatingText),
                            Chart: Chart,
                            TitleType: TitleType,
                            Limit: 25));
                }
                else
                {
                    remoteResults = await searchService.DiscoverAsync(string.IsNullOrWhiteSpace(SearchText) ? "movie" : SearchText, 20);
                }

                foreach (var item in remoteResults.Where(result => result.ResultType != "Person"))
                {
                    searchResults.Add(
                        new SearchResultItem
                        {
                            Id = item.Id,
                            Name = item.Name,
                            ResultType = item.ResultType,
                            Year = item.Year,
                            Description = item.Description,
                            Rank = item.Rank,
                            ImageUrl = item.ImageUrl,
                            Rating = item.Rating,
                            VoteCount = item.VoteCount,
                            ReviewCount = item.ReviewCount,
                            ImdbReviewCount = item.ImdbReviewCount,
                            ImportableReviewCount = item.ImportableReviewCount,
                            Charts = item.Charts ?? Array.Empty<string>(),
                            Genres = item.Genres ?? Array.Empty<string>(),
                            IsInLibrary = item.IsInLibrary,
                        });
                }

                statusMessage = AppText.Format("Library.DiscoverResultsCount", searchResults.Count);
            }

            await App.RunOnMainThreadAsync(() =>
            {
                Results.Clear();
                foreach (var item in searchResults)
                {
                    Results.Add(item);
                }

                StatusMessage = statusMessage;
            });
        }
        catch (Exception ex) // noqa: BLE001
        {
            await App.RunOnMainThreadAsync(() => ErrorMessage = ex.Message);
        }
        finally
        {
            await App.RunOnMainThreadAsync(() => IsBusy = false);
        }
    }

    public Task ImportAsync(SearchResultItem item)
        => ImportQuickAsync(item);

    public async Task ImportQuickAsync(SearchResultItem item)
    {
        await ImportWithReviewPlanAsync(
            item,
            AppText.Get("Library.ImportQuickProgress"),
            new[] { QuickImportOptions },
            AppText.Get("Library.ImportQuickCompletion"));
    }

    public async Task ImportDeepAsync(SearchResultItem item)
    {
        await ImportWithReviewPlanAsync(
            item,
            AppText.Get("Library.ImportDeepProgress"),
            DeepImportPlan,
            AppText.Get("Library.ImportDeepCompletion"));
    }

    public async Task ImportAllAsync(SearchResultItem item)
    {
        await App.RunOnMainThreadAsync(() =>
        {
            IsBusy = true;
            ErrorMessage = null;
        });

        try
        {
            await titleDetailsService.RefreshTitleAsync(item.Id);

            var details = await titleDetailsService.GetAsync(item.Id);
            var importedCount = details?.Summary.ReviewCount ?? 0;
            var imdbReviewCount = details?.Summary.ImdbReviewCount;
            var importableReviewCount = details?.Summary.ImportableReviewCount;
            if (details is not null)
            {
                await App.RunOnMainThreadAsync(() => item.ApplyImportedSummary(details.Summary));
            }

            if (ReviewCorpusState.HasNoImdbReviews(imdbReviewCount))
            {
                await App.RunOnMainThreadAsync(() =>
                {
                    item.IsInLibrary = true;
                    StatusMessage = AppText.Format("Library.ImportAllNoImdbReviews", item.Name);
                });
                return;
            }

            if (ReviewCorpusState.IsComplete(importedCount, imdbReviewCount, importableReviewCount))
            {
                await App.RunOnMainThreadAsync(() =>
                {
                    item.IsInLibrary = true;
                    StatusMessage = BuildLibraryImportAllCompletedMessage(item.Name, importedCount, imdbReviewCount, importableReviewCount);
                });
                return;
            }

            var maxPasses = ReviewCorpusState.GetRecommendedFullImportPassLimit(importedCount, imdbReviewCount, importableReviewCount, DeepHelpfulImportOptions.MaxPages);
            var pass = 0;
            while (pass < maxPasses)
            {
                pass++;
                await App.RunOnMainThreadAsync(() =>
                {
                    StatusMessage = imdbReviewCount is > 0
                        ? AppText.Format(
                            "Library.ImportAllPassProgress",
                            item.Name,
                            pass,
                            ReviewCorpusState.FormatCompactNumber(importedCount),
                            ReviewCorpusState.FormatCompactNumber(imdbReviewCount.Value))
                        : AppText.Format(
                            "Library.ImportAllPassProgressUnknown",
                            item.Name,
                            pass,
                            ReviewCorpusState.FormatCompactNumber(importedCount));
                });

                await titleDetailsService.RefreshReviewsAsync(item.Id, DeepHelpfulImportOptions);

                details = await titleDetailsService.GetAsync(item.Id);
                var importedAfter = details?.Summary.ReviewCount ?? importedCount;
                imdbReviewCount = details?.Summary.ImdbReviewCount ?? imdbReviewCount;
                importableReviewCount = details?.Summary.ImportableReviewCount ?? importableReviewCount;

                if (details is not null)
                {
                    await App.RunOnMainThreadAsync(() => item.ApplyImportedSummary(details.Summary));
                }
                else
                {
                    await App.RunOnMainThreadAsync(() => item.IsInLibrary = true);
                }

                if (ReviewCorpusState.IsComplete(importedAfter, imdbReviewCount, importableReviewCount))
                {
                    await App.RunOnMainThreadAsync(() =>
                        StatusMessage = BuildLibraryImportAllCompletedMessage(item.Name, importedAfter, imdbReviewCount, importableReviewCount));
                    return;
                }

                if (importedAfter <= importedCount)
                {
                    await App.RunOnMainThreadAsync(() =>
                    {
                        StatusMessage = imdbReviewCount is > 0
                            ? AppText.Format(
                                "Library.ImportAllNoAdditionalKnownTotal",
                                item.Name,
                                ReviewCorpusState.FormatCompactNumber(importedAfter),
                                ReviewCorpusState.FormatCompactNumber(imdbReviewCount.Value))
                            : AppText.Format("Library.ImportAllNoAdditional", item.Name, ReviewCorpusState.FormatCompactNumber(importedAfter));
                    });
                    return;
                }

                importedCount = importedAfter;
            }

            await App.RunOnMainThreadAsync(() =>
            {
                StatusMessage = imdbReviewCount is > 0
                    ? AppText.Format(
                        "Library.ImportAllStoppedAtLimit",
                        item.Name,
                        ReviewCorpusState.FormatCompactNumber(importedCount),
                        ReviewCorpusState.FormatCompactNumber(imdbReviewCount.Value),
                        maxPasses)
                    : AppText.Format(
                        "Library.ImportAllStoppedAtLimitUnknown",
                        item.Name,
                        ReviewCorpusState.FormatCompactNumber(importedCount),
                        maxPasses);
            });
        }
        catch (Exception ex) // noqa: BLE001
        {
            await App.RunOnMainThreadAsync(() => ErrorMessage = ex.Message);
        }
        finally
        {
            await App.RunOnMainThreadAsync(() => IsBusy = false);
        }
    }

    public async Task RemoveLocalDataAsync(SearchResultItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        await App.RunOnMainThreadAsync(() =>
        {
            IsBusy = true;
            ErrorMessage = null;
            StatusMessage = AppText.Format("Library.RemoveLocalProgress", item.Name);
        });

        try
        {
            var result = await titleDetailsService.DeleteLocalDataAsync(item.Id);
            var deletedReviewCountText = ReviewCorpusState.FormatCompactNumber(result.DeletedReviewCount);

            if (SelectedSearchMode == SearchMode.Library)
            {
                await SearchAsync();
                await App.RunOnMainThreadAsync(() =>
                {
                    StatusMessage = result.HadLocalData
                        ? AppText.Format("Library.RemoveLocalCompleted", item.Name, deletedReviewCountText)
                        : AppText.Format("Library.RemoveLocalNoData", item.Name);
                });
                return;
            }

            await App.RunOnMainThreadAsync(() =>
            {
                item.ClearImportedState();
                StatusMessage = result.HadLocalData
                    ? AppText.Format("Library.RemoveLocalCompleted", item.Name, deletedReviewCountText)
                    : AppText.Format("Library.RemoveLocalNoData", item.Name);
            });
        }
        catch (Exception ex) // noqa: BLE001
        {
            await App.RunOnMainThreadAsync(() => ErrorMessage = ex.Message);
        }
        finally
        {
            await App.RunOnMainThreadAsync(() => IsBusy = false);
        }
    }

    private static string BuildLibraryImportAllCompletedMessage(
        string titleName,
        int importedCount,
        int? imdbReviewCount,
        int? importableReviewCount)
    {
        if (ReviewCorpusState.IsAccessibleFeedExhausted(importedCount, imdbReviewCount, importableReviewCount) &&
            imdbReviewCount is int knownImdbReviewCount)
        {
            return AppText.Format(
                "Library.ImportAllCompletedAccessible",
                titleName,
                ReviewCorpusState.FormatCompactNumber(importedCount),
                ReviewCorpusState.FormatCompactNumber(knownImdbReviewCount));
        }

        var completionCount = ReviewCorpusState.GetCompletionDisplayCount(importedCount, imdbReviewCount, importableReviewCount);
        return AppText.Format("Library.ImportAllCompleted", titleName, ReviewCorpusState.FormatCompactNumber(completionCount));
    }

    private async Task ImportWithReviewPlanAsync(
        SearchResultItem item,
        string progressMessage,
        IReadOnlyList<ReviewSyncOptions> reviewPlan,
        string completionSuffix)
    {
        await App.RunOnMainThreadAsync(() =>
        {
            IsBusy = true;
            ErrorMessage = null;
            StatusMessage = progressMessage;
        });

        try
        {
            await titleDetailsService.RefreshTitleAsync(item.Id);
            foreach (var options in reviewPlan)
            {
                await titleDetailsService.RefreshReviewsAsync(item.Id, options);
            }

            var details = await titleDetailsService.GetAsync(item.Id);

            await App.RunOnMainThreadAsync(() =>
            {
                if (details is not null)
                {
                    item.ApplyImportedSummary(details.Summary);
                }
                else
                {
                    item.IsInLibrary = true;
                }

                StatusMessage = AppText.Format("Library.ImportCompletionFormat", item.Name, completionSuffix);
            });
        }
        catch (Exception ex) // noqa: BLE001
        {
            await App.RunOnMainThreadAsync(() => ErrorMessage = ex.Message);
        }
        finally
        {
            await App.RunOnMainThreadAsync(() => IsBusy = false);
        }
    }

    private static int? ParseNullableInt(string? value)
        => int.TryParse(value, out var parsed) ? parsed : null;

    private static double? ParseNullableDouble(string? value)
        => double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
}

public partial class JobsViewModel(
    ILibraryRepository libraryRepository,
    ISyncJobService syncJobService) : BaseViewModel
{
    public ObservableCollection<SyncJobRecord> Jobs { get; } = [];

    [ObservableProperty]
    public partial SyncJobRecord? SelectedJob { get; set; }

    [ObservableProperty]
    public partial string? SelectedLogText { get; set; }

    public async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            Title = AppText.Get("Jobs.ViewModelTitle");
            Jobs.Clear();
            foreach (var job in await libraryRepository.GetJobsAsync())
            {
                Jobs.Add(job);
            }
            SelectedJob = Jobs.FirstOrDefault();
            StatusMessage = Jobs.Count == 0
                ? AppText.Get("Jobs.NoneLoaded")
                : AppText.Format("Jobs.LoadedFormat", Jobs.Count);
            OnJobCollectionChanged();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSelectedJobChanged(SyncJobRecord? value)
    {
        SelectedLogText = value?.LogText ?? value?.ErrorText;
        OnPropertyChanged(nameof(CanRetrySelected));
        OnPropertyChanged(nameof(CanCancelSelected));
        OnPropertyChanged(nameof(SelectedJobTitleText));
        OnPropertyChanged(nameof(SelectedJobMetaText));
        OnPropertyChanged(nameof(SelectedJobArgumentsText));
        OnPropertyChanged(nameof(SelectedJobErrorText));
    }

    public bool CanRetrySelected =>
        SelectedJob is not null &&
        SelectedJob.Status is SyncJobStatus.Failed or SyncJobStatus.Cancelled or SyncJobStatus.Succeeded;

    public bool CanCancelSelected =>
        SelectedJob?.Status == SyncJobStatus.Running;

    public string JobsSummaryText =>
        Jobs.Count == 0
            ? AppText.Get("Jobs.NoneLoaded")
            : AppText.Format("Jobs.SummaryFormat", Jobs.Count);

    public string RunningCountText => Jobs.Count(job => job.Status == SyncJobStatus.Running).ToString(CultureInfo.InvariantCulture);
    public string SucceededCountText => Jobs.Count(job => job.Status == SyncJobStatus.Succeeded).ToString(CultureInfo.InvariantCulture);
    public string FailedCountText => Jobs.Count(job => job.Status == SyncJobStatus.Failed).ToString(CultureInfo.InvariantCulture);
    public string CancelledCountText => Jobs.Count(job => job.Status == SyncJobStatus.Cancelled).ToString(CultureInfo.InvariantCulture);
    public string SelectedJobTitleText => SelectedJob is null ? AppText.Get("Jobs.SelectedJobTitle") : $"{SelectedJob.Command} | {SelectedJob.StatusText}";
    public string SelectedJobMetaText => SelectedJob is null ? AppText.Get("Jobs.NoJobSelected") : BuildJobMeta(SelectedJob);
    public string SelectedJobArgumentsText => SelectedJob?.ArgumentsJson ?? string.Empty;
    public string SelectedJobErrorText => SelectedJob?.ErrorText ?? string.Empty;

    public async Task RetrySelectedAsync()
    {
        if (SelectedJob is null)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await syncJobService.RetryAsync(SelectedJob.Id);
            await LoadAsync();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CancelSelectedAsync()
    {
        if (SelectedJob is null)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await syncJobService.CancelAsync(SelectedJob.Id);
            await LoadAsync();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnJobCollectionChanged()
    {
        OnPropertyChanged(nameof(JobsSummaryText));
        OnPropertyChanged(nameof(RunningCountText));
        OnPropertyChanged(nameof(SucceededCountText));
        OnPropertyChanged(nameof(FailedCountText));
        OnPropertyChanged(nameof(CancelledCountText));
    }

    private static string BuildJobMeta(SyncJobRecord job)
    {
        var completed = job.CompletedAt?.LocalDateTime.ToString("g", CultureInfo.CurrentCulture) ?? AppText.Get("Jobs.NotCompleted");
        return AppText.Format(
            "Jobs.MetaFormat",
            job.StartedAt.LocalDateTime,
            completed,
            job.ProcessedCount,
            job.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? AppText.NotAvailable);
    }
}

public partial class SettingsViewModel(
    ISettingsService settingsService,
    IWorkerProcessHost workerProcessHost,
    ILibraryRepository libraryRepository) : BaseViewModel
{
    private AppUiLanguage loadedUiLanguage = AppLocalization.DefaultUiLanguage;

    [ObservableProperty] public partial string DatabasePath { get; set; } = string.Empty;
    [ObservableProperty] public partial string WorkerPythonCommand { get; set; } = string.Empty;
    [ObservableProperty] public partial string WorkerModuleDirectory { get; set; } = string.Empty;
    [ObservableProperty] public partial string Locale { get; set; } = "en-US";
    [ObservableProperty] public partial string Country { get; set; } = "US";
    [ObservableProperty] public partial AppUiLanguage UiLanguage { get; set; } = AppLocalization.DefaultUiLanguage;
    [ObservableProperty] public partial int RequestTimeoutSeconds { get; set; } = 30;
    [ObservableProperty] public partial int RequestDelayMilliseconds { get; set; } = 200;
    [ObservableProperty] public partial int MaxConcurrentRequests { get; set; } = 1;
    [ObservableProperty] public partial string? PreferredOpenAiModel { get; set; }
    [ObservableProperty] public partial string? PreferredGeminiModel { get; set; }
    [ObservableProperty] public partial string? OpenAiApiKey { get; set; }
    [ObservableProperty] public partial StorageSnapshot? StorageSnapshot { get; set; }

    public IReadOnlyList<AppUiLanguageOption> UiLanguageOptions => AppLocalization.GetUiLanguageOptions();
    public bool HasOpenAiApiKey => !string.IsNullOrWhiteSpace(OpenAiApiKey);
    public string UiLanguageLabel => UiLanguageOptions.FirstOrDefault(option => option.Value == UiLanguage)?.Label ?? UiLanguageOptions[0].Label;
    public string UiLanguageDescription => UiLanguageOptions.FirstOrDefault(option => option.Value == UiLanguage)?.Description ?? UiLanguageOptions[0].Description;

    public string IntegrationsStatusText =>
        HasOpenAiApiKey
            ? AppText.Get("Settings.IntegrationsStatusWithKey")
            : AppText.Get("Settings.IntegrationsStatusWithoutKey");

    public string WorkerModeText =>
        WorkerPythonCommand.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? AppText.Get("Settings.WorkerModeBundled")
            : AppText.Get("Settings.WorkerModePython");

    public string WorkerSummaryHeading =>
        WorkerPythonCommand.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? AppText.Get("Settings.WorkerSummaryBundled")
            : AppText.Get("Settings.WorkerSummaryPython");

    public string IntegrationsSummaryHeading =>
        HasOpenAiApiKey
            ? OpenAiModels.DefaultPreferredModel
            : AppText.Get("Settings.LocalEvidenceOnly");

    public string RequestDefaultsText =>
        AppText.Format(
            "Settings.RequestDefaultsInline",
            UiLanguageLabel,
            Locale,
            Country,
            RequestTimeoutSeconds,
            RequestDelayMilliseconds,
            MaxConcurrentRequests);

    public string StorageSummaryText =>
        StorageSnapshot is null
            ? AppText.Format(
                "Settings.StorageSummaryFormat",
                DatabasePath,
                WorkerPythonCommand,
                WorkerModuleDirectory)
            : AppText.Format(
                "Settings.StorageSummaryWithSnapshotFormat",
                DatabasePath,
                WorkerPythonCommand,
                WorkerModuleDirectory,
                StorageFootprintText,
                StorageCountsText,
                StorageReclaimableText);

    public string StorageFootprintText =>
        StorageSnapshot is null
            ? AppText.Get("Settings.StorageSnapshotUnavailable")
            : FormatBytes(StorageSnapshot.DatabaseSizeBytes + StorageSnapshot.WalSizeBytes);

    public string StorageSnapshotSummaryText =>
        StorageSnapshot is null
            ? AppText.Get("Settings.StorageSnapshotLoading")
            : AppText.Format(
                "Settings.StorageSnapshotSummaryFormat",
                FormatBytes(StorageSnapshot.DatabaseSizeBytes),
                FormatBytes(StorageSnapshot.WalSizeBytes),
                StorageReclaimableText,
                StorageCountsText,
                StorageSnapshot.JournalMode);

    public string StorageCountsText =>
        StorageSnapshot is null
            ? AppText.Get("Settings.StorageSnapshotCountsUnavailable")
            : AppText.Format(
                "Settings.StorageSnapshotCountsFormat",
                StorageSnapshot.TitleCount,
                StorageSnapshot.ReviewCount,
                StorageSnapshot.ChartCount,
                StorageSnapshot.ListCount);

    public string StorageReclaimableText =>
        StorageSnapshot is null
            ? AppText.Get("Settings.StorageSnapshotReclaimableUnavailable")
            : FormatBytes(StorageSnapshot.ReclaimableBytes);

    public string RequestDefaultsSummaryText =>
        AppText.Format(
            "Settings.RequestDefaultsSummaryFormat",
            UiLanguageLabel,
            Locale,
            Country,
            RequestTimeoutSeconds,
            RequestDelayMilliseconds,
            MaxConcurrentRequests);

    public string GroundedAiSummaryText =>
        AppText.Format(
            "Settings.GroundedAiSummaryFormat",
            OpenAiModels.DefaultPreferredModel,
            BuildAskProfilesSummary(singleLine: true),
            AppText.YesNo(HasOpenAiApiKey));

    public string SummaryText =>
        AppText.Format(
            "Settings.FullSummaryFormat",
            DatabasePath,
            WorkerPythonCommand,
            WorkerModuleDirectory,
            UiLanguageLabel,
            Locale,
            Country,
            RequestTimeoutSeconds,
            RequestDelayMilliseconds,
            MaxConcurrentRequests,
            OpenAiModels.DefaultPreferredModel,
            BuildAskProfilesSummary(singleLine: true),
            AppText.YesNo(HasOpenAiApiKey));

    public async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            Title = AppText.Get("Settings.PageTitle");
            var settings = await settingsService.GetAsync();
            DatabasePath = settings.DatabasePath;
            WorkerPythonCommand = settings.WorkerPythonCommand;
            WorkerModuleDirectory = settings.WorkerModuleDirectory;
            Locale = settings.Locale;
            Country = settings.Country;
            UiLanguage = settings.UiLanguage;
            RequestTimeoutSeconds = settings.RequestTimeoutSeconds;
            RequestDelayMilliseconds = settings.RequestDelayMilliseconds;
            MaxConcurrentRequests = settings.MaxConcurrentRequests;
            PreferredOpenAiModel = OpenAiModels.NormalizePreferredModel(settings.PreferredOpenAiModel);
            PreferredGeminiModel = settings.PreferredGeminiModel;
            OpenAiApiKey = await settingsService.GetSecretAsync("openai_api_key");
            StorageSnapshot = await libraryRepository.GetStorageSnapshotAsync();
            loadedUiLanguage = settings.UiLanguage;
            StatusMessage = AppText.Get("Settings.StatusLoaded");
            OnSummaryInputsChanged();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SaveAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            if (!TryBuildSettings(out var settings))
            {
                return;
            }

            ApplyCanonicalSettingsForm(settings);
            await settingsService.SaveAsync(settings);
            await settingsService.SaveSecretAsync("openai_api_key", OpenAiApiKey);
            StorageSnapshot = await libraryRepository.GetStorageSnapshotAsync();
            var languageChanged = settings.UiLanguage != loadedUiLanguage;
            loadedUiLanguage = settings.UiLanguage;
            StatusMessage = AppText.Get(languageChanged ? "Settings.StatusSavedRestartRequired" : "Settings.StatusSaved");
            OnSummaryInputsChanged();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RunDoctorAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            if (!TryBuildSettings(out var settings))
            {
                return;
            }

            ApplyCanonicalSettingsForm(settings);
            var result = await workerProcessHost.RunAsync(
                new WorkerCommandRequest(
                    "db-doctor",
                    Array.Empty<string>(),
                    SettingsOverride: settings));
            if (result.ExitCode != 0)
            {
                throw WorkerCommandFailures.CreateException(result, "Database check failed");
            }

            StatusMessage = result.Events.LastOrDefault(evt => evt.EventType == "completed")?.Message ?? AppText.Get("Settings.StatusDoctorCompleted");
            StorageSnapshot = await libraryRepository.GetStorageSnapshotAsync();
            OnSummaryInputsChanged();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void ApplyRecommendedDefaults()
    {
        Locale = AppLocalization.ResolveDefaultLocale();
        Country = AppLocalization.ResolveDefaultCountry();
        UiLanguage = AppLocalization.DefaultUiLanguage;
        RequestTimeoutSeconds = 30;
        RequestDelayMilliseconds = 200;
        MaxConcurrentRequests = 1;
        PreferredOpenAiModel = OpenAiModels.DefaultPreferredModel;
        StatusMessage = AppText.Get("Settings.StatusDefaultsApplied");
        OnSummaryInputsChanged();
    }

    public async Task RefreshStorageSnapshotAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            StorageSnapshot = await libraryRepository.GetStorageSnapshotAsync();
            StatusMessage = AppText.Get("Settings.StorageSnapshotRefreshed");
            OnSummaryInputsChanged();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CompactDatabaseAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var before = StorageSnapshot ?? await libraryRepository.GetStorageSnapshotAsync();
            StorageSnapshot = await libraryRepository.CompactDatabaseAsync();
            var beforeBytes = before.DatabaseSizeBytes + before.WalSizeBytes;
            var afterBytes = StorageSnapshot.DatabaseSizeBytes + StorageSnapshot.WalSizeBytes;
            var reclaimedBytes = Math.Max(beforeBytes - afterBytes, 0L);
            StatusMessage = AppText.Format(
                "Settings.StorageCompacted",
                FormatBytes(afterBytes),
                FormatBytes(reclaimedBytes));
            OnSummaryInputsChanged();
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool TryBuildSettings(out AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(DatabasePath))
        {
            ErrorMessage = AppText.Get("Settings.ValidationDatabasePathRequired");
            settings = default!;
            return false;
        }

        if (string.IsNullOrWhiteSpace(WorkerPythonCommand))
        {
            ErrorMessage = AppText.Get("Settings.ValidationWorkerCommandRequired");
            settings = default!;
            return false;
        }

        if (string.IsNullOrWhiteSpace(WorkerModuleDirectory))
        {
            ErrorMessage = AppText.Get("Settings.ValidationWorkerDirectoryRequired");
            settings = default!;
            return false;
        }

        if (RequestTimeoutSeconds < 5 || RequestDelayMilliseconds < 0 || MaxConcurrentRequests < 1)
        {
            ErrorMessage = AppText.Get("Settings.ValidationRequestDefaults");
            settings = default!;
            return false;
        }

        settings = new AppSettings(
            NormalizeAbsolutePath(DatabasePath),
            WorkerPythonCommand.Trim(),
            NormalizeAbsolutePath(WorkerModuleDirectory),
            string.IsNullOrWhiteSpace(Locale) ? AppLocalization.ResolveDefaultLocale() : Locale.Trim(),
            string.IsNullOrWhiteSpace(Country) ? AppLocalization.ResolveDefaultCountry() : Country.Trim().ToUpperInvariant(),
            AppLocalization.Normalize(UiLanguage),
            RequestTimeoutSeconds,
            RequestDelayMilliseconds,
            MaxConcurrentRequests,
            OpenAiModels.NormalizePreferredModel(PreferredOpenAiModel),
            string.IsNullOrWhiteSpace(PreferredGeminiModel) ? null : PreferredGeminiModel.Trim());
        return true;
    }

    private void ApplyCanonicalSettingsForm(AppSettings settings)
    {
        DatabasePath = settings.DatabasePath;
        WorkerPythonCommand = settings.WorkerPythonCommand;
        WorkerModuleDirectory = settings.WorkerModuleDirectory;
        Locale = settings.Locale;
        Country = settings.Country;
        UiLanguage = settings.UiLanguage;
        PreferredOpenAiModel = OpenAiModels.NormalizePreferredModel(settings.PreferredOpenAiModel);
        PreferredGeminiModel = settings.PreferredGeminiModel;
    }

    private static string NormalizeAbsolutePath(string path)
        => Path.GetFullPath(path.Trim());

    private static string FormatBytes(long bytes)
    {
        const double kilo = 1024d;
        const double mega = kilo * 1024d;
        const double giga = mega * 1024d;

        if (bytes >= giga)
        {
            return $"{bytes / giga:0.##} GiB";
        }

        if (bytes >= mega)
        {
            return $"{bytes / mega:0.##} MiB";
        }

        if (bytes >= kilo)
        {
            return $"{bytes / kilo:0.##} KiB";
        }

        return $"{bytes} B";
    }

    partial void OnDatabasePathChanged(string value) => OnSummaryInputsChanged();
    partial void OnWorkerPythonCommandChanged(string value) => OnSummaryInputsChanged();
    partial void OnWorkerModuleDirectoryChanged(string value) => OnSummaryInputsChanged();
    partial void OnLocaleChanged(string value) => OnSummaryInputsChanged();
    partial void OnCountryChanged(string value) => OnSummaryInputsChanged();
    partial void OnUiLanguageChanged(AppUiLanguage value) => OnSummaryInputsChanged();
    partial void OnRequestTimeoutSecondsChanged(int value) => OnSummaryInputsChanged();
    partial void OnRequestDelayMillisecondsChanged(int value) => OnSummaryInputsChanged();
    partial void OnMaxConcurrentRequestsChanged(int value) => OnSummaryInputsChanged();
    partial void OnPreferredOpenAiModelChanged(string? value) => OnSummaryInputsChanged();
    partial void OnPreferredGeminiModelChanged(string? value) => OnSummaryInputsChanged();
    partial void OnOpenAiApiKeyChanged(string? value) => OnSummaryInputsChanged();
    partial void OnStorageSnapshotChanged(StorageSnapshot? value) => OnSummaryInputsChanged();

    private static string BuildAskProfilesSummary(bool singleLine)
    {
        var separator = singleLine ? " · " : Environment.NewLine;
        return string.Join(
            separator,
            OpenAiModels.GetAskProfiles().Select(AskProfileText.BuildInlineSummary));
    }

    private void OnSummaryInputsChanged()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(HasOpenAiApiKey));
        OnPropertyChanged(nameof(IntegrationsStatusText));
        OnPropertyChanged(nameof(IntegrationsSummaryHeading));
        OnPropertyChanged(nameof(WorkerModeText));
        OnPropertyChanged(nameof(WorkerSummaryHeading));
        OnPropertyChanged(nameof(RequestDefaultsText));
        OnPropertyChanged(nameof(StorageSummaryText));
        OnPropertyChanged(nameof(RequestDefaultsSummaryText));
        OnPropertyChanged(nameof(GroundedAiSummaryText));
        OnPropertyChanged(nameof(UiLanguageLabel));
        OnPropertyChanged(nameof(UiLanguageDescription));
        OnPropertyChanged(nameof(StorageFootprintText));
        OnPropertyChanged(nameof(StorageSnapshotSummaryText));
        OnPropertyChanged(nameof(StorageCountsText));
        OnPropertyChanged(nameof(StorageReclaimableText));
    }
}

public sealed class AskConversationEntry
{
    private readonly string? meta;

    public AskConversationEntry(
        LlmConversationRole role,
        string body,
        IReadOnlyList<string>? citations = null,
        string? provider = null,
        string? meta = null)
    {
        Role = role;
        Body = body.Trim();
        Citations = citations?
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? Array.Empty<string>();
        Provider = provider;
        this.meta = string.IsNullOrWhiteSpace(meta) ? null : meta.Trim();
    }

    public LlmConversationRole Role { get; }

    public string Body { get; }

    public IReadOnlyList<string> Citations { get; }

    public string? Provider { get; }

    public bool IsAssistant => Role == LlmConversationRole.Assistant;

    public string Header => IsAssistant
        ? AppText.Get("TitleDetails.AskAssistantHeader")
        : AppText.Get("TitleDetails.AskUserHeader");

    public string Glyph => IsAssistant ? "\uE8BD" : "\uE77B";

    public string? Meta => meta;

    public bool HasMeta => !string.IsNullOrWhiteSpace(meta);

    public Visibility MetaVisibility => HasMeta ? Visibility.Visible : Visibility.Collapsed;

    public string CitationsSummary => string.Join(" · ", Citations);

    public bool HasCitations => Citations.Count > 0;

    public Visibility CitationsVisibility => HasCitations ? Visibility.Visible : Visibility.Collapsed;

    public LlmConversationTurn ToConversationTurn() => new(Role, Body, Citations, Provider);
}

public partial class TitleDetailsViewModel(
    ITitleDetailsService titleDetailsService,
    IRetrievalService retrievalService,
    ILLMProvider llmProvider) : BaseViewModel
{
    private enum AskExecutionPhase
    {
        Idle,
        RankingEvidence,
        AugmentingEvidence,
        SynthesizingAnswer,
    }

    private const int FullImportBatchPageCount = 8;
    private const int AskAutoAugmentStrongReviewThreshold = 120;
    private const int AskAutoAugmentBroadReviewThreshold = 250;
    private const int AskAutoAugmentBalancedDirectMatchThreshold = 2;
    private const int AskAutoAugmentDeepDirectMatchThreshold = 3;
    private const double AskAutoAugmentDirectionalCoverageRatio = 0.08d;
    private const double AskAutoAugmentBroadCoverageRatio = 0.20d;

    private static readonly ReviewSyncOptions QuickReviewRefreshOptions = new(
        MaxPages: 2,
        SortBy: "HELPFULNESS_SCORE",
        SortOrder: "DESC",
        Resume: false,
        MergeExisting: true);

    private static readonly ReviewSyncOptions ContinueHelpfulReviewOptions = new(
        MaxPages: 6,
        SortBy: "HELPFULNESS_SCORE",
        SortOrder: "DESC",
        Resume: true,
        MergeExisting: true);

    private static readonly ReviewSyncOptions FullReviewImportOptions = new(
        MaxPages: FullImportBatchPageCount,
        SortBy: "HELPFULNESS_SCORE",
        SortOrder: "DESC",
        Resume: true,
        MergeExisting: true);

    private static readonly IReadOnlyList<ReviewSyncOptions> DeepReviewImportPlan =
    [
        FullReviewImportOptions,
    ];
    private static readonly IReadOnlyList<ReviewSyncOptions> BalancedAskAutoAugmentPlan =
        [ContinueHelpfulReviewOptions];

    private static readonly IReadOnlyList<ReviewSyncOptions> DeepAskAutoAugmentPlan = DeepReviewImportPlan;

    private AskExecutionPhase askExecutionPhase = AskExecutionPhase.Idle;
    private bool lastAskUsedAdditionalReviews;
    private bool lastAskExtensionUnavailable;
    private string? lastAskProviderResponseId;

    public ObservableCollection<ReviewSummary> Reviews { get; } = [];
    public ObservableCollection<RetrievalContextBlock> AskEvidence { get; } = [];
    public ObservableCollection<string> AskCitations { get; } = [];
    public ObservableCollection<AskConversationEntry> AskConversation { get; } = [];
    public IReadOnlyList<AskProfileDefinition> AskProfileOptions => OpenAiModels.GetAskProfiles();

    [ObservableProperty]
    public partial TitleDetails? Details { get; set; }

    [ObservableProperty]
    public partial string? CurrentTitleId { get; set; }

    [ObservableProperty]
    public partial string? ReviewKeyword { get; set; }

    [ObservableProperty]
    public partial ReviewSortOption SelectedReviewSort { get; set; } = ReviewSortOption.HelpfulnessDescending;

    [ObservableProperty]
    public partial string AskQuestion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? AskAnswer { get; set; }

    [ObservableProperty]
    public partial string? AskProvider { get; set; }

    [ObservableProperty]
    public partial bool IsAskBusy { get; set; }

    [ObservableProperty]
    public partial AskResponseProfile SelectedAskProfile { get; set; } = OpenAiModels.DefaultAskProfile;

    public bool HasDetails => Details is not null;
    public bool HasAskAnswer => !string.IsNullOrWhiteSpace(AskAnswer);
    public bool HasAskCitations => AskCitations.Count > 0;
    public bool HasAskConversation => AskConversation.Count > 0;
    public bool CanRunAsk => HasDetails && !IsAskBusy;
    public bool HasCompleteReviewCorpus => ReviewCorpusState.IsComplete(Details?.Summary.ReviewCount ?? 0, Details?.Summary.ImdbReviewCount, Details?.Summary.ImportableReviewCount);
    public bool CanRefreshReviewCorpus =>
        HasDetails &&
        !IsBusy &&
        !IsAskBusy &&
        !ReviewCorpusState.HasNoImdbReviews(Details?.Summary.ImdbReviewCount) &&
        !HasCompleteReviewCorpus;
    public AskProfileDefinition CurrentAskProfile => OpenAiModels.GetAskProfile(SelectedAskProfile);
    public string LanguagesText => Details is null ? string.Empty : CatalogText.JoinLanguageLabels(Details.Languages);
    public string CountriesText => Details is null ? string.Empty : CatalogText.JoinCountryLabels(Details.Countries);
    public string DetailsSyncText => Details?.Summary.DetailsLastSyncedAt?.LocalDateTime.ToString("g", CultureInfo.CurrentCulture) ?? AppText.Never;
    public string ReviewsSyncText => Details?.Summary.ReviewsLastSyncedAt?.LocalDateTime.ToString("g", CultureInfo.CurrentCulture) ?? AppText.Never;

    public string Subtitle =>
        Details is null
            ? AppText.Get("TitleDetails.NoLocalDetailsLoaded")
            : string.Join(" | ", new[]
            {
                CatalogText.GetTitleTypeLabel(Details.Summary.TitleType),
                Details.Summary.Year?.ToString(CultureInfo.InvariantCulture),
                Details.RuntimeMinutes is null ? null : $"{Details.RuntimeMinutes} min",
                Details.Summary.Rating is null ? null : $"{Details.Summary.Rating:0.0}/10",
                Details.Summary.VoteCount is int voteCount ? $"{FormatCompactNumber(voteCount)} {AppText.Get("Library.VotesShortSuffix")}" : null,
                Details.Certificate,
            }.Where(value => !string.IsNullOrWhiteSpace(value)));

    public string GenresText => Details is null ? string.Empty : CatalogText.JoinGenreLabels(Details.Summary.Genres);
    public string ChartsText => Details is null ? string.Empty : CatalogText.JoinChartLabels(Details.Summary.Charts);
    public string ListsText => Details is null ? string.Empty : string.Join(" · ", Details.Lists.Select(item => item.Name ?? item.ListId));
    public string RatingDisplayText => Details?.Summary.Rating is null ? AppText.NotAvailable : $"{Details.Summary.Rating:0.0}/10";
    public string VoteCountDisplayText => Details?.Summary.VoteCount is int value ? FormatCompactNumber(value) : AppText.NotAvailable;
    public string RuntimeDisplayText => Details?.RuntimeMinutes is null ? AppText.NotAvailable : $"{Details.RuntimeMinutes} min";
    public string ReleaseDisplayText => Details?.Summary.Year?.ToString(CultureInfo.InvariantCulture) ?? Details?.ReleaseDate ?? AppText.NotAvailable;
    public string ImportedReviewAverageDisplayText => TryGetAverageAuthorRating() is double rating ? $"{rating:0.0}/10" : AppText.NotAvailable;
    public string ImportedHelpfulnessDisplayText => GetImportedReviews().Count == 0 ? AppText.NotAvailable : FormatCompactNumber(GetImportedReviews().Sum(review => Math.Max(review.HelpfulUpVotes ?? 0, 0)));
    public string ImdbReviewCountDisplayText => Details?.Summary.ImdbReviewCount is int value ? FormatCompactNumber(value) : AppText.NotAvailable;
    public string ReviewCoverageDisplayText
    {
        get
        {
            if (Details is null)
            {
                return "N/A";
            }

            if (Details.Summary.ImdbReviewCount is > 0)
            {
                if (ReviewCorpusState.IsAccessibleFeedExhausted(
                    Details.Summary.ReviewCount,
                    Details.Summary.ImdbReviewCount,
                    Details.Summary.ImportableReviewCount))
                {
                    return FormatCompactNumber(ReviewCorpusState.GetCompletionDisplayCount(
                        Details.Summary.ReviewCount,
                        Details.Summary.ImdbReviewCount,
                        Details.Summary.ImportableReviewCount));
                }

                return $"{FormatCompactNumber(Details.Summary.ReviewCount)}/{FormatCompactNumber(Details.Summary.ImdbReviewCount.Value)}";
            }

            return FormatCompactNumber(Details.Summary.ReviewCount);
        }
    }

    public string ReviewCoveragePercentDisplayText
    {
        get
        {
            if (Details is not null)
            {
                var effectiveTargetReviewCount = ReviewCorpusState.GetEffectiveTargetReviewCount(Details.Summary.ImdbReviewCount, Details.Summary.ImportableReviewCount);
                if (effectiveTargetReviewCount is > 0 && Details.Summary.ReviewCount > 0)
                {
                    return $"{(Math.Min(Details.Summary.ReviewCount, effectiveTargetReviewCount.Value) / (double)effectiveTargetReviewCount.Value):0.0%}";
                }
            }

            return Details?.Summary.ReviewCount > 0
                ? AppText.Get("Common.Local")
                : "0%";
        }
    }
    public string GenresLine => string.IsNullOrWhiteSpace(GenresText) ? string.Empty : AppText.Format("TitleDetails.GenresLine", GenresText);
    public string ChartsLine => string.IsNullOrWhiteSpace(ChartsText) ? string.Empty : AppText.Format("TitleDetails.ChartsLine", ChartsText);
    public string ListsLine => string.IsNullOrWhiteSpace(ListsText) ? string.Empty : AppText.Format("TitleDetails.ListsLine", ListsText);
    public string LanguagesLine => string.IsNullOrWhiteSpace(LanguagesText) ? string.Empty : AppText.Format("TitleDetails.LanguagesLine", LanguagesText);
    public string CountriesLine => string.IsNullOrWhiteSpace(CountriesText) ? string.Empty : AppText.Format("TitleDetails.CountriesLine", CountriesText);
    public string DetailsSyncLine => AppText.Format("TitleDetails.DetailsSyncLine", DetailsSyncText);
    public string ReviewsSyncLine => AppText.Format("TitleDetails.ReviewsSyncLine", ReviewsSyncText);
    public string AudienceSignalText =>
        Details?.Summary.VoteCount switch
        {
            >= 1_000_000 => AppText.Get("TitleDetails.AudienceMassive"),
            >= 100_000 => AppText.Get("TitleDetails.AudienceLarge"),
            >= 10_000 => AppText.Get("TitleDetails.AudienceModerate"),
            > 0 => AppText.Get("TitleDetails.AudienceSmall"),
            _ => AppText.Get("TitleDetails.AudienceUnavailable"),
        };
    public string ReviewSignalText =>
        ReviewCorpusState.HasNoImdbReviews(Details?.Summary.ImdbReviewCount)
            ? AppText.Get("TitleDetails.ReviewSignalNoImdbReviews")
            : Details?.Summary.ReviewCount switch
            {
                >= 250 => AppText.Get("TitleDetails.ReviewSignalBroad"),
                >= 120 => AppText.Get("TitleDetails.ReviewSignalStrong"),
                >= 40 => AppText.Get("TitleDetails.ReviewSignalDirectional"),
                > 0 => AppText.Get("TitleDetails.ReviewSignalLight"),
                _ => AppText.Get("TitleDetails.ReviewSignalUnavailable"),
            };
    public string ReviewCoverageSummaryText => BuildReviewCoverageSummary();
    public string ReviewConsensusText => BuildReviewConsensusText();
    public string RatingIntelSummary => string.Join(" ", new[] { AudienceSignalText, ReviewSignalText, ReviewConsensusText }.Where(value => !string.IsNullOrWhiteSpace(value)));
    public string TopReviewHeadline => Reviews.FirstOrDefault()?.Summary ?? AppText.Get("TitleDetails.TopReviewNone");
    public string TopReviewExcerpt => Reviews.FirstOrDefault()?.ReviewText ?? AppText.Get("TitleDetails.TopReviewRefreshHint");
    public string TopReviewMetaText =>
        Reviews.FirstOrDefault() is not ReviewSummary review
            ? string.Empty
            : string.Join(" · ", new[]
            {
                review.AuthorNickname,
                review.AuthorRating is null ? null : AppText.Format("TitleDetails.TopReviewAuthorRatingMeta", review.AuthorRating.Value),
                review.HelpfulUpVotes is null ? null : AppText.Format("TitleDetails.TopReviewHelpfulVotesMeta", review.HelpfulUpVotes.Value),
                review.SubmissionDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
    public string ReviewsSummaryText =>
        Details is null
            ? AppText.Get("TitleDetails.NoImportedReviews")
            : BuildReviewsSummaryText();
    public string AskEvidenceBasisText => BuildAskEvidenceBasisText();
    public string AskActionButtonText =>
        IsAskBusy
            ? AppText.Get("TitleDetails.AskWorkingButton")
            : AppText.Get("TitleDetails.AskNowButton");
    public string AskProfileSummaryText =>
        AppText.Format(
            "TitleDetails.AskProfileSummary",
            CurrentAskProfile.Label,
            OpenAiModels.DefaultPreferredModel,
            AskProfileText.GetReasoningEffortText(CurrentAskProfile.ReasoningEffort),
            AskProfileText.GetVerbosityText(CurrentAskProfile.TextVerbosity),
            CurrentAskProfile.RetrievalLimit);
    public string SelectedAskProfileDescription =>
        AppText.Format(
            "TitleDetails.AskProfileDescription",
            AskProfileText.GetProfileSummary(CurrentAskProfile),
            CurrentAskProfile.RetrievalLimit);
    public string AskStatusText =>
        askExecutionPhase switch
        {
            AskExecutionPhase.RankingEvidence => AppText.Format("TitleDetails.AskStatusBusyRanking", CurrentAskProfile.Label),
            AskExecutionPhase.AugmentingEvidence => AppText.Format("TitleDetails.AskStatusBusyAugmenting", CurrentAskProfile.Label),
            AskExecutionPhase.SynthesizingAnswer => AppText.Format("TitleDetails.AskStatusBusySynthesizing", AskEvidence.Count, CurrentAskProfile.Label),
            _ when AskEvidence.Count == 0 => AppText.Format("TitleDetails.AskStatusReady", CurrentAskProfile.Label),
            _ => AppText.Format("TitleDetails.AskStatusPrepared", AskEvidence.Count, CurrentAskProfile.Label),
        };
    public string AskBusyTitleText =>
        askExecutionPhase switch
        {
            AskExecutionPhase.AugmentingEvidence => AppText.Get("TitleDetails.AskBusyAugmentingTitle"),
            AskExecutionPhase.SynthesizingAnswer => AppText.Get("TitleDetails.AskBusySynthesisTitle"),
            _ => AppText.Get("TitleDetails.AskBusyRankingTitle"),
        };
    public string AskBusyDetailText =>
        askExecutionPhase switch
        {
            AskExecutionPhase.AugmentingEvidence => AppText.Format("TitleDetails.AskBusyAugmentingDetail", CurrentAskProfile.Label),
            AskExecutionPhase.SynthesizingAnswer => AppText.Format(
                "TitleDetails.AskBusySynthesisDetail",
                AskEvidence.Count,
                OpenAiModels.DefaultPreferredModel,
                AskProfileText.GetReasoningEffortText(CurrentAskProfile.ReasoningEffort),
                AskProfileText.GetVerbosityText(CurrentAskProfile.TextVerbosity)),
            _ => AppText.Format("TitleDetails.AskBusyRankingDetail", CurrentAskProfile.Label),
        };
    public string AskBusyFootnoteText =>
        HasAskAnswer
            ? AppText.Get("TitleDetails.AskBusyExistingHint")
            : AppText.Get("TitleDetails.AskBusyFreshHint");
    public string AskProviderText =>
        IsAskBusy
            ? askExecutionPhase == AskExecutionPhase.AugmentingEvidence
                ? AppText.Format("TitleDetails.AskProviderAugmenting", CurrentAskProfile.Label)
                : AppText.Format("TitleDetails.AskProviderBusy", OpenAiModels.DefaultPreferredModel, CurrentAskProfile.Label)
            : string.IsNullOrWhiteSpace(AskProvider)
                ? AppText.Format("TitleDetails.AskProviderDefault", AskProfileSummaryText)
                : AskProvider.StartsWith("openai-unavailable", StringComparison.OrdinalIgnoreCase)
                    ? AppText.Format("TitleDetails.AskProviderOpenAiUnavailable", CurrentAskProfile.Label)
                    : AskProvider.StartsWith("local-evidence-fallback", StringComparison.OrdinalIgnoreCase)
                        ? AppText.Format("TitleDetails.AskProviderLocalFallback", CurrentAskProfile.Label)
                        : AppText.Format("TitleDetails.AskProviderLive", AskProvider, CurrentAskProfile.Label);
    public string AskCitationsSummary =>
        AskCitations.Count == 0
            ? AppText.Get("TitleDetails.NoCitations")
            : string.Join(" · ", AskCitations);
    public string AskPhaseChipText => askExecutionPhase switch
    {
        AskExecutionPhase.RankingEvidence => AppText.Get("TitleDetails.AskPhaseRanking"),
        AskExecutionPhase.AugmentingEvidence => AppText.Get("TitleDetails.AskPhaseAugmenting"),
        AskExecutionPhase.SynthesizingAnswer => AppText.Get("TitleDetails.AskPhaseSynthesizing"),
        _ => AppText.Get("TitleDetails.AskPhaseReady"),
    };
    public string AskModeChipText => CurrentAskProfile.Label;
    public string AskEngineChipText => BuildAskEngineChipText();
    public string AskCorpusChipText => BuildAskCorpusChipText();
    public string AskEvidenceChipText =>
        AskEvidence.Count > 0
            ? AppText.Format("TitleDetails.AskEvidenceChipLoaded", AskEvidence.Count)
            : IsAskBusy
                ? AppText.Get("TitleDetails.AskEvidenceChipPreparing")
                : AppText.Get("TitleDetails.AskEvidenceChipEmpty");
    public string AskThreadChipText =>
        AskConversation.Count == 0
            ? AppText.Get("TitleDetails.AskThreadChipNew")
            : AppText.Format("TitleDetails.AskThreadChipMessages", AskConversation.Count);
    public string AskStatusPrimaryText => AskStatusText;
    public string AskStatusDetailText => BuildAskStatusDetailText();

    public async Task LoadAsync(string titleId)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await ReloadDetailsAsync(titleId, resetAskWorkspace: true, updateStatusMessage: true);
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshTitleAsync()
    {
        if (CurrentTitleId is null)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await titleDetailsService.RefreshTitleAsync(CurrentTitleId);
            await LoadAsync(CurrentTitleId);
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task RefreshReviewsAsync()
        => RefreshReviewsQuickAsync();

    public async Task RefreshReviewsQuickAsync()
    {
        if (TryReportReviewCorpusAlreadySatisfied())
        {
            return;
        }

        await RunReviewSyncPlanAsync(
            AppText.Get("TitleDetails.RefreshReviewsQuickProgress"),
            new[] { QuickReviewRefreshOptions },
            AppText.Get("TitleDetails.RefreshReviewsQuickCompleted"));
    }

    public async Task RefreshReviewsDeepAsync()
    {
        if (TryReportReviewCorpusAlreadySatisfied())
        {
            return;
        }

        await RunReviewSyncPlanAsync(
            AppText.Get("TitleDetails.RefreshReviewsDeepProgress"),
            DeepReviewImportPlan,
            AppText.Get("TitleDetails.RefreshReviewsDeepCompleted"));
    }

    public async Task ContinueHelpfulReviewImportAsync()
    {
        if (TryReportReviewCorpusAlreadySatisfied())
        {
            return;
        }

        await RunReviewSyncPlanAsync(
            AppText.Get("TitleDetails.ContinueHelpfulProgress"),
            new[] { ContinueHelpfulReviewOptions },
            AppText.Get("TitleDetails.ContinueHelpfulCompleted"));
    }

    public async Task ImportAllReviewsAsync()
    {
        if (CurrentTitleId is null)
        {
            return;
        }

        if (TryReportReviewCorpusAlreadySatisfied())
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        var corpusChanged = false;
        try
        {
            var importedCount = Details?.Summary.ReviewCount ?? 0;
            var imdbReviewCount = Details?.Summary.ImdbReviewCount;
            var importableReviewCount = Details?.Summary.ImportableReviewCount;
            var maxPasses = ReviewCorpusState.GetRecommendedFullImportPassLimit(importedCount, imdbReviewCount, importableReviewCount, FullReviewImportOptions.MaxPages);
            var pass = 0;

            while (pass < maxPasses)
            {
                pass++;
                StatusMessage = imdbReviewCount is > 0
                    ? AppText.Format(
                        "TitleDetails.ImportAllPassProgress",
                        pass,
                        FormatCompactNumber(importedCount),
                        FormatCompactNumber(imdbReviewCount.Value))
                    : AppText.Format(
                        "TitleDetails.ImportAllPassProgressUnknown",
                        pass,
                        FormatCompactNumber(importedCount));

                await titleDetailsService.RefreshReviewsAsync(CurrentTitleId, FullReviewImportOptions);

                await ReloadDetailsAsync(CurrentTitleId, resetAskWorkspace: false, updateStatusMessage: false);
                var importedAfter = Details?.Summary.ReviewCount ?? importedCount;
                imdbReviewCount = Details?.Summary.ImdbReviewCount ?? imdbReviewCount;
                importableReviewCount = Details?.Summary.ImportableReviewCount ?? importableReviewCount;
                corpusChanged |= importedAfter > importedCount;

                if (ReviewCorpusState.IsComplete(importedAfter, imdbReviewCount, importableReviewCount))
                {
                    StatusMessage = BuildTitleImportAllCompletedMessage(importedAfter, imdbReviewCount, importableReviewCount);
                    return;
                }

                if (importedAfter <= importedCount)
                {
                    StatusMessage = imdbReviewCount is > 0
                        ? AppText.Format(
                            "TitleDetails.ImportAllNoAdditionalKnownTotal",
                            FormatCompactNumber(importedAfter),
                            FormatCompactNumber(imdbReviewCount.Value))
                        : AppText.Format("TitleDetails.ImportAllNoAdditional", FormatCompactNumber(importedAfter));
                    return;
                }

                importedCount = importedAfter;
            }

            StatusMessage = Details?.Summary.ImdbReviewCount is > 0
                ? AppText.Format(
                    "TitleDetails.ImportAllStoppedAtLimit",
                    FormatCompactNumber(Details.Summary.ReviewCount),
                    FormatCompactNumber(Details.Summary.ImdbReviewCount.Value),
                    maxPasses)
                : AppText.Format(
                    "TitleDetails.ImportAllStoppedAtLimitUnknown",
                    FormatCompactNumber(Details?.Summary.ReviewCount ?? 0),
                    maxPasses);
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            if (corpusChanged)
            {
                ResetAskWorkspace();
            }

            IsBusy = false;
        }
    }

    public async Task<DeleteLocalTitleResult?> DeleteLocalDataAsync()
    {
        if (CurrentTitleId is null)
        {
            return null;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var deletedTitleId = CurrentTitleId;
            var deletedTitleName = Details?.Summary.Title ?? Title;
            var result = await titleDetailsService.DeleteLocalDataAsync(deletedTitleId);

            if (!result.HadLocalData)
            {
                StatusMessage = AppText.Format("TitleDetails.DeleteLocalNoData", deletedTitleName);
                return result;
            }

            Details = null;
            CurrentTitleId = null;
            ReviewKeyword = null;
            Reviews.Clear();
            Title = AppText.Get("TitleDetails.ViewModelTitle");
            ResetAskWorkspace();
            StatusMessage = AppText.Format(
                "TitleDetails.DeleteLocalCompleted",
                deletedTitleName,
                ReviewCorpusState.FormatCompactNumber(result.DeletedReviewCount));
            RefreshReviewDependentProperties();
            return result;
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ApplyReviewFilterAsync(bool refreshSource = false)
    {
        if (CurrentTitleId is null)
        {
            return;
        }

        if (refreshSource || Details is null)
        {
            await LoadAsync(CurrentTitleId);
            StatusMessage = ReviewsSummaryText;
            return;
        }

        ApplyVisibleReviews();
        StatusMessage = ReviewsSummaryText;
        RefreshReviewDependentProperties();
    }

    public void StartNewAskThread()
    {
        if (IsAskBusy)
        {
            return;
        }

        ErrorMessage = null;
        ResetAskWorkspace();
        StatusMessage = AppText.Get("TitleDetails.AskThreadResetStatus");
    }

    public async Task AskAsync()
    {
        if (CurrentTitleId is null)
        {
            return;
        }

        var question = string.IsNullOrWhiteSpace(AskQuestion)
            ? BuildDefaultAskQuestion()
            : AskQuestion.Trim();
        var askProfile = CurrentAskProfile;

        IsAskBusy = true;
        SetAskExecutionPhase(AskExecutionPhase.RankingEvidence);
        ErrorMessage = null;
        StatusMessage = null;
        lastAskUsedAdditionalReviews = false;
        lastAskExtensionUnavailable = false;
        OnPropertyChanged(nameof(AskCorpusChipText));
        OnPropertyChanged(nameof(AskStatusDetailText));
        try
        {
            var evidenceResult = await retrievalService.GetContextBlocksAsync(CurrentTitleId, question, askProfile.RetrievalLimit);
            UpdateAskEvidence(evidenceResult.Blocks);

            var augmentResult = await TryAutoAugmentAskEvidenceAsync(CurrentTitleId, question, askProfile, evidenceResult);
            lastAskUsedAdditionalReviews = augmentResult.UsedAdditionalReviews;
            lastAskExtensionUnavailable = augmentResult.ExtensionUnavailable;
            OnPropertyChanged(nameof(AskCorpusChipText));
            OnPropertyChanged(nameof(AskStatusDetailText));
            SetAskExecutionPhase(AskExecutionPhase.SynthesizingAnswer);

            var response = await llmProvider.AskAsync(
                new LlmRequest(
                    question,
                    CurrentTitleId,
                    AskEvidence.ToArray(),
                    SelectedAskProfile,
                    ConversationHistory: AskConversation.Select(entry => entry.ToConversationTurn()).ToArray(),
                    PreviousProviderResponseId: lastAskProviderResponseId));
            AskQuestion = question;
            AskAnswer = response.Answer;
            AskProvider = response.Provider;
            lastAskProviderResponseId = response.ProviderResponseId;
            AskCitations.Clear();
            foreach (var citation in response.Citations.Where(value => !string.IsNullOrWhiteSpace(value)))
            {
                AskCitations.Add(citation);
            }
            AddAskConversationExchange(question, response, askProfile);
            StatusMessage = BuildAskCompletionStatus(
                askProfile.Label,
                AskEvidence.Count,
                augmentResult.UsedAdditionalReviews,
                augmentResult.ExtensionUnavailable);
            OnPropertyChanged(nameof(AskStatusText));
            OnPropertyChanged(nameof(AskProviderText));
            OnPropertyChanged(nameof(AskProfileSummaryText));
            OnPropertyChanged(nameof(HasAskAnswer));
            OnPropertyChanged(nameof(HasAskCitations));
            OnPropertyChanged(nameof(AskCitationsSummary));
            OnPropertyChanged(nameof(AskEngineChipText));
            OnPropertyChanged(nameof(AskCorpusChipText));
            OnPropertyChanged(nameof(AskStatusDetailText));
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsAskBusy = false;
            ResetAskExecutionPhase();
        }
    }

    partial void OnDetailsChanged(TitleDetails? value)
    {
        OnPropertyChanged(nameof(HasDetails));
        OnPropertyChanged(nameof(CanRunAsk));
        OnPropertyChanged(nameof(HasCompleteReviewCorpus));
        OnPropertyChanged(nameof(CanRefreshReviewCorpus));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(GenresText));
        OnPropertyChanged(nameof(ChartsText));
        OnPropertyChanged(nameof(ListsText));
        OnPropertyChanged(nameof(LanguagesText));
        OnPropertyChanged(nameof(CountriesText));
        OnPropertyChanged(nameof(DetailsSyncText));
        OnPropertyChanged(nameof(ReviewsSyncText));
        OnPropertyChanged(nameof(RatingDisplayText));
        OnPropertyChanged(nameof(VoteCountDisplayText));
        OnPropertyChanged(nameof(RuntimeDisplayText));
        OnPropertyChanged(nameof(ReleaseDisplayText));
        OnPropertyChanged(nameof(ImdbReviewCountDisplayText));
        OnPropertyChanged(nameof(ReviewCoverageDisplayText));
        OnPropertyChanged(nameof(ReviewCoveragePercentDisplayText));
        OnPropertyChanged(nameof(ReviewCoverageSummaryText));
        OnPropertyChanged(nameof(GenresLine));
        OnPropertyChanged(nameof(ChartsLine));
        OnPropertyChanged(nameof(ListsLine));
        OnPropertyChanged(nameof(LanguagesLine));
        OnPropertyChanged(nameof(CountriesLine));
        OnPropertyChanged(nameof(DetailsSyncLine));
        OnPropertyChanged(nameof(ReviewsSyncLine));
        OnPropertyChanged(nameof(AudienceSignalText));
        OnPropertyChanged(nameof(AskEvidenceBasisText));
        OnPropertyChanged(nameof(ReviewConsensusText));
        OnPropertyChanged(nameof(RatingIntelSummary));
        OnPropertyChanged(nameof(ReviewsSummaryText));
    }

    partial void OnReviewKeywordChanged(string? value)
    {
        OnPropertyChanged(nameof(ReviewsSummaryText));
    }

    partial void OnAskAnswerChanged(string? value)
    {
        OnPropertyChanged(nameof(HasAskAnswer));
        OnPropertyChanged(nameof(AskBusyFootnoteText));
        OnPropertyChanged(nameof(AskStatusPrimaryText));
    }

    partial void OnIsAskBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanRunAsk));
        OnPropertyChanged(nameof(CanRefreshReviewCorpus));
        OnPropertyChanged(nameof(AskActionButtonText));
        OnPropertyChanged(nameof(AskStatusText));
        OnPropertyChanged(nameof(AskProviderText));
        OnPropertyChanged(nameof(AskBusyTitleText));
        OnPropertyChanged(nameof(AskBusyDetailText));
        OnPropertyChanged(nameof(AskBusyFootnoteText));
        OnPropertyChanged(nameof(AskPhaseChipText));
        OnPropertyChanged(nameof(AskEngineChipText));
        OnPropertyChanged(nameof(AskCorpusChipText));
        OnPropertyChanged(nameof(AskEvidenceChipText));
        OnPropertyChanged(nameof(AskStatusPrimaryText));
        OnPropertyChanged(nameof(AskStatusDetailText));
    }

    partial void OnSelectedAskProfileChanged(AskResponseProfile value)
    {
        OnPropertyChanged(nameof(CurrentAskProfile));
        OnPropertyChanged(nameof(AskProfileSummaryText));
        OnPropertyChanged(nameof(SelectedAskProfileDescription));
        OnPropertyChanged(nameof(AskStatusText));
        OnPropertyChanged(nameof(AskProviderText));
        OnPropertyChanged(nameof(AskBusyDetailText));
        OnPropertyChanged(nameof(AskModeChipText));
        OnPropertyChanged(nameof(AskStatusPrimaryText));
        OnPropertyChanged(nameof(AskStatusDetailText));
    }

    private void ResetAskWorkspace()
    {
        ResetAskExecutionPhase();
        AskEvidence.Clear();
        AskCitations.Clear();
        AskConversation.Clear();
        AskAnswer = null;
        AskProvider = null;
        AskQuestion = BuildDefaultAskQuestion();
        lastAskProviderResponseId = null;
        lastAskUsedAdditionalReviews = false;
        lastAskExtensionUnavailable = false;
        OnPropertyChanged(nameof(AskStatusText));
        OnPropertyChanged(nameof(AskProviderText));
        OnPropertyChanged(nameof(AskProfileSummaryText));
        OnPropertyChanged(nameof(SelectedAskProfileDescription));
        OnPropertyChanged(nameof(HasAskAnswer));
        OnPropertyChanged(nameof(HasAskCitations));
        OnPropertyChanged(nameof(AskCitationsSummary));
        OnPropertyChanged(nameof(AskBusyFootnoteText));
        OnPropertyChanged(nameof(AskPhaseChipText));
        OnPropertyChanged(nameof(AskEngineChipText));
        OnPropertyChanged(nameof(AskCorpusChipText));
        OnPropertyChanged(nameof(AskEvidenceChipText));
        OnPropertyChanged(nameof(AskThreadChipText));
        OnPropertyChanged(nameof(AskStatusPrimaryText));
        OnPropertyChanged(nameof(AskStatusDetailText));
        OnPropertyChanged(nameof(HasAskConversation));
    }

    private void RefreshReviewDependentProperties()
    {
        OnPropertyChanged(nameof(ReviewsSummaryText));
        OnPropertyChanged(nameof(ImportedReviewAverageDisplayText));
        OnPropertyChanged(nameof(ImportedHelpfulnessDisplayText));
        OnPropertyChanged(nameof(ImdbReviewCountDisplayText));
        OnPropertyChanged(nameof(HasCompleteReviewCorpus));
        OnPropertyChanged(nameof(CanRefreshReviewCorpus));
        OnPropertyChanged(nameof(ReviewCoverageDisplayText));
        OnPropertyChanged(nameof(ReviewCoveragePercentDisplayText));
        OnPropertyChanged(nameof(ReviewCoverageSummaryText));
        OnPropertyChanged(nameof(ReviewSignalText));
        OnPropertyChanged(nameof(ReviewConsensusText));
        OnPropertyChanged(nameof(RatingIntelSummary));
        OnPropertyChanged(nameof(TopReviewHeadline));
        OnPropertyChanged(nameof(TopReviewExcerpt));
        OnPropertyChanged(nameof(TopReviewMetaText));
        OnPropertyChanged(nameof(AskEvidenceBasisText));
        OnPropertyChanged(nameof(AskProfileSummaryText));
    }

    private string BuildReviewConsensusText()
    {
        if (Details is null)
        {
            return string.Empty;
        }

        var aggregateRating = Details.Summary.Rating;
        var importedAverage = TryGetAverageAuthorRating();
        if (aggregateRating is null && importedAverage is null)
        {
            return AppText.Get("TitleDetails.ConsensusNoSignal");
        }

        if (aggregateRating is not null && importedAverage is null)
        {
            return AppText.Format("TitleDetails.ConsensusAggregateOnly", aggregateRating);
        }

        if (aggregateRating is null && importedAverage is not null)
        {
            return AppText.Format("TitleDetails.ConsensusImportedOnly", importedAverage);
        }

        var delta = importedAverage!.Value - aggregateRating!.Value;
        var alignmentText = Math.Abs(delta) switch
        {
            < 0.5 => AppText.Get("TitleDetails.ConsensusAligned"),
            < 1.5 when delta > 0 => AppText.Get("TitleDetails.ConsensusSlightlyPositive"),
            < 1.5 => AppText.Get("TitleDetails.ConsensusSlightlyCritical"),
            _ when delta > 0 => AppText.Get("TitleDetails.ConsensusMateriallyPositive"),
            _ => AppText.Get("TitleDetails.ConsensusMateriallyCritical"),
        };

        return AppText.Format("TitleDetails.ConsensusBoth", aggregateRating, importedAverage, alignmentText);
    }

    private double? TryGetAverageAuthorRating()
    {
        var ratings = GetImportedReviews()
            .Where(review => review.AuthorRating.HasValue)
            .Select(review => review.AuthorRating!.Value)
            .ToArray();

        return ratings.Length == 0 ? null : ratings.Average();
    }

    private void ApplyVisibleReviews()
    {
        Reviews.Clear();
        foreach (var review in GetVisibleReviews())
        {
            Reviews.Add(review);
        }
    }

    private IReadOnlyList<ReviewSummary> GetVisibleReviews()
    {
        var importedReviews = GetImportedReviews();
        if (importedReviews.Count == 0)
        {
            return Array.Empty<ReviewSummary>();
        }

        var keywordTokens = BuildReviewFilterTokens(ReviewKeyword);
        if (keywordTokens.Length == 0)
        {
            return importedReviews;
        }

        return importedReviews
            .Where(review =>
            {
                var haystack = $"{review.Summary} {review.ReviewText}".ToLowerInvariant();
                return keywordTokens.All(token => haystack.Contains(token, StringComparison.Ordinal));
            })
            .ToArray();
    }

    private IReadOnlyList<ReviewSummary> GetImportedReviews()
        => Details?.Reviews ?? Array.Empty<ReviewSummary>();

    private async Task ReloadDetailsAsync(string titleId, bool resetAskWorkspace, bool updateStatusMessage)
    {
        CurrentTitleId = titleId;
        Details = await titleDetailsService.GetAsync(titleId, SelectedReviewSort, reviewKeyword: null);
        Title = Details?.Summary.Title ?? AppText.Get("TitleDetails.ViewModelTitle");
        ApplyVisibleReviews();

        if (resetAskWorkspace)
        {
            ResetAskWorkspace();
        }

        if (updateStatusMessage)
        {
            StatusMessage = Details is null
                ? AppText.Get("TitleDetails.NoLocalDetailsAvailable")
                : AppText.Format("TitleDetails.ImportedReviewsLoaded", GetImportedReviews().Count);
        }

        RefreshReviewDependentProperties();
    }

    private void UpdateAskEvidence(IReadOnlyList<RetrievalContextBlock> blocks)
    {
        AskEvidence.Clear();
        foreach (var block in blocks)
        {
            AskEvidence.Add(block);
        }

        OnPropertyChanged(nameof(AskStatusText));
        OnPropertyChanged(nameof(AskBusyDetailText));
        OnPropertyChanged(nameof(AskEvidenceChipText));
        OnPropertyChanged(nameof(AskStatusPrimaryText));
        OnPropertyChanged(nameof(AskStatusDetailText));
    }

    private void SetAskExecutionPhase(AskExecutionPhase phase)
    {
        if (askExecutionPhase == phase)
        {
            return;
        }

        askExecutionPhase = phase;
        OnPropertyChanged(nameof(AskStatusText));
        OnPropertyChanged(nameof(AskProviderText));
        OnPropertyChanged(nameof(AskBusyTitleText));
        OnPropertyChanged(nameof(AskBusyDetailText));
        OnPropertyChanged(nameof(AskPhaseChipText));
        OnPropertyChanged(nameof(AskCorpusChipText));
        OnPropertyChanged(nameof(AskStatusPrimaryText));
        OnPropertyChanged(nameof(AskStatusDetailText));
    }

    private void ResetAskExecutionPhase()
    {
        if (askExecutionPhase == AskExecutionPhase.Idle)
        {
            return;
        }

        askExecutionPhase = AskExecutionPhase.Idle;
        OnPropertyChanged(nameof(AskStatusText));
        OnPropertyChanged(nameof(AskProviderText));
        OnPropertyChanged(nameof(AskBusyTitleText));
        OnPropertyChanged(nameof(AskBusyDetailText));
        OnPropertyChanged(nameof(AskPhaseChipText));
        OnPropertyChanged(nameof(AskCorpusChipText));
        OnPropertyChanged(nameof(AskStatusPrimaryText));
        OnPropertyChanged(nameof(AskStatusDetailText));
    }

    private async Task<AskAugmentAttemptResult> TryAutoAugmentAskEvidenceAsync(
        string titleId,
        string question,
        AskProfileDefinition askProfile,
        RetrievalContextResult initialContext)
    {
        var reviewPlan = GetAskAutoAugmentPlan(askProfile, initialContext);
        if (reviewPlan.Count == 0)
        {
            return new AskAugmentAttemptResult(UsedAdditionalReviews: false, ExtensionUnavailable: false);
        }

        SetAskExecutionPhase(AskExecutionPhase.AugmentingEvidence);
        try
        {
            foreach (var options in reviewPlan)
            {
                await titleDetailsService.RefreshReviewsAsync(titleId, options);
            }

            await ReloadDetailsAsync(titleId, resetAskWorkspace: false, updateStatusMessage: false);
            SetAskExecutionPhase(AskExecutionPhase.RankingEvidence);

            var augmentedContext = await retrievalService.GetContextBlocksAsync(titleId, question, askProfile.RetrievalLimit);
            if (augmentedContext.Blocks.Count > 0)
            {
                UpdateAskEvidence(augmentedContext.Blocks);
                return new AskAugmentAttemptResult(UsedAdditionalReviews: true, ExtensionUnavailable: false);
            }
        }
        catch (Exception) // noqa: BLE001
        {
            // Best effort only: if review augmentation fails, Ask still answers from the existing local evidence pack.
        }

        SetAskExecutionPhase(AskExecutionPhase.RankingEvidence);
        UpdateAskEvidence(initialContext.Blocks);
        return new AskAugmentAttemptResult(UsedAdditionalReviews: false, ExtensionUnavailable: true);
    }

    private static IReadOnlyList<ReviewSyncOptions> GetAskAutoAugmentPlan(
        AskProfileDefinition askProfile,
        RetrievalContextResult context)
    {
        if (!ShouldAutoAugmentAskEvidence(askProfile, context))
        {
            return Array.Empty<ReviewSyncOptions>();
        }

        return askProfile.Profile switch
        {
            AskResponseProfile.Deep => DeepAskAutoAugmentPlan,
            AskResponseProfile.Balanced => BalancedAskAutoAugmentPlan,
            _ => Array.Empty<ReviewSyncOptions>(),
        };
    }

    private static bool ShouldAutoAugmentAskEvidence(
        AskProfileDefinition askProfile,
        RetrievalContextResult context)
    {
        if (!context.NeedsFocusedEvidence || !HasRoomToExpandReviewCorpus(context))
        {
            return false;
        }

        return askProfile.Profile switch
        {
            AskResponseProfile.Fast => false,
            AskResponseProfile.Balanced => context.DirectFocusedMatchCount < AskAutoAugmentBalancedDirectMatchThreshold &&
                                           !IsDirectionalOrBroaderCorpus(context),
            AskResponseProfile.Deep => context.DirectFocusedMatchCount < AskAutoAugmentDeepDirectMatchThreshold,
            _ => false,
        };
    }

    private static bool HasRoomToExpandReviewCorpus(RetrievalContextResult context)
    {
        if (context.ImdbReviewCount is int imdbReviewCount)
        {
            if (imdbReviewCount <= 0 || ReviewCorpusState.IsComplete(context.ImportedReviewCount, imdbReviewCount, context.ImportableReviewCount))
            {
                return false;
            }

            var coverageRatio = GetImportedCoverageRatio(context);
            return context.ImportedReviewCount < AskAutoAugmentBroadReviewThreshold ||
                   coverageRatio < AskAutoAugmentBroadCoverageRatio;
        }

        return context.ImportedReviewCount < AskAutoAugmentStrongReviewThreshold;
    }

    private static bool IsDirectionalOrBroaderCorpus(RetrievalContextResult context)
    {
        if (context.ImportedReviewCount >= AskAutoAugmentStrongReviewThreshold)
        {
            return true;
        }

        return context.ImdbReviewCount is > 0 &&
               GetImportedCoverageRatio(context) >= AskAutoAugmentDirectionalCoverageRatio;
    }

    private static double GetImportedCoverageRatio(RetrievalContextResult context)
        => context.ImdbReviewCount is > 0 && context.ImportedReviewCount > 0
            ? context.ImportedReviewCount / (double)context.ImdbReviewCount.Value
            : 0d;

    private string BuildAskEngineChipText()
    {
        if (IsAskBusy || string.IsNullOrWhiteSpace(AskProvider))
        {
            return OpenAiModels.DefaultPreferredModel;
        }

        return AskProvider.StartsWith("openai-unavailable", StringComparison.OrdinalIgnoreCase) ||
               AskProvider.StartsWith("local-evidence-fallback", StringComparison.OrdinalIgnoreCase)
            ? AppText.Get("TitleDetails.AskEngineLocalFallback")
            : OpenAiModels.DefaultPreferredModel;
    }

    private string BuildAskCorpusChipText()
    {
        if (askExecutionPhase == AskExecutionPhase.AugmentingEvidence)
        {
            return AppText.Get("TitleDetails.AskCorpusExtending");
        }

        if (lastAskUsedAdditionalReviews)
        {
            return AppText.Get("TitleDetails.AskCorpusExtended");
        }

        if (lastAskExtensionUnavailable)
        {
            return AppText.Get("TitleDetails.AskCorpusKept");
        }

        return AppText.Get("TitleDetails.AskCorpusLocal");
    }

    private string BuildAskStatusDetailText()
    {
        if (IsAskBusy)
        {
            return AskBusyDetailText;
        }

        if (lastAskExtensionUnavailable)
        {
            return AppText.Get("TitleDetails.AskRuntimeAugmentFallback");
        }

        if (string.IsNullOrWhiteSpace(AskProvider))
        {
            return AppText.Get("TitleDetails.AskRuntimeReady");
        }

        return AskProvider.StartsWith("openai-unavailable", StringComparison.OrdinalIgnoreCase) ||
               AskProvider.StartsWith("local-evidence-fallback", StringComparison.OrdinalIgnoreCase)
            ? AppText.Get("TitleDetails.AskRuntimeFallback")
            : lastAskUsedAdditionalReviews
                ? AppText.Get("TitleDetails.AskRuntimeExtendedCorpus")
                : AppText.Get("TitleDetails.AskRuntimeLocalCorpus");
    }

    private void AddAskConversationExchange(string question, LlmResponse response, AskProfileDefinition askProfile)
    {
        AskConversation.Add(new AskConversationEntry(LlmConversationRole.User, question));
        AskConversation.Add(
            new AskConversationEntry(
                LlmConversationRole.Assistant,
                response.Answer,
                response.Citations,
                response.Provider,
                BuildAskAssistantMeta(askProfile, response.Provider)));
        OnAskConversationChanged();
    }

    private void OnAskConversationChanged()
    {
        OnPropertyChanged(nameof(HasAskConversation));
        OnPropertyChanged(nameof(AskThreadChipText));
    }

    private static string BuildAskAssistantMeta(AskProfileDefinition askProfile, string provider)
    {
        return provider.StartsWith("openai-unavailable", StringComparison.OrdinalIgnoreCase) ||
               provider.StartsWith("local-evidence-fallback", StringComparison.OrdinalIgnoreCase)
            ? AppText.Format("TitleDetails.AskAssistantMetaFallback", askProfile.Label)
            : AppText.Format("TitleDetails.AskAssistantMetaLive", askProfile.Label, OpenAiModels.DefaultPreferredModel);
    }

    private static string BuildAskCompletionStatus(
        string askProfileLabel,
        int evidenceCount,
        bool usedAdditionalReviews,
        bool extensionUnavailable)
    {
        if (usedAdditionalReviews)
        {
            return AppText.Format("TitleDetails.AskCompletedAugmented", askProfileLabel, evidenceCount);
        }

        if (extensionUnavailable)
        {
            return AppText.Format("TitleDetails.AskCompletedAugmentFallback", askProfileLabel, evidenceCount);
        }

        return AppText.Format("TitleDetails.AskCompleted", askProfileLabel, evidenceCount);
    }

    private bool TryReportReviewCorpusAlreadySatisfied()
    {
        if (Details is null)
        {
            return false;
        }

        var imdbReviewCount = Details.Summary.ImdbReviewCount;
        if (ReviewCorpusState.HasNoImdbReviews(imdbReviewCount))
        {
            ErrorMessage = null;
            StatusMessage = AppText.Get("TitleDetails.ImportNoImdbReviews");
            return true;
        }

        if (!ReviewCorpusState.IsComplete(Details.Summary.ReviewCount, imdbReviewCount, Details.Summary.ImportableReviewCount))
        {
            return false;
        }

        ErrorMessage = null;
        StatusMessage = BuildTitleAlreadyCompleteMessage(Details.Summary.ReviewCount, imdbReviewCount, Details.Summary.ImportableReviewCount);
        return true;
    }

    private static string BuildTitleImportAllCompletedMessage(
        int importedCount,
        int? imdbReviewCount,
        int? importableReviewCount)
    {
        if (ReviewCorpusState.IsAccessibleFeedExhausted(importedCount, imdbReviewCount, importableReviewCount) &&
            imdbReviewCount is int knownImdbReviewCount)
        {
            return AppText.Format(
                "TitleDetails.ImportAllCompletedAccessible",
                FormatCompactNumber(importedCount),
                FormatCompactNumber(knownImdbReviewCount));
        }

        var completionCount = ReviewCorpusState.GetCompletionDisplayCount(importedCount, imdbReviewCount, importableReviewCount);
        return AppText.Format("TitleDetails.ImportAllCompleted", FormatCompactNumber(completionCount));
    }

    private static string BuildTitleAlreadyCompleteMessage(
        int importedCount,
        int? imdbReviewCount,
        int? importableReviewCount)
    {
        if (ReviewCorpusState.IsAccessibleFeedExhausted(importedCount, imdbReviewCount, importableReviewCount) &&
            imdbReviewCount is int knownImdbReviewCount)
        {
            return AppText.Format(
                "TitleDetails.ImportAlreadyCompleteAccessible",
                FormatCompactNumber(importedCount),
                FormatCompactNumber(knownImdbReviewCount));
        }

        var completionCount = ReviewCorpusState.GetCompletionDisplayCount(importedCount, imdbReviewCount, importableReviewCount);
        return AppText.Format("TitleDetails.ImportAlreadyComplete", FormatCompactNumber(completionCount));
    }

    private async Task RunReviewSyncPlanAsync(
        string progressMessage,
        IReadOnlyList<ReviewSyncOptions> reviewPlan,
        string completionMessage)
    {
        if (CurrentTitleId is null)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            StatusMessage = progressMessage;
            foreach (var options in reviewPlan)
            {
                await titleDetailsService.RefreshReviewsAsync(CurrentTitleId, options);
            }

            await LoadAsync(CurrentTitleId);
            StatusMessage = completionMessage;
        }
        catch (Exception ex) // noqa: BLE001
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string BuildReviewCoverageSummary()
    {
        if (Details is null)
        {
            return AppText.Get("TitleDetails.NoReviewCorpus");
        }

        var importedCount = Details.Summary.ReviewCount;
        if (ReviewCorpusState.HasNoImdbReviews(Details.Summary.ImdbReviewCount))
        {
            return AppText.Get("TitleDetails.CoverageNoImdbReviews");
        }

        if (Details.Summary.ImdbReviewCount is > 0)
        {
            if (importedCount <= 0)
            {
                return AppText.Format("TitleDetails.CoverageNoneImported", FormatCompactNumber(Details.Summary.ImdbReviewCount.Value));
            }

            if (ReviewCorpusState.IsAccessibleFeedExhausted(importedCount, Details.Summary.ImdbReviewCount, Details.Summary.ImportableReviewCount))
            {
                return AppText.Format(
                    "TitleDetails.CoverageAccessibleComplete",
                    FormatCompactNumber(importedCount),
                    FormatCompactNumber(Details.Summary.ImdbReviewCount.Value));
            }

            if (ReviewCorpusState.IsComplete(importedCount, Details.Summary.ImdbReviewCount, Details.Summary.ImportableReviewCount))
            {
                return AppText.Format(
                    "TitleDetails.CoverageComplete",
                    FormatCompactNumber(ReviewCorpusState.GetCompletionDisplayCount(importedCount, Details.Summary.ImdbReviewCount, Details.Summary.ImportableReviewCount)));
            }

            return AppText.Format("TitleDetails.CoverageImported", FormatCompactNumber(importedCount), FormatCompactNumber(Details.Summary.ImdbReviewCount.Value), ReviewCoveragePercentDisplayText);
        }

        return importedCount > 0
            ? AppText.Format("TitleDetails.CoverageLocalOnly", FormatCompactNumber(importedCount))
            : AppText.Get("TitleDetails.NoReviewCorpus");
    }

    private string BuildReviewsSummaryText()
    {
        if (Details is null)
        {
            return AppText.Get("TitleDetails.NoImportedReviews");
        }

        var shownCount = Reviews.Count;
        var importedCount = Details.Summary.ReviewCount;
        var builder = new StringBuilder();
        builder.Append(AppText.Format("TitleDetails.ReviewsSummaryShowing", shownCount));

        if (ReviewCorpusState.HasNoImdbReviews(Details.Summary.ImdbReviewCount))
        {
            builder.Append(AppText.Get("TitleDetails.ReviewsSummaryNoImdbReviews"));
            builder.Append('.');
            return builder.ToString();
        }

        if (!string.IsNullOrWhiteSpace(ReviewKeyword))
        {
            builder.Append(AppText.Format("TitleDetails.ReviewsSummaryMatching", ReviewKeyword));
        }

        if (ReviewCorpusState.IsAccessibleFeedExhausted(importedCount, Details.Summary.ImdbReviewCount, Details.Summary.ImportableReviewCount))
        {
            builder.Append(
                AppText.Format(
                    "TitleDetails.ReviewsSummaryAllAccessibleImportedOutOfImdb",
                    FormatCompactNumber(importedCount),
                    FormatCompactNumber(Details.Summary.ImdbReviewCount!.Value)));
            builder.Append('.');
            return builder.ToString();
        }

        if (ReviewCorpusState.IsComplete(importedCount, Details.Summary.ImdbReviewCount, Details.Summary.ImportableReviewCount))
        {
            builder.Append(AppText.Format("TitleDetails.ReviewsSummaryAllImported", FormatCompactNumber(importedCount)));
        }
        else if (importedCount > 0)
        {
            builder.Append(AppText.Format("TitleDetails.ReviewsSummaryFromImported", FormatCompactNumber(importedCount)));
        }

        if (Details.Summary.ImdbReviewCount is > 0)
        {
            builder.Append(AppText.Format("TitleDetails.ReviewsSummaryOutOfImdb", FormatCompactNumber(Details.Summary.ImdbReviewCount.Value)));
        }

        builder.Append('.');
        return builder.ToString();
    }

    private string BuildAskEvidenceBasisText()
    {
        if (Details is null)
        {
            return AppText.Get("TitleDetails.AskEvidenceBasisNoDetails");
        }

        var builder = new StringBuilder();
        builder.Append(AppText.Get("TitleDetails.AskEvidenceBasisPrefix"));
        builder.Append(BuildReviewCoverageSummary());
        builder.Append(' ');
        builder.Append(ReviewSignalText);
        return builder.ToString().Trim();
    }

    private string BuildDefaultAskQuestion()
    {
        var title = Details?.Summary.Title ?? AppText.Get("TitleDetails.ThisTitleFallback");
        return AppText.Format("TitleDetails.PresetDefault", title);
    }

    private static string[] BuildReviewFilterTokens(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        return value
            .Split(new[] { ' ', '\r', '\n', '\t', ',', '.', ';', ':', '?', '!' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(token => token.ToLowerInvariant())
            .Where(token => token.Length >= 2)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static string FormatCompactNumber(int value)
    {
        return value switch
        {
            >= 1_000_000_000 => $"{value / 1_000_000_000d:0.#}B",
            >= 1_000_000 => $"{value / 1_000_000d:0.#}M",
            >= 1_000 => $"{value / 1_000d:0.#}K",
            _ => value.ToString(CultureInfo.InvariantCulture),
        };
    }

    private sealed record AskAugmentAttemptResult(
        bool UsedAdditionalReviews,
        bool ExtensionUnavailable);
}
