using System.Text.Json;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Infrastructure;
using ImdbAiDesktop.Tests.TestSupport;

namespace ImdbAiDesktop.Tests;

public sealed class SearchServiceTests
{
    [Fact]
    public async Task DiscoverAsync_marks_results_already_present_in_library()
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                results = new[]
                {
                    new
                    {
                        id = "tt0133093",
                        name = "The Matrix",
                        type = "Title",
                        year = 1999,
                        description = "Neo discovers the truth.",
                        rank = 1,
                        image_url = "https://example.test/matrix.jpg",
                        rating = 8.7,
                        vote_count = 2_200_000,
                        review_count = 12,
                        imdb_review_count = 3_500,
                        charts = new[] { "top" },
                        genres = new[] { "Action", "Sci-Fi" },
                    },
                    new
                    {
                        id = "tt0468569",
                        name = "The Dark Knight",
                        type = "Title",
                        year = 2008,
                        description = "Batman vs Joker.",
                        rank = 2,
                        image_url = "https://example.test/dark-knight.jpg",
                        rating = 9.0,
                        vote_count = 3_100_000,
                        review_count = 8,
                        imdb_review_count = 4_100,
                        charts = new[] { "top" },
                        genres = new[] { "Action", "Crime" },
                    },
                },
            });

        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                0,
                new[]
                {
                    new WorkerEvent("completed", DateTimeOffset.UtcNow, "done", PayloadJson: payload),
                }));
        var repository = new FakeLibraryRepository
        {
            ExistingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "tt0468569" },
        };

        var service = new SearchService(workerHost, repository);
        var results = await service.DiscoverAsync("matrix", 10);

        Assert.Collection(
            results,
            first =>
            {
                Assert.Equal("tt0133093", first.Id);
                Assert.False(first.IsInLibrary);
                Assert.Equal(8.7, first.Rating);
                Assert.Equal(2_200_000, first.VoteCount);
                Assert.Equal(12, first.ReviewCount);
                Assert.Equal(3_500, first.ImdbReviewCount);
                Assert.Equal(new[] { "top" }, first.Charts);
                Assert.Equal(new[] { "Action", "Sci-Fi" }, first.Genres);
            },
            second =>
            {
                Assert.Equal("tt0468569", second.Id);
                Assert.True(second.IsInLibrary);
            });

        var request = Assert.Single(workerHost.Requests);
        Assert.Equal("discover", request.Command);
        Assert.Contains("--query", request.Arguments);
        Assert.Contains("matrix", request.Arguments);
    }

    [Fact]
    public async Task AdvancedSearchAsync_forwards_optional_filters_to_worker()
    {
        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                0,
                new[]
                {
                    new WorkerEvent("completed", DateTimeOffset.UtcNow, "done", PayloadJson: """{"results":[]}"""),
                }));
        var repository = new FakeLibraryRepository();
        var service = new SearchService(workerHost, repository);

        await service.AdvancedSearchAsync(
            new AdvancedSearchOptions(
                Query: "matrix",
                Genre: "Sci-Fi",
                MinYear: 1990,
                MaxYear: 2010,
                MinRating: 7.5,
                MaxRating: 9.5,
                Chart: "top",
                TitleType: "movie",
                Limit: 15));

        var request = Assert.Single(workerHost.Requests);
        Assert.Equal("advanced-search", request.Command);
        Assert.Equal(
            new[]
            {
                "--limit", "15",
                "--query", "matrix",
                "--genre", "Sci-Fi",
                "--title-type", "movie",
                "--min-year", "1990",
                "--max-year", "2010",
                "--min-rating", "7.5",
                "--max-rating", "9.5",
                "--chart", "top",
            },
            request.Arguments);
    }

    [Fact]
    public async Task AdvancedSearchAsync_parses_chart_backed_enriched_payload()
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                results = new[]
                {
                    new
                    {
                        id = "tt0133093",
                        name = "The Matrix",
                        type = "movie",
                        year = 1999,
                        description = "A hacker learns the truth about reality.",
                        rank = 16,
                        image_url = "https://example.test/matrix.jpg",
                        rating = 8.7,
                        vote_count = 2_100_000,
                        review_count = 0,
                        imdb_review_count = 2_800,
                        charts = new[] { "top" },
                        genres = new[] { "Action", "Sci-Fi" },
                    },
                },
            });
        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                0,
                new[]
                {
                    new WorkerEvent("completed", DateTimeOffset.UtcNow, "done", PayloadJson: payload),
                }));
        var service = new SearchService(workerHost, new FakeLibraryRepository());

        var results = await service.AdvancedSearchAsync(new AdvancedSearchOptions(Chart: "top", Limit: 10));

        var result = Assert.Single(results);
        Assert.Equal("tt0133093", result.Id);
        Assert.Equal(8.7, result.Rating);
        Assert.Equal(2_100_000, result.VoteCount);
        Assert.Equal(2_800, result.ImdbReviewCount);
        Assert.Equal(new[] { "top" }, result.Charts);
        Assert.Equal(new[] { "Action", "Sci-Fi" }, result.Genres);
    }

    [Fact]
    public async Task DiscoverAsync_throws_a_meaningful_error_when_worker_fails()
    {
        var workerHost = new FakeWorkerProcessHost(
            new WorkerCommandResult(
                1,
                new[]
                {
                    new WorkerEvent("failed", DateTimeOffset.UtcNow, "IMDb rejected the request"),
                }));
        var service = new SearchService(workerHost, new FakeLibraryRepository());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DiscoverAsync("matrix", 10));

        Assert.Equal("IMDb discovery failed: IMDb rejected the request", exception.Message);
    }
}
