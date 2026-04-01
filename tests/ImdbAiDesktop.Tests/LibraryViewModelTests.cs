using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Tests.TestSupport;
using ImdbAiDesktop.ViewModels;

namespace ImdbAiDesktop.Tests;

public sealed class LibraryViewModelTests
{
    [Fact]
    public async Task SearchAsync_in_discover_mode_filters_out_people_results()
    {
        using var culture = new CultureScope("en-US");
        var searchService = new FakeSearchService
        {
            DiscoverResults = new[]
            {
                new DiscoverResult("tt0133093", "The Matrix", "Title", 1999, "Neo discovers the truth.", 1, null, false),
                new DiscoverResult("nm0000206", "Keanu Reeves", "Person", null, "Actor", 2, null, false),
            },
        };
        var titleDetailsService = new FakeTitleDetailsService();
        var viewModel = new LibraryViewModel(searchService, titleDetailsService)
        {
            SearchText = "matrix",
            SelectedSearchMode = SearchMode.Discover,
        };

        await viewModel.SearchAsync();

        var result = Assert.Single(viewModel.Results);
        Assert.Equal("tt0133093", result.Id);
        Assert.Equal("The Matrix", result.Name);
        Assert.Equal(AppText.Format("Library.DiscoverResultsCount", 1), viewModel.StatusMessage);
    }

    [Fact]
    public async Task SearchAsync_in_library_mode_maps_review_counts_and_marks_results_as_local()
    {
        using var culture = new CultureScope("en-US");
        var searchService = new FakeSearchService
        {
            LibraryResults = new LibrarySearchResult(
                new[]
                {
                    new TitleSummary(
                        "tt0111161",
                        "The Shawshank Redemption",
                        null,
                        "movie",
                        1994,
                        9.3,
                        2800000,
                        2,
                        1_450,
                        new[] { "Drama" },
                        "Hope inside prison walls.",
                        null,
                        new[] { "top" },
                        null,
                        null),
                },
                1),
        };
        var viewModel = new LibraryViewModel(searchService, new FakeTitleDetailsService())
        {
            SearchText = "hope",
            SelectedSearchMode = SearchMode.Library,
        };

        await viewModel.SearchAsync();

        var result = Assert.Single(viewModel.Results);
        Assert.True(result.IsInLibrary);
        Assert.True(result.CanOpenLocalDetails);
        Assert.Equal(2, result.ReviewCount);
        Assert.Equal(AppText.Format("Library.LocalResultsCount", 1), viewModel.StatusMessage);
    }

    [Fact]
    public async Task SearchAsync_in_discover_mode_uses_advanced_search_when_filters_are_present()
    {
        using var culture = new CultureScope("en-US");
        var searchService = new FakeSearchService
        {
            AdvancedResults = new[]
            {
                new DiscoverResult(
                    Id: "tt0133093",
                    Name: "The Matrix",
                    ResultType: "Title",
                    Year: 1999,
                    Description: "Neo discovers the truth.",
                    Rank: 1,
                    ImageUrl: null,
                    IsInLibrary: false,
                    Rating: 8.7,
                    VoteCount: 2_200_000,
                    ReviewCount: 0,
                    ImdbReviewCount: 1_200,
                    Charts: new[] { "top" },
                    Genres: new[] { "Action", "Sci-Fi" }),
            },
        };
        var viewModel = new LibraryViewModel(searchService, new FakeTitleDetailsService())
        {
            SearchText = "matrix",
            SelectedSearchMode = SearchMode.Discover,
            Genre = "Sci-Fi",
            Chart = "top",
            MinYearText = "1990",
            MaxRatingText = "9.5",
        };

        await viewModel.SearchAsync();

        Assert.NotNull(searchService.LastAdvancedOptions);
        Assert.Null(searchService.LastDiscoverQuery);
        Assert.Equal("Sci-Fi", searchService.LastAdvancedOptions!.Genre);
        Assert.Equal("top", searchService.LastAdvancedOptions.Chart);
        Assert.Equal(1990, searchService.LastAdvancedOptions.MinYear);
        Assert.Equal(9.5, searchService.LastAdvancedOptions.MaxRating);
        var result = Assert.Single(viewModel.Results);
        Assert.Equal("8.7", result.RatingMetricText.Replace(',', '.'));
        Assert.Equal(CatalogText.GetChartLabel("top"), result.ChartLine);
        Assert.Equal(CatalogText.JoinGenreLabels(new[] { "Action", "Sci-Fi" }), result.GenresLine);
    }

