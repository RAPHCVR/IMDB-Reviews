using System.Text.Json;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Infrastructure;
using ImdbAiDesktop.Tests.TestSupport;
using Microsoft.Data.Sqlite;

namespace ImdbAiDesktop.Tests;

public sealed class SqliteLibraryRepositoryTests
{
    [Fact]
    public async Task SearchLibraryAsync_applies_fts_filters_and_chart_membership()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();
        var databasePath = (await settingsService.GetAsync()).DatabasePath;
        await SeedLibraryAsync(databasePath);

        var result = await repository.SearchLibraryAsync(
            new LibrarySearchQuery(
                Query: "hope",
                TitleType: "movie",
                Chart: "top",
                ReviewKeyword: "redemption"));

        var item = Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("tt0111161", item.Id);
        Assert.Equal("The Shawshank Redemption", item.Title);
        Assert.Equal(2, item.ReviewCount);
        Assert.Contains("Drama", item.Genres);
        Assert.Contains("top", item.Charts);
    }

    [Fact]
    public async Task GetTitleDetailsAsync_returns_filtered_reviews_and_list_memberships()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();
        var databasePath = (await settingsService.GetAsync()).DatabasePath;
        await SeedLibraryAsync(databasePath);

        var details = await repository.GetTitleDetailsAsync(
            "tt0111161",
            ReviewSortOption.SubmissionDateDescending,
            "hope");

        Assert.NotNull(details);
        Assert.Equal("1994-09-23", details!.ReleaseDate);
        Assert.Equal(142, details.RuntimeMinutes);
        Assert.Equal("R", details.Certificate);
        Assert.Equal(new[] { "English" }, details.Languages);
        Assert.Equal(new[] { "United States" }, details.Countries);
        Assert.Single(details.Lists);
        Assert.Equal("IMDb Top 1", details.Lists[0].Name);
        Assert.Equal(new[] { "rv0002", "rv0001" }, details.Reviews.Select(review => review.Id));
    }

    [Fact]
    public async Task GetTitleDetailsAsync_can_sort_reviews_by_author_rating_extremes()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();
        var databasePath = (await settingsService.GetAsync()).DatabasePath;
        await SeedLibraryAsync(databasePath);

        var highestFirst = await repository.GetTitleDetailsAsync(
            "tt0111161",
            ReviewSortOption.AuthorRatingDescending,
            null);
        var lowestFirst = await repository.GetTitleDetailsAsync(
            "tt0111161",
            ReviewSortOption.AuthorRatingAscending,
            null);

        Assert.NotNull(highestFirst);
        Assert.NotNull(lowestFirst);
        Assert.Equal(new[] { "rv0001", "rv0002" }, highestFirst!.Reviews.Select(review => review.Id));
        Assert.Equal(new[] { "rv0002", "rv0001" }, lowestFirst!.Reviews.Select(review => review.Id));
    }

    [Fact]
    public async Task SearchLibraryAsync_applies_year_rating_and_genre_filters_without_text_query()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();
        var databasePath = (await settingsService.GetAsync()).DatabasePath;
        await SeedLibraryAsync(databasePath);

        var result = await repository.SearchLibraryAsync(
            new LibrarySearchQuery(
                Genre: "sci-fi",
                MinYear: 1970,
                MaxYear: 1985,
                MinRating: 8.0,
                MaxRating: 9.0));

        var item = Assert.Single(result.Items);
        Assert.Equal("tt0078748", item.Id);
        Assert.Equal("Alien", item.Title);
    }

    [Fact]
    public async Task SearchLibraryAsync_matches_genre_exactly_instead_of_json_substring()
    {
        using var environment = new TemporaryAppEnvironment();
        var settingsService = new SettingsService();
        var repository = new SqliteLibraryRepository(settingsService);
        await repository.InitializeAsync();
        var databasePath = (await settingsService.GetAsync()).DatabasePath;
        await SeedLibraryAsync(databasePath);

        var result = await repository.SearchLibraryAsync(new LibrarySearchQuery(Genre: "dra"));

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
    }

    private static async Task SeedLibraryAsync(string databasePath)
    {
        var now = DateTimeOffset.UtcNow.ToString("O");
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString());
        await connection.OpenAsync();

        await InsertTitleAsync(
            connection,
            id: "tt0111161",
            title: "The Shawshank Redemption",
            titleType: "movie",
            year: 1994,
            rating: 9.3,
            voteCount: 2800000,
            genres: new[] { "Drama" },
            plot: "A story of hope and friendship inside prison walls.",
            releaseDate: "1994-09-23",
            runtimeMinutes: 142,
            certificate: "R",
            languages: new[] { "English" },
            countries: new[] { "United States" },
            detailsSyncedAt: now,
            reviewsSyncedAt: now);

        await InsertTitleAsync(
            connection,
            id: "tt0078748",
            title: "Alien",
            titleType: "movie",
            year: 1979,
            rating: 8.5,
            voteCount: 950000,
            genres: new[] { "Horror", "Sci-Fi" },
            plot: "A commercial crew encounters a deadly creature in space.",
            releaseDate: "1979-05-25",
            runtimeMinutes: 117,
            certificate: "R",
            languages: new[] { "English" },
            countries: new[] { "United Kingdom" },
            detailsSyncedAt: now,
            reviewsSyncedAt: now);

        await ExecuteAsync(connection, "INSERT INTO charts (chart_name, title_id, rank, fetched_at) VALUES ('top', 'tt0111161', 1, $now);", ("$now", now));
        await ExecuteAsync(connection, "INSERT INTO charts (chart_name, title_id, rank, fetched_at) VALUES ('moviemeter', 'tt0078748', 12, $now);", ("$now", now));
        await ExecuteAsync(connection, "INSERT INTO lists (list_id, name, description, author_username, item_total, metadata_json, fetched_at) VALUES ('ls000001', 'IMDb Top 1', 'Single item list', 'tester', 1, '{}', $now);", ("$now", now));
        await ExecuteAsync(connection, "INSERT INTO list_items (list_id, title_id, item_id, absolute_position, added_at, item_description, fetched_at) VALUES ('ls000001', 'tt0111161', 'item-1', 1, $now, 'Classic prison drama', $now);", ("$now", now));

        await InsertReviewAsync(
            connection,
            id: "rv0001",
            titleId: "tt0111161",
            authorRating: 10,
            helpfulUpVotes: 42,
            submissionDate: "2024-01-01",
            summary: "Hope wins",
            reviewText: "A hopeful prison drama about redemption and friendship.",
            fetchedAt: now);

        await InsertReviewAsync(
            connection,
            id: "rv0002",
            titleId: "tt0111161",
            authorRating: 6,
            helpfulUpVotes: 10,
            submissionDate: "2024-06-15",
            summary: "Still inspiring",
            reviewText: "Hope remains the beating heart of this redemption story.",
            fetchedAt: now);

        await InsertReviewAsync(
            connection,
            id: "rv0003",
            titleId: "tt0078748",
            authorRating: 8,
            helpfulUpVotes: 9,
            submissionDate: "2024-03-12",
            summary: "Space terror",
            reviewText: "Claustrophobic horror in deep space.",
            fetchedAt: now);
    }

    private static async Task InsertTitleAsync(
        SqliteConnection connection,
        string id,
        string title,
        string titleType,
        int year,
        double rating,
        int voteCount,
        IReadOnlyList<string> genres,
        string plot,
        string releaseDate,
        int runtimeMinutes,
        string certificate,
        IReadOnlyList<string> languages,
        IReadOnlyList<string> countries,
        string detailsSyncedAt,
        string reviewsSyncedAt)
    {
        await ExecuteAsync(
            connection,
            """
            INSERT INTO titles (
                id, title, original_title, title_type, year, end_year, release_date, runtime_minutes, rating, vote_count,
                certificate, genres_json, plot, image_url, image_width, image_height, image_caption, latest_trailer_id,
                production_stage, production_stage_id, languages_json, countries_json, raw_json, source_updated_at,
                details_last_synced_at, reviews_last_synced_at
            )
            VALUES (
                $id, $title, $original_title, $title_type, $year, NULL, $release_date, $runtime_minutes, $rating, $vote_count,
                $certificate, $genres_json, $plot, $image_url, NULL, NULL, NULL, NULL,
                'Released', 'released', $languages_json, $countries_json, $raw_json, $source_updated_at,
                $details_last_synced_at, $reviews_last_synced_at
            );
            """,
            ("$id", id),
            ("$title", title),
            ("$original_title", title),
            ("$title_type", titleType),
            ("$year", year),
            ("$release_date", releaseDate),
            ("$runtime_minutes", runtimeMinutes),
            ("$rating", rating),
            ("$vote_count", voteCount),
            ("$certificate", certificate),
            ("$genres_json", JsonSerializer.Serialize(genres)),
            ("$plot", plot),
            ("$image_url", $"https://example.test/{id}.jpg"),
            ("$languages_json", JsonSerializer.Serialize(languages)),
            ("$countries_json", JsonSerializer.Serialize(countries)),
            ("$raw_json", "{}"),
            ("$source_updated_at", detailsSyncedAt),
            ("$details_last_synced_at", detailsSyncedAt),
            ("$reviews_last_synced_at", reviewsSyncedAt));

        await ExecuteAsync(
            connection,
            "INSERT INTO title_search (title_id, title, original_title, genres, plot) VALUES ($id, $title, $original_title, $genres, $plot);",
            ("$id", id),
            ("$title", title),
            ("$original_title", title),
            ("$genres", string.Join(" ", genres)),
            ("$plot", plot));
    }

    private static async Task InsertReviewAsync(
        SqliteConnection connection,
        string id,
        string titleId,
        double authorRating,
        int helpfulUpVotes,
        string submissionDate,
        string summary,
        string reviewText,
        string fetchedAt)
    {
        await ExecuteAsync(
            connection,
            """
            INSERT INTO reviews (
                id, title_id, author_nickname, author_rating, helpful_up_votes, helpful_down_votes,
                submission_date, summary, review_text, raw_json, fetched_at
            )
            VALUES (
                $id, $title_id, 'critic', $author_rating, $helpful_up_votes, 0,
                $submission_date, $summary, $review_text, '{}', $fetched_at
            );
            """,
            ("$id", id),
            ("$title_id", titleId),
            ("$author_rating", authorRating),
            ("$helpful_up_votes", helpfulUpVotes),
            ("$submission_date", submissionDate),
            ("$summary", summary),
            ("$review_text", reviewText),
            ("$fetched_at", fetchedAt));

        await ExecuteAsync(
            connection,
            "INSERT INTO review_search (review_id, title_id, summary, review_text) VALUES ($id, $title_id, $summary, $review_text);",
            ("$id", id),
            ("$title_id", titleId),
            ("$summary", summary),
            ("$review_text", reviewText));
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync();
    }
}
