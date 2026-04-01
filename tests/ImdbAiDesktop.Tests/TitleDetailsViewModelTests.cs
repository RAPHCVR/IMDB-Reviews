using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Tests.TestSupport;
using ImdbAiDesktop.ViewModels;

namespace ImdbAiDesktop.Tests;

public sealed class TitleDetailsViewModelTests
{
    [Fact]
    public async Task LoadAsync_populates_computed_fields_reviews_and_default_question()
    {
        using var culture = new CultureScope("en-US");
        var now = DateTimeOffset.UtcNow;
        var details = new TitleDetails(
            Summary: new TitleSummary(
                "tt0133093",
                "The Matrix",
                null,
                "movie",
                1999,
                8.7,
                2200000,
                2,
                4_200,
                new[] { "Action", "Sci-Fi" },
                "Neo discovers the truth about reality.",
                null,
                new[] { "top" },
                now,
                now),
            ReleaseDate: "1999-03-31",
            RuntimeMinutes: 136,
            Certificate: "R",
            ProductionStage: "Released",
            LatestTrailerId: "vi1032782617",
            Languages: new[] { "English" },
            Countries: new[] { "United States" },
            Lists: new[] { new ListMembership("ls1", "Favorites", 1) },
            Reviews: new[]
            {
                new ReviewSummary("rv1", "tt0133093", "neo", 10, 42, 1, new DateOnly(2024, 1, 1), "Wake up", "Follow the white rabbit."),
                new ReviewSummary("rv2", "tt0133093", "trinity", 9, 12, 0, new DateOnly(2024, 2, 2), "Classic", "A genre-defining action film."),
            },
            RawJson: "{}");

        var service = new FakeTitleDetailsService
        {
            Details = details,
        };
        var viewModel = new TitleDetailsViewModel(service, new FakeRetrievalService(), new FakeLlmProvider());

        await viewModel.LoadAsync("tt0133093");

        Assert.Equal("The Matrix", viewModel.Title);
        Assert.True(viewModel.HasDetails);
        Assert.Equal(CatalogText.JoinGenreLabels(new[] { "Action", "Sci-Fi" }), viewModel.GenresText);
        Assert.Equal(CatalogText.GetChartLabel("top"), viewModel.ChartsText);
        Assert.Equal("Favorites", viewModel.ListsText);
        Assert.Equal(CatalogText.JoinLanguageLabels(new[] { "English" }), viewModel.LanguagesText);
        Assert.Equal(CatalogText.JoinCountryLabels(new[] { "United States" }), viewModel.CountriesText);
        Assert.Equal("2.2M", viewModel.VoteCountDisplayText.Replace(',', '.'));
        Assert.Equal("9.5/10", viewModel.ImportedReviewAverageDisplayText.Replace(',', '.'));
        Assert.Equal(2, viewModel.Reviews.Count);
        Assert.Contains("The Matrix", viewModel.AskQuestion);
        Assert.Equal(OpenAiModels.DefaultAskProfile, viewModel.SelectedAskProfile);
        Assert.Contains("gpt-5.4-mini", viewModel.AskProfileSummaryText);
        Assert.Contains(service.LoadRequests, request => request.TitleId == "tt0133093");
    }