    [Fact]
    public async Task SearchAsync_in_library_mode_forwards_separate_review_keyword_filter()
    {
        using var culture = new CultureScope("en-US");
        var searchService = new FakeSearchService
        {
            LibraryResults = new LibrarySearchResult(Array.Empty<TitleSummary>(), 0),
        };
        var viewModel = new LibraryViewModel(searchService, new FakeTitleDetailsService())
        {
            SearchText = "matrix",
            ReviewKeywordText = "simulation",
            SelectedSearchMode = SearchMode.Library,
        };

        await viewModel.SearchAsync();

        Assert.NotNull(searchService.LastLibraryQuery);
        Assert.Equal("matrix", searchService.LastLibraryQuery!.Query);
        Assert.Equal("simulation", searchService.LastLibraryQuery.ReviewKeyword);
    }

    [Fact]
    public async Task ImportDeepAsync_uses_safe_helpfulness_only_review_plan()
    {
        using var culture = new CultureScope("en-US");
        var titleDetailsService = new FakeTitleDetailsService
        {
            Details = new TitleDetails(
                Summary: new TitleSummary(
                    "tt0144084",
                    "American Psycho",
                    null,
                    "movie",
                    2000,
                    7.6,
                    820_000,
                    180,
                    3_100,
                    new[] { "Drama", "Thriller" },
                    "Status, satire, and violence collide.",
                    null,
                    Array.Empty<string>(),
                    null,
                    null),
                ReleaseDate: "2000-04-14",
                RuntimeMinutes: 102,
                Certificate: "R",
                ProductionStage: "Released",
                LatestTrailerId: null,
                Languages: new[] { "English" },
                Countries: new[] { "United States" },
                Lists: Array.Empty<ListMembership>(),
                Reviews: Array.Empty<ReviewSummary>(),
                RawJson: "{}"),
        };
        var viewModel = new LibraryViewModel(new FakeSearchService(), titleDetailsService);

        await viewModel.ImportDeepAsync(
            new SearchResultItem
            {
                Id = "tt0144084",
                Name = "American Psycho",
            });

        Assert.Equal(new[] { "tt0144084" }, titleDetailsService.RefreshedTitleIds);
        var refreshRequest = Assert.Single(titleDetailsService.RefreshedReviews);
        Assert.Equal("tt0144084", refreshRequest.TitleId);
        Assert.Equal(8, refreshRequest.Options.MaxPages);
        Assert.Equal("HELPFULNESS_SCORE", refreshRequest.Options.SortBy);
        Assert.Equal("DESC", refreshRequest.Options.SortOrder);
        Assert.True(refreshRequest.Options.Resume);
        Assert.True(refreshRequest.Options.MergeExisting);
    }

    [Fact]
    public async Task ImportAllAsync_imports_until_known_imdb_total_is_reached()
    {
        using var culture = new CultureScope("en-US");
        var progression = new Queue<TitleDetails>(
        [
            new TitleDetails(
                Summary: new TitleSummary(
                    "tt38268282",
                    "Steel Ball Run",
                    null,
                    "tvSeries",
                    2025,
                    8.9,
                    12_000,
                    210,
                    420,
                    new[] { "Adventure" },
                    "Steel Ball Run races westward.",
                    null,
                    Array.Empty<string>(),
                    null,
                    null),
                ReleaseDate: null,
                RuntimeMinutes: null,
                Certificate: null,
                ProductionStage: null,
                LatestTrailerId: null,
                Languages: Array.Empty<string>(),
                Countries: Array.Empty<string>(),
                Lists: Array.Empty<ListMembership>(),
                Reviews: Array.Empty<ReviewSummary>(),
                RawJson: "{}"),
            new TitleDetails(
                Summary: new TitleSummary(
                    "tt38268282",
                    "Steel Ball Run",
                    null,
                    "tvSeries",
                    2025,
                    8.9,
                    12_000,
                    420,
                    420,
                    new[] { "Adventure" },
                    "Steel Ball Run races westward.",
                    null,
                    Array.Empty<string>(),
                    null,
                    null),
                ReleaseDate: null,
                RuntimeMinutes: null,
                Certificate: null,
                ProductionStage: null,
                LatestTrailerId: null,
                Languages: Array.Empty<string>(),
                Countries: Array.Empty<string>(),
                Lists: Array.Empty<ListMembership>(),
                Reviews: Array.Empty<ReviewSummary>(),
                RawJson: "{}"),
        ]);
        var titleDetailsService = new FakeTitleDetailsService
        {
            Details = new TitleDetails(
                Summary: new TitleSummary(
                    "tt38268282",
                    "Steel Ball Run",
                    null,
                    "tvSeries",
                    2025,
                    8.9,
                    12_000,
                    60,
                    420,
                    new[] { "Adventure" },
                    "Steel Ball Run races westward.",
                    null,
                    Array.Empty<string>(),
                    null,
                    null),
                ReleaseDate: null,
                RuntimeMinutes: null,
                Certificate: null,
                ProductionStage: null,
                LatestTrailerId: null,
                Languages: Array.Empty<string>(),
                Countries: Array.Empty<string>(),
                Lists: Array.Empty<ListMembership>(),
                Reviews: Array.Empty<ReviewSummary>(),
                RawJson: "{}"),
        };
        titleDetailsService.RefreshReviewsCallback = (_, _, _) =>
        {
            if (progression.Count > 0)
            {
                titleDetailsService.Details = progression.Dequeue();
            }

            return Task.CompletedTask;
        };

        var viewModel = new LibraryViewModel(new FakeSearchService(), titleDetailsService);
        var item = new SearchResultItem
        {
            Id = "tt38268282",
            Name = "Steel Ball Run",
        };

        await viewModel.ImportAllAsync(item);

        Assert.Equal(new[] { "tt38268282" }, titleDetailsService.RefreshedTitleIds);
        Assert.Equal(2, titleDetailsService.RefreshedReviews.Count);
        Assert.All(
            titleDetailsService.RefreshedReviews,
            refreshRequest =>
            {
                Assert.Equal(8, refreshRequest.Options.MaxPages);
                Assert.Equal("HELPFULNESS_SCORE", refreshRequest.Options.SortBy);
                Assert.Equal("DESC", refreshRequest.Options.SortOrder);
                Assert.True(refreshRequest.Options.Resume);
                Assert.True(refreshRequest.Options.MergeExisting);
            });
        Assert.True(item.IsInLibrary);
        Assert.Equal(420, item.ReviewCount);
        Assert.Equal(AppText.Format("Library.ImportAllCompleted", "Steel Ball Run", "420"), viewModel.StatusMessage);
    }