    [Fact]
    public async Task ApplyReviewFilterAsync_and_refresh_calls_preserve_requested_sort_and_keyword()
    {
        using var culture = new CultureScope("en-US");
        var service = new FakeTitleDetailsService
        {
            Details = new TitleDetails(
                Summary: new TitleSummary(
                    "tt0133093",
                    "The Matrix",
                    null,
                    "movie",
                    1999,
                    8.7,
                    2200000,
                    0,
                    4_200,
                    Array.Empty<string>(),
                    null,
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
        var viewModel = new TitleDetailsViewModel(service, new FakeRetrievalService(), new FakeLlmProvider())
        {
            SelectedReviewSort = ReviewSortOption.SubmissionDateDescending,
            ReviewKeyword = "oracle",
        };

        await viewModel.LoadAsync("tt0133093");
        await viewModel.ApplyReviewFilterAsync();
        await viewModel.RefreshTitleAsync();
        await viewModel.RefreshReviewsAsync();

        Assert.Contains(service.LoadRequests, request =>
            request.TitleId == "tt0133093" &&
            request.ReviewSort == ReviewSortOption.SubmissionDateDescending &&
            request.ReviewKeyword is null);
        Assert.Equal("oracle", viewModel.ReviewKeyword);
        Assert.Contains("tt0133093", service.RefreshedTitleIds);
        var refreshReviewsRequest = Assert.Single(service.RefreshedReviews);
        Assert.Equal("tt0133093", refreshReviewsRequest.TitleId);
        Assert.Equal(2, refreshReviewsRequest.Options.MaxPages);
        Assert.Equal("HELPFULNESS_SCORE", refreshReviewsRequest.Options.SortBy);
        Assert.Equal("DESC", refreshReviewsRequest.Options.SortOrder);
        Assert.False(refreshReviewsRequest.Options.Resume);
        Assert.True(refreshReviewsRequest.Options.MergeExisting);
    }

    [Fact]
    public async Task RefreshReviewsQuickAsync_when_corpus_is_already_complete_skips_worker_call()
    {
        using var culture = new CultureScope("en-US");
        var service = new FakeTitleDetailsService
        {
            Details = CreateAskDetails(
                "tt0133093",
                "The Matrix",
                reviewCount: 12,
                imdbReviewCount: 12,
                reviews: Array.Empty<ReviewSummary>()),
        };
        var viewModel = new TitleDetailsViewModel(service, new FakeRetrievalService(), new FakeLlmProvider());

        await viewModel.LoadAsync("tt0133093");
        await viewModel.RefreshReviewsQuickAsync();

        Assert.Empty(service.RefreshedReviews);
        Assert.True(viewModel.HasCompleteReviewCorpus);
        Assert.Equal(AppText.Format("TitleDetails.ImportAlreadyComplete", "12"), viewModel.StatusMessage);
    }

    [Fact]
    public async Task RefreshReviewsQuickAsync_when_accessible_feed_is_already_exhausted_skips_worker_call()
    {
        using var culture = new CultureScope("en-US");
        var service = new FakeTitleDetailsService
        {
            Details = CreateAskDetails(
                "tt38268282",
                "Steel Ball Run",
                reviewCount: 627,
                imdbReviewCount: 628,
                reviews: Array.Empty<ReviewSummary>(),
                importableReviewCount: 627),
        };
        var viewModel = new TitleDetailsViewModel(service, new FakeRetrievalService(), new FakeLlmProvider());

        await viewModel.LoadAsync("tt38268282");
        await viewModel.RefreshReviewsQuickAsync();

        Assert.Empty(service.RefreshedReviews);
        Assert.True(viewModel.HasCompleteReviewCorpus);
        Assert.Equal("627", viewModel.ReviewCoverageDisplayText);
        Assert.Equal("100.0%", viewModel.ReviewCoveragePercentDisplayText);
        Assert.Equal(
            AppText.Format("TitleDetails.ImportAlreadyCompleteAccessible", "627", "628"),
            viewModel.StatusMessage);
    }

    [Fact]
    public async Task ImportAllReviewsAsync_imports_until_known_imdb_total_is_reached()
    {
        using var culture = new CultureScope("en-US");
        var progression = new Queue<TitleDetails>(
        [
            CreateAskDetails("tt0144084", "American Psycho", 220, 420, Array.Empty<ReviewSummary>()),
            CreateAskDetails("tt0144084", "American Psycho", 420, 420, Array.Empty<ReviewSummary>()),
        ]);
        var service = new FakeTitleDetailsService
        {
            Details = CreateAskDetails("tt0144084", "American Psycho", 80, 420, Array.Empty<ReviewSummary>()),
        };
        service.RefreshReviewsCallback = (_, _, _) =>
        {
            if (progression.Count > 0)
            {
                service.Details = progression.Dequeue();
            }

            return Task.CompletedTask;
        };
        var viewModel = new TitleDetailsViewModel(service, new FakeRetrievalService(), new FakeLlmProvider());

        await viewModel.LoadAsync("tt0144084");
        viewModel.AskQuestion = "Keep this prompt";
        await viewModel.ImportAllReviewsAsync();

        Assert.Equal(2, service.RefreshedReviews.Count);
        Assert.All(
            service.RefreshedReviews,
            refreshRequest =>
            {
                Assert.Equal("tt0144084", refreshRequest.TitleId);
                Assert.Equal(8, refreshRequest.Options.MaxPages);
                Assert.Equal("HELPFULNESS_SCORE", refreshRequest.Options.SortBy);
                Assert.Equal("DESC", refreshRequest.Options.SortOrder);
                Assert.True(refreshRequest.Options.Resume);
                Assert.True(refreshRequest.Options.MergeExisting);
            });
        Assert.True(viewModel.HasCompleteReviewCorpus);
        Assert.Equal(420, viewModel.Details?.Summary.ReviewCount);
        Assert.Equal(AppText.Format("TitleDetails.ImportAllCompleted", "420"), viewModel.StatusMessage);
        Assert.False(viewModel.HasAskConversation);
        Assert.Contains("American Psycho", viewModel.AskQuestion);
    }

    [Fact]
    public async Task ImportAllReviewsAsync_stops_without_false_completion_when_total_is_unknown()
    {
        using var culture = new CultureScope("en-US");
        var progression = new Queue<TitleDetails>(
        [
            CreateAskDetails("tt38268282", "Steel Ball Run", 140, null, Array.Empty<ReviewSummary>()),
            CreateAskDetails("tt38268282", "Steel Ball Run", 140, null, Array.Empty<ReviewSummary>()),
        ]);
        var service = new FakeTitleDetailsService
        {
            Details = CreateAskDetails("tt38268282", "Steel Ball Run", 40, null, Array.Empty<ReviewSummary>()),
        };
        service.RefreshReviewsCallback = (_, _, _) =>
        {
            if (progression.Count > 0)
            {
                service.Details = progression.Dequeue();
            }

            return Task.CompletedTask;
        };
        var viewModel = new TitleDetailsViewModel(service, new FakeRetrievalService(), new FakeLlmProvider());

        await viewModel.LoadAsync("tt38268282");
        await viewModel.ImportAllReviewsAsync();

        Assert.Equal(2, service.RefreshedReviews.Count);
        Assert.False(viewModel.HasCompleteReviewCorpus);
        Assert.Equal(140, viewModel.Details?.Summary.ReviewCount);
        Assert.Equal(AppText.Format("TitleDetails.ImportAllNoAdditional", "140"), viewModel.StatusMessage);
    }

    [Fact]
    public async Task ImportAllReviewsAsync_marks_accessible_feed_complete_when_reported_total_stays_higher()
    {
        using var culture = new CultureScope("en-US");
        var progression = new Queue<TitleDetails>(
        [
            CreateAskDetails("tt38268282", "Steel Ball Run", 627, 628, Array.Empty<ReviewSummary>(), 627),
        ]);
        var service = new FakeTitleDetailsService
        {
            Details = CreateAskDetails("tt38268282", "Steel Ball Run", 520, 628, Array.Empty<ReviewSummary>()),
        };
        service.RefreshReviewsCallback = (_, _, _) =>
        {
            if (progression.Count > 0)
            {
                service.Details = progression.Dequeue();
            }

            return Task.CompletedTask;
        };
        var viewModel = new TitleDetailsViewModel(service, new FakeRetrievalService(), new FakeLlmProvider());

        await viewModel.LoadAsync("tt38268282");
        await viewModel.ImportAllReviewsAsync();

        Assert.Single(service.RefreshedReviews);
        Assert.True(viewModel.HasCompleteReviewCorpus);
        Assert.Equal(627, viewModel.Details?.Summary.ReviewCount);
        Assert.Equal("627", viewModel.ReviewCoverageDisplayText);
        Assert.Equal("100.0%", viewModel.ReviewCoveragePercentDisplayText);
        Assert.Equal(
            AppText.Format("TitleDetails.ImportAllCompletedAccessible", "627", "628"),
            viewModel.StatusMessage);
    }

    [Fact]
    public async Task DeleteLocalDataAsync_clears_details_reviews_and_ask_thread()
    {
        using var culture = new CultureScope("en-US");
        var service = new FakeTitleDetailsService
        {
            Details = CreateAskDetails(
                "tt0133093",
                "The Matrix",
                reviewCount: 1,
                imdbReviewCount: 4_200,
                reviews:
                [
                    new ReviewSummary("rv1", "tt0133093", "neo", 10, 42, 0, new DateOnly(2024, 1, 1), "Wake up", "Follow the white rabbit."),
                ]),
            DeleteLocalResult = new DeleteLocalTitleResult(true, 1, 0, 0),
        };
        var retrieval = new FakeRetrievalService
        {
            ContextBlocks =
            [
                new RetrievalContextBlock("title-facts", "tt0133093", "tt0133093", "The Matrix snapshot", "Rated 8.7/10 from 2.2M votes.", 1.0),
            ],
        };
        var llmProvider = new FakeLlmProvider
        {
            Response = new LlmResponse("fake-llm", "Grounded answer.", new[] { "title-facts:tt0133093" }),
        };
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0133093");
        viewModel.ReviewKeyword = "oracle";
        viewModel.AskQuestion = "Why is it rated this way?";
        await viewModel.AskAsync();

        var result = await viewModel.DeleteLocalDataAsync();

        Assert.NotNull(result);
        Assert.True(result!.HadLocalData);
        Assert.Equal(new[] { "tt0133093" }, service.DeletedTitleIds);
        Assert.Null(viewModel.Details);
        Assert.Null(viewModel.CurrentTitleId);
        Assert.Null(viewModel.ReviewKeyword);
        Assert.Empty(viewModel.Reviews);
        Assert.False(viewModel.HasDetails);
        Assert.False(viewModel.HasAskConversation);
        Assert.Equal(AppText.Get("TitleDetails.ViewModelTitle"), viewModel.Title);
        Assert.Equal(
            AppText.Format("TitleDetails.DeleteLocalCompleted", "The Matrix", "1"),
            viewModel.StatusMessage);
    }

    [Fact]
    public async Task AskAsync_populates_evidence_answer_and_citations()
    {
        using var culture = new CultureScope("en-US");
        var service = new FakeTitleDetailsService
        {
            Details = new TitleDetails(
                Summary: new TitleSummary(
                    "tt0133093",
                    "The Matrix",
                    null,
                    "movie",
                    1999,
                    8.7,
                    2200000,
                    2,
                    4_200,
                    new[] { "Action", "Sci-Fi" },
                    "Neo discovers the truth about reality.",
                    null,
                    new[] { "top" },
                    null,
                    null),
                ReleaseDate: null,
                RuntimeMinutes: 136,
                Certificate: "R",
                ProductionStage: "Released",
                LatestTrailerId: null,
                Languages: Array.Empty<string>(),
                Countries: Array.Empty<string>(),
                Lists: Array.Empty<ListMembership>(),
                Reviews: new[]
                {
                    new ReviewSummary("rv1", "tt0133093", "neo", 10, 42, 0, new DateOnly(2024, 1, 1), "Wake up", "Follow the white rabbit."),
                },
                RawJson: "{}"),
        };
        var retrieval = new FakeRetrievalService
        {
            ContextBlocks = new[]
            {
                new RetrievalContextBlock("title-facts", "tt0133093", "tt0133093", "The Matrix snapshot", "Rated 8.7/10 from 2.2M votes.", 1.0),
                new RetrievalContextBlock("review", "rv1", "tt0133093", "Wake up", "Follow the white rabbit.", 0.9),
            },
        };
        var llmProvider = new FakeLlmProvider
        {
            Response = new LlmResponse("fake-llm", "The score and reviews align around originality and action craft.", new[] { "title-facts:tt0133093", "review:rv1" }),
        };
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0133093");
        viewModel.AskQuestion = "Why is The Matrix rated this way?";
        viewModel.SelectedAskProfile = AskResponseProfile.Deep;

        await viewModel.AskAsync();

        Assert.True(viewModel.HasAskAnswer);
        Assert.Equal("The score and reviews align around originality and action craft.", viewModel.AskAnswer);
        Assert.Equal(2, viewModel.AskEvidence.Count);
        Assert.Equal(2, viewModel.AskCitations.Count);
        Assert.Equal("fake-llm", viewModel.AskProvider);
        Assert.Contains("Deep", viewModel.AskProfileSummaryText);
        Assert.Contains(retrieval.Requests, request => request.TitleId == "tt0133093" && request.Query == "Why is The Matrix rated this way?");
        var llmRequest = Assert.Single(llmProvider.Requests);
        Assert.Equal("Why is The Matrix rated this way?", llmRequest.Question);
        Assert.Equal("tt0133093", llmRequest.TitleId);
        Assert.Equal(AskResponseProfile.Deep, llmRequest.AskProfile);
        Assert.Empty(llmRequest.ConversationHistory ?? Array.Empty<LlmConversationTurn>());
        Assert.Null(llmRequest.PreviousProviderResponseId);
        Assert.Equal(2, viewModel.AskConversation.Count);
        Assert.Contains(retrieval.Requests, request => request.Limit == OpenAiModels.GetAskProfile(AskResponseProfile.Deep).RetrievalLimit);
        Assert.Collection(
            llmRequest.ContextBlocks,
            block =>
            {
                Assert.Equal("title-facts", block.SourceType);
                Assert.Equal("tt0133093", block.SourceId);
            },
            block =>
            {
                Assert.Equal("review", block.SourceType);
                Assert.Equal("rv1", block.SourceId);
            });
    }

    [Fact]
    public async Task AskAsync_follow_up_reuses_thread_history_and_previous_provider_response_id()
    {
        using var culture = new CultureScope("en-US");
        var details = CreateAskDetails(
            "tt0133093",
            "The Matrix",
            reviewCount: 24,
            imdbReviewCount: 4_200,
            reviews:
            [
                new ReviewSummary("rv1", "tt0133093", "neo", 10, 42, 0, new DateOnly(2024, 1, 1), "Wake up", "Follow the white rabbit."),
            ]);
        var service = new FakeTitleDetailsService
        {
            Details = details,
        };
        var retrieval = new FakeRetrievalService
        {
            ContextBlocks =
            [
                new RetrievalContextBlock("title-facts", "tt0133093", "tt0133093", "The Matrix snapshot", "Rated 8.7/10 from 2.2M votes.", 1.0),
            ],
        };
        var llmProvider = new FakeLlmProvider
        {
            ResponseSequence =
            [
                new LlmResponse("fake-llm", "First grounded answer.", new[] { "title-facts:tt0133093" }, "resp_1"),
                new LlmResponse("fake-llm", "Follow-up grounded answer.", new[] { "title-facts:tt0133093" }, "resp_2"),
            ],
        };
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0133093");
        viewModel.AskQuestion = "Why is it rated this way?";
        await viewModel.AskAsync();

        viewModel.AskQuestion = "What about the ending?";
        await viewModel.AskAsync();

        Assert.Equal(4, viewModel.AskConversation.Count);
        Assert.Equal(2, llmProvider.Requests.Count);
        var secondRequest = llmProvider.Requests[1];
        Assert.Equal("resp_1", secondRequest.PreviousProviderResponseId);
        Assert.Collection(
            secondRequest.ConversationHistory ?? Array.Empty<LlmConversationTurn>(),
            turn =>
            {
                Assert.Equal(LlmConversationRole.User, turn.Role);
                Assert.Equal("Why is it rated this way?", turn.Content);
            },
            turn =>
            {
                Assert.Equal(LlmConversationRole.Assistant, turn.Role);
                Assert.Equal("First grounded answer.", turn.Content);
            });
    }

    [Fact]
    public async Task StartNewAskThread_clears_existing_thread_and_next_request_starts_fresh()
    {
        using var culture = new CultureScope("en-US");
        var details = CreateAskDetails(
            "tt0133093",
            "The Matrix",
            reviewCount: 24,
            imdbReviewCount: 4_200,
            reviews:
            [
                new ReviewSummary("rv1", "tt0133093", "neo", 10, 42, 0, new DateOnly(2024, 1, 1), "Wake up", "Follow the white rabbit."),
            ]);
        var service = new FakeTitleDetailsService
        {
            Details = details,
        };
        var retrieval = new FakeRetrievalService
        {
            ContextBlocks =
            [
                new RetrievalContextBlock("title-facts", "tt0133093", "tt0133093", "The Matrix snapshot", "Rated 8.7/10 from 2.2M votes.", 1.0),
            ],
        };
        var llmProvider = new FakeLlmProvider
        {
            ResponseSequence =
            [
                new LlmResponse("fake-llm", "First grounded answer.", new[] { "title-facts:tt0133093" }, "resp_1"),
                new LlmResponse("fake-llm", "Fresh thread answer.", new[] { "title-facts:tt0133093" }, "resp_2"),
            ],
        };
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0133093");
        viewModel.AskQuestion = "Why is it rated this way?";
        await viewModel.AskAsync();

        viewModel.StartNewAskThread();
        Assert.Empty(viewModel.AskConversation);
        Assert.False(viewModel.HasAskConversation);

        viewModel.AskQuestion = "Start over from scratch";
        await viewModel.AskAsync();

        Assert.Equal(2, viewModel.AskConversation.Count);
        var secondRequest = llmProvider.Requests[1];
        Assert.Empty(secondRequest.ConversationHistory ?? Array.Empty<LlmConversationTurn>());
        Assert.Null(secondRequest.PreviousProviderResponseId);
    }

    [Fact]
    public async Task AskAsync_exposes_busy_loading_state_while_work_is_in_flight()
    {
        using var culture = new CultureScope("en-US");
        var details = new TitleDetails(
            Summary: new TitleSummary(
                "tt0133093",
                "The Matrix",
                null,
                "movie",
                1999,
                8.7,
                2200000,
                1,
                4_200,
                new[] { "Action", "Sci-Fi" },
                "Neo discovers the truth about reality.",
                null,
                new[] { "top" },
                null,
                null),
            ReleaseDate: null,
            RuntimeMinutes: 136,
            Certificate: "R",
            ProductionStage: "Released",
            LatestTrailerId: null,
            Languages: Array.Empty<string>(),
            Countries: Array.Empty<string>(),
            Lists: Array.Empty<ListMembership>(),
            Reviews: new[]
            {
                new ReviewSummary("rv1", "tt0133093", "neo", 10, 42, 0, new DateOnly(2024, 1, 1), "Wake up", "Follow the white rabbit."),
            },
            RawJson: "{}");

        var service = new FakeTitleDetailsService
        {
            Details = details,
        };
        var evidenceTask = new TaskCompletionSource<RetrievalContextResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var retrieval = new BlockingRetrievalService(evidenceTask.Task);
        var viewModel = new TitleDetailsViewModel(service, retrieval, new FakeLlmProvider());

        await viewModel.LoadAsync("tt0133093");

        var askTask = viewModel.AskAsync();
        await Task.Yield();

        Assert.True(viewModel.IsAskBusy);
        Assert.False(viewModel.CanRunAsk);
        Assert.Equal(AppText.Get("TitleDetails.AskWorkingButton"), viewModel.AskActionButtonText);
        Assert.Equal(
            AppText.Format("TitleDetails.AskStatusBusyRanking", OpenAiModels.GetAskProfile(viewModel.SelectedAskProfile).Label),
            viewModel.AskStatusText);
        Assert.Equal(AppText.Get("TitleDetails.AskBusyRankingTitle"), viewModel.AskBusyTitleText);
        Assert.Contains(OpenAiModels.DefaultPreferredModel, viewModel.AskProviderText);

        evidenceTask.SetResult(
            new RetrievalContextResult(
                Blocks:
                [
                    new RetrievalContextBlock("title-facts", "tt0133093", "tt0133093", "The Matrix snapshot", "Rated 8.7/10 from 2.2M votes.", 1.0),
                ],
                NeedsFocusedEvidence: false,
                DirectFocusedMatchCount: 0,
                ImportedReviewCount: 1,
                ImdbReviewCount: 4_200));

        await askTask;

        Assert.False(viewModel.IsAskBusy);
        Assert.True(viewModel.CanRunAsk);
    }

    [Fact]
    public async Task AskAsync_for_specific_question_auto_augments_balanced_mode_and_uses_augmented_evidence()
    {
        using var culture = new CultureScope("en-US");
        var initialDetails = CreateAskDetails(
            "tt0144084",
            "American Psycho",
            reviewCount: 12,
            imdbReviewCount: 3_100,
            reviews:
            [
                new ReviewSummary("rv1", "tt0144084", "reader", 8, 8, 0, new DateOnly(2024, 1, 2), "Stylish satire", "Sharp performances and a cold tone."),
            ]);
        var augmentedDetails = CreateAskDetails(
            "tt0144084",
            "American Psycho",
            reviewCount: 180,
            imdbReviewCount: 3_100,
            reviews:
            [
                new ReviewSummary("rv-focus-1", "tt0144084", "focusfan", 9, 85, 0, new DateOnly(2024, 1, 5), "Business cards", "The business card scene is a perfect joke about status panic."),
                new ReviewSummary("rv-focus-2", "tt0144084", "detailreader", 8, 52, 0, new DateOnly(2024, 1, 7), "Social satire", "Those business cards capture the film's whole obsession with prestige."),
            ]);

        var service = new FakeTitleDetailsService
        {
            Details = initialDetails,
        };
        service.RefreshReviewsCallback = (_, _, _) =>
        {
            service.Details = augmentedDetails;
            return Task.CompletedTask;
        };

        var retrieval = new FakeRetrievalService
        {
            ResponseSequence =
            [
                new RetrievalContextResult(
                    Blocks:
                    [
                        new RetrievalContextBlock("title-facts", "tt0144084", "tt0144084", "American Psycho snapshot", "Rated 7.6/10 from 820K votes.", 1.0),
                        new RetrievalContextBlock("query-focus", "tt0144084:query-focus", "tt0144084", "Direct question signal", "No imported review directly mentions the business card scene yet.", 0.94),
                    ],
                    NeedsFocusedEvidence: true,
                    DirectFocusedMatchCount: 0,
                    ImportedReviewCount: 12,
                    ImdbReviewCount: 3_100),
                new RetrievalContextResult(
                    Blocks:
                    [
                        new RetrievalContextBlock("title-facts", "tt0144084", "tt0144084", "American Psycho snapshot", "Rated 7.6/10 from 820K votes.", 1.0),
                        new RetrievalContextBlock("query-focus", "tt0144084:query-focus", "tt0144084", "Direct question signal", "2 imported reviews directly mention the business card scene.", 0.968),
                        new RetrievalContextBlock("review-focus", "rv-focus-1", "tt0144084", "Focused excerpt", "The business card scene is a perfect joke about status panic.", 0.94),
                    ],
                    NeedsFocusedEvidence: true,
                    DirectFocusedMatchCount: 2,
                    ImportedReviewCount: 180,
                    ImdbReviewCount: 3_100),
            ],
        };
        var llmProvider = new FakeLlmProvider
        {
            Response = new LlmResponse(
                "fake-llm",
                "Reviews that mention the scene read it as a precise satire of status panic.",
                new[] { "title-facts:tt0144084", "review-focus:rv-focus-1" }),
        };
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0144084");
        viewModel.SelectedAskProfile = AskResponseProfile.Balanced;
        viewModel.AskQuestion = "Explain the business card scene and what reviews think about it";

        await viewModel.AskAsync();

        var refreshRequest = Assert.Single(service.RefreshedReviews);
        Assert.Equal("tt0144084", refreshRequest.TitleId);
        Assert.Equal(6, refreshRequest.Options.MaxPages);
        Assert.Equal("HELPFULNESS_SCORE", refreshRequest.Options.SortBy);
        Assert.Equal("DESC", refreshRequest.Options.SortOrder);
        Assert.True(refreshRequest.Options.Resume);
        Assert.True(refreshRequest.Options.MergeExisting);
        Assert.Equal(2, retrieval.Requests.Count);
        Assert.Equal(180, viewModel.Details?.Summary.ReviewCount);
        Assert.Contains(viewModel.AskEvidence, block => block.SourceType == "review-focus");
        var llmRequest = Assert.Single(llmProvider.Requests);
        Assert.Contains(llmRequest.ContextBlocks, block => block.SourceType == "review-focus");
        Assert.Equal(
            AppText.Format("TitleDetails.AskCompletedAugmented", OpenAiModels.GetAskProfile(AskResponseProfile.Balanced).Label, viewModel.AskEvidence.Count),
            viewModel.StatusMessage);
    }

    [Fact]
    public async Task AskAsync_for_specific_question_auto_augments_deep_mode_with_safe_helpfulness_plan()
    {
        using var culture = new CultureScope("en-US");
        var initialDetails = CreateAskDetails(
            "tt0144084",
            "American Psycho",
            reviewCount: 18,
            imdbReviewCount: 3_100,
            reviews:
            [
                new ReviewSummary("rv1", "tt0144084", "reader", 8, 8, 0, new DateOnly(2024, 1, 2), "Stylish satire", "Sharp performances and a cold tone."),
            ]);
        var augmentedDetails = CreateAskDetails(
            "tt0144084",
            "American Psycho",
            reviewCount: 210,
            imdbReviewCount: 3_100,
            reviews:
            [
                new ReviewSummary("rv-focus-1", "tt0144084", "focusfan", 9, 85, 0, new DateOnly(2024, 1, 5), "Business cards", "The business card scene is a perfect joke about status panic."),
                new ReviewSummary("rv-focus-2", "tt0144084", "detailreader", 8, 52, 0, new DateOnly(2024, 1, 7), "Social satire", "Those business cards capture the film's whole obsession with prestige."),
                new ReviewSummary("rv-focus-3", "tt0144084", "critic", 8, 48, 0, new DateOnly(2024, 1, 9), "Status ritual", "The business cards scene distills masculine competition into one anxious exchange."),
            ]);

        var service = new FakeTitleDetailsService
        {
            Details = initialDetails,
        };
        service.RefreshReviewsCallback = (_, _, _) =>
        {
            service.Details = augmentedDetails;
            return Task.CompletedTask;
        };

        var retrieval = new FakeRetrievalService
        {
            ResponseSequence =
            [
                new RetrievalContextResult(
                    Blocks:
                    [
                        new RetrievalContextBlock("title-facts", "tt0144084", "tt0144084", "American Psycho snapshot", "Rated 7.6/10 from 820K votes.", 1.0),
                        new RetrievalContextBlock("query-focus", "tt0144084:query-focus", "tt0144084", "Direct question signal", "No imported review directly mentions the business card scene yet.", 0.94),
                    ],
                    NeedsFocusedEvidence: true,
                    DirectFocusedMatchCount: 0,
                    ImportedReviewCount: 18,
                    ImdbReviewCount: 3_100),
                new RetrievalContextResult(
                    Blocks:
                    [
                        new RetrievalContextBlock("title-facts", "tt0144084", "tt0144084", "American Psycho snapshot", "Rated 7.6/10 from 820K votes.", 1.0),
                        new RetrievalContextBlock("query-focus", "tt0144084:query-focus", "tt0144084", "Direct question signal", "3 imported reviews directly mention the business card scene.", 0.972),
                        new RetrievalContextBlock("review-focus", "rv-focus-1", "tt0144084", "Focused excerpt", "The business card scene is a perfect joke about status panic.", 0.95),
                    ],
                    NeedsFocusedEvidence: true,
                    DirectFocusedMatchCount: 3,
                    ImportedReviewCount: 210,
                    ImdbReviewCount: 3_100),
            ],
        };
        var llmProvider = new FakeLlmProvider
        {
            Response = new LlmResponse(
                "fake-llm",
                "The directly matching reviews read the scene as status panic played for satire.",
                new[] { "title-facts:tt0144084", "review-focus:rv-focus-1" }),
        };
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0144084");
        viewModel.SelectedAskProfile = AskResponseProfile.Deep;
        viewModel.AskQuestion = "Explain the business card scene and what reviews think about it";

        await viewModel.AskAsync();

        var refreshRequest = Assert.Single(service.RefreshedReviews);
        Assert.Equal("tt0144084", refreshRequest.TitleId);
        Assert.Equal(8, refreshRequest.Options.MaxPages);
        Assert.Equal("HELPFULNESS_SCORE", refreshRequest.Options.SortBy);
        Assert.Equal("DESC", refreshRequest.Options.SortOrder);
        Assert.True(refreshRequest.Options.Resume);
        Assert.True(refreshRequest.Options.MergeExisting);
        Assert.Equal(2, retrieval.Requests.Count);
        Assert.Contains(viewModel.AskEvidence, block => block.SourceType == "review-focus");
    }

    [Fact]
    public async Task AskAsync_in_fast_mode_skips_auto_augment_even_when_focus_evidence_is_thin()
    {
        using var culture = new CultureScope("en-US");
        var details = CreateAskDetails(
            "tt0144084",
            "American Psycho",
            reviewCount: 12,
            imdbReviewCount: 3_100,
            reviews:
            [
                new ReviewSummary("rv1", "tt0144084", "reader", 8, 8, 0, new DateOnly(2024, 1, 2), "Stylish satire", "Sharp performances and a cold tone."),
            ]);
        var service = new FakeTitleDetailsService
        {
            Details = details,
        };
        var retrieval = new FakeRetrievalService
        {
            ContextResult = new RetrievalContextResult(
                Blocks:
                [
                    new RetrievalContextBlock("title-facts", "tt0144084", "tt0144084", "American Psycho snapshot", "Rated 7.6/10 from 820K votes.", 1.0),
                    new RetrievalContextBlock("query-focus", "tt0144084:query-focus", "tt0144084", "Direct question signal", "No imported review directly mentions the business card scene yet.", 0.94),
                ],
                NeedsFocusedEvidence: true,
                DirectFocusedMatchCount: 0,
                ImportedReviewCount: 12,
                ImdbReviewCount: 3_100),
        };
        var llmProvider = new FakeLlmProvider();
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0144084");
        viewModel.SelectedAskProfile = AskResponseProfile.Fast;
        viewModel.AskQuestion = "Explain the business card scene and what reviews think about it";

        await viewModel.AskAsync();

        Assert.Empty(service.RefreshedReviews);
        Assert.Single(retrieval.Requests);
        Assert.Single(llmProvider.Requests);
        Assert.DoesNotContain(llmProvider.Requests[0].ContextBlocks, block => block.SourceType == "review-focus");
        Assert.Equal(
            AppText.Format("TitleDetails.AskCompleted", OpenAiModels.GetAskProfile(AskResponseProfile.Fast).Label, viewModel.AskEvidence.Count),
            viewModel.StatusMessage);
    }

    [Fact]
    public async Task AskAsync_when_accessible_feed_is_already_exhausted_skips_auto_augment()
    {
        using var culture = new CultureScope("en-US");
        var details = CreateAskDetails(
            "tt38268282",
            "Steel Ball Run",
            reviewCount: 627,
            imdbReviewCount: 628,
            reviews:
            [
                new ReviewSummary("rv1", "tt38268282", "reader", 8, 18, 0, new DateOnly(2024, 1, 2), "Patriotic villain", "Funny Valentine dominates the political subtext."),
            ],
            importableReviewCount: 627);
        var service = new FakeTitleDetailsService
        {
            Details = details,
        };
        var retrieval = new FakeRetrievalService
        {
            ContextResult = new RetrievalContextResult(
                Blocks:
                [
                    new RetrievalContextBlock("title-facts", "tt38268282", "tt38268282", "Steel Ball Run snapshot", "Large local review corpus.", 1.0),
                    new RetrievalContextBlock("query-focus", "tt38268282:query-focus", "tt38268282", "Direct question signal", "Direct mentions remain sparse.", 0.94),
                ],
                NeedsFocusedEvidence: true,
                DirectFocusedMatchCount: 0,
                ImportedReviewCount: 627,
                ImdbReviewCount: 628,
                ImportableReviewCount: 627),
        };
        var llmProvider = new FakeLlmProvider();
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt38268282");
        viewModel.SelectedAskProfile = AskResponseProfile.Balanced;
        viewModel.AskQuestion = "Who is Funny Valentine according to the reviews?";

        await viewModel.AskAsync();

        Assert.Empty(service.RefreshedReviews);
        Assert.Single(retrieval.Requests);
        Assert.Single(llmProvider.Requests);
    }

    [Fact]
    public async Task AskAsync_when_review_extension_fails_keeps_existing_local_evidence()
    {
        using var culture = new CultureScope("en-US");
        var details = CreateAskDetails(
            "tt0144084",
            "American Psycho",
            reviewCount: 12,
            imdbReviewCount: 3_100,
            reviews:
            [
                new ReviewSummary("rv1", "tt0144084", "reader", 8, 8, 0, new DateOnly(2024, 1, 2), "Stylish satire", "Sharp performances and a cold tone."),
            ]);
        var service = new FakeTitleDetailsService
        {
            Details = details,
            RefreshReviewsCallback = (_, _, _) => Task.FromException(new InvalidOperationException("sync failed")),
        };
        var retrieval = new FakeRetrievalService
        {
            ContextResult = new RetrievalContextResult(
                Blocks:
                [
                    new RetrievalContextBlock("title-facts", "tt0144084", "tt0144084", "American Psycho snapshot", "Rated 7.6/10 from 820K votes.", 1.0),
                    new RetrievalContextBlock("query-focus", "tt0144084:query-focus", "tt0144084", "Direct question signal", "No imported review directly mentions the business card scene yet.", 0.94),
                ],
                NeedsFocusedEvidence: true,
                DirectFocusedMatchCount: 0,
                ImportedReviewCount: 12,
                ImdbReviewCount: 3_100),
        };
        var llmProvider = new FakeLlmProvider();
        var viewModel = new TitleDetailsViewModel(service, retrieval, llmProvider);

        await viewModel.LoadAsync("tt0144084");
        viewModel.SelectedAskProfile = AskResponseProfile.Balanced;
        viewModel.AskQuestion = "Explain the business card scene and what reviews think about it";

        await viewModel.AskAsync();

        Assert.Null(viewModel.ErrorMessage);
        Assert.Single(service.RefreshedReviews);
        Assert.Single(retrieval.Requests);
        var llmRequest = Assert.Single(llmProvider.Requests);
        Assert.Equal(2, llmRequest.ContextBlocks.Count);
        Assert.Equal(
            AppText.Format("TitleDetails.AskCompletedAugmentFallback", OpenAiModels.GetAskProfile(AskResponseProfile.Balanced).Label, viewModel.AskEvidence.Count),
            viewModel.StatusMessage);
    }

    private static TitleDetails CreateAskDetails(
        string titleId,
        string title,
        int reviewCount,
        int? imdbReviewCount,
        IReadOnlyList<ReviewSummary> reviews,
        int? importableReviewCount = null)
    {
        return new TitleDetails(
            Summary: new TitleSummary(
                titleId,
                title,
                null,
                "movie",
                2000,
                7.6,
                820_000,
                reviewCount,
                imdbReviewCount,
                new[] { "Drama", "Thriller" },
                "Status, satire, and violence collide.",
                null,
                Array.Empty<string>(),
                null,
                null,
                importableReviewCount),
            ReleaseDate: "2000-04-14",
            RuntimeMinutes: 102,
            Certificate: "R",
            ProductionStage: "Released",
            LatestTrailerId: null,
            Languages: new[] { "English" },
            Countries: new[] { "United States" },
            Lists: Array.Empty<ListMembership>(),
            Reviews: reviews,
            RawJson: "{}");
    }

    private sealed class BlockingRetrievalService(Task<RetrievalContextResult> responseTask) : IRetrievalService
    {
        public Task<RetrievalContextResult> GetContextBlocksAsync(
            string titleId,
            string query,
            int limit = 6,
            CancellationToken cancellationToken = default)
            => responseTask;
    }
}