    [Fact]
    public async Task RemoveLocalDataAsync_in_discover_mode_clears_local_state_on_item()
    {
        using var culture = new CultureScope("en-US");
        var titleDetailsService = new FakeTitleDetailsService
        {
            DeleteLocalResult = new DeleteLocalTitleResult(true, 18, 0, 0),
        };
        var viewModel = new LibraryViewModel(new FakeSearchService(), titleDetailsService)
        {
            SelectedSearchMode = SearchMode.Discover,
        };
        var item = new SearchResultItem
        {
            Id = "tt0144084",
            Name = "American Psycho",
            IsInLibrary = true,
            ReviewCount = 18,
            ImdbReviewCount = 240,
        };

        await viewModel.RemoveLocalDataAsync(item);

        Assert.Equal(new[] { "tt0144084" }, titleDetailsService.DeletedTitleIds);
        Assert.False(item.IsInLibrary);
        Assert.Equal(0, item.ReviewCount);
        Assert.Equal(
            AppText.Format("Library.RemoveLocalCompleted", "American Psycho", "18"),
            viewModel.StatusMessage);
    }

    [Fact]
    public void SearchResultItem_when_review_corpus_is_complete_uses_complete_copy()
    {
        using var culture = new CultureScope("en-US");
        var item = new SearchResultItem
        {
            Id = "tt38268282",
            Name = "Steel Ball Run",
            IsInLibrary = true,
            ReviewCount = 420,
            ImdbReviewCount = 420,
        };

        Assert.Equal("420/420", item.ReviewsMetricText);
        Assert.Equal(AppText.Format("Library.ReviewMetricCoverageDetailComplete", "420"), item.ReviewMetricDetailText);
        Assert.Contains(AppText.Format("Library.ReviewSubtitleComplete", "420"), item.Subtitle);
    }

    [Fact]
    public void SearchResultItem_when_accessible_feed_is_exhausted_uses_accessible_copy()
    {
        using var culture = new CultureScope("en-US");
        var item = new SearchResultItem
        {
            Id = "tt38268282",
            Name = "Steel Ball Run",
            IsInLibrary = true,
            ReviewCount = 627,
            ImdbReviewCount = 628,
            ImportableReviewCount = 627,
        };

        Assert.Equal("627", item.ReviewsMetricText);
        Assert.Equal("100.0%", item.ReviewCoveragePercentText);
        Assert.Equal(
            AppText.Format("Library.ReviewMetricCoverageDetailAccessible", "627", "628"),
            item.ReviewMetricDetailText);
        Assert.Contains(AppText.Format("Library.ReviewSubtitleAccessible", "627", "628"), item.Subtitle);
    }
}
