using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Infrastructure;
using ImdbAiDesktop.Tests.TestSupport;

namespace ImdbAiDesktop.Tests;

public sealed class RetrievalServiceTests
{
    [Fact]
    public async Task GetContextBlocksAsync_in_french_culture_localizes_blocks_and_understands_plot_queries()
    {
        using var culture = new CultureScope("fr-FR");
        var now = DateTimeOffset.UtcNow;
        var details = new TitleDetails(
            Summary: new TitleSummary(
                "tt0133093",
                "The Matrix",
                null,
                "movie",
                1999,
                8.7,
                2_200_000,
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
            LatestTrailerId: null,
            Languages: new[] { "English" },
            Countries: new[] { "United States" },
            Lists: Array.Empty<ListMembership>(),
            Reviews: new[]
            {
                new ReviewSummary("rv1", "tt0133093", "neo", 10, 42, 0, new DateOnly(2024, 1, 1), "Wake up", "A brilliant and powerful sci-fi classic."),
                new ReviewSummary("rv2", "tt0133093", "agent", 4, 5, 0, new DateOnly(2024, 1, 2), "Too confusing", "A confusing mess with flat characters."),
            },
            RawJson: "{}");

        var repository = new FakeLibraryRepository
        {
            TitleDetails = details,
        };
        var service = new RetrievalService(repository);

        var result = await service.GetContextBlocksAsync(
            "tt0133093",
            "Que dit l'intrigue et pourquoi ce film est si aime ?",
            limit: 6);
        var blocks = result.Blocks;

        Assert.Contains(blocks, block => block.SourceType == "title-facts" && block.Label.Contains("instantane de note", StringComparison.Ordinal));
        Assert.Contains(blocks, block => block.SourceType == "title-facts" && block.Content.Contains("est classe comme", StringComparison.Ordinal));
        Assert.Contains(blocks, block => block.SourceType == "review-corpus" && block.Label.Contains("Corpus local", StringComparison.Ordinal));
        Assert.Contains(blocks, block => block.SourceType == "review-corpus" && block.Content.Contains("reviews IMDb importees", StringComparison.Ordinal));
        Assert.Contains(blocks, block => block.SourceType == "consensus" && block.Content.Contains("Agregat IMDb", StringComparison.Ordinal));
        Assert.Contains(blocks, block => block.SourceType == "plot" && block.Score == 0.905);
        Assert.Contains(blocks, block => block.SourceType == "positive-signals" && block.Content.Contains("Signaux positifs recurrents", StringComparison.Ordinal));
        Assert.Contains(blocks, block => block.SourceType == "critical-signals" && block.Content.Contains("Signaux critiques recurrents", StringComparison.Ordinal));
        Assert.False(result.NeedsFocusedEvidence);
        Assert.Equal(0, result.DirectFocusedMatchCount);
    }

    [Fact]
    public async Task GetContextBlocksAsync_for_specific_scene_question_prioritizes_direct_focus_evidence()
    {
        using var culture = new CultureScope("fr-FR");
        var now = DateTimeOffset.UtcNow;
        var details = new TitleDetails(
            Summary: new TitleSummary(
                "tt0144084",
                "American Psycho",
                null,
                "movie",
                2000,
                7.6,
                820_000,
                4,
                3_100,
                new[] { "Drama", "Thriller" },
                "Patrick Bateman navigates status, violence, and satire in Manhattan.",
                null,
                new[] { "top" },
                now,
                now),
            ReleaseDate: "2000-04-14",
            RuntimeMinutes: 102,
            Certificate: "R",
            ProductionStage: "Released",
            LatestTrailerId: null,
            Languages: new[] { "English" },
            Countries: new[] { "United States" },
            Lists: Array.Empty<ListMembership>(),
            Reviews: new[]
            {
                new ReviewSummary(
                    "rv-focus-1",
                    "tt0144084",
                    "satirefan",
                    9,
                    120,
                    2,
                    new DateOnly(2024, 1, 10),
                    "Savage satire",
                    "The business card scene is one of the sharpest jokes in the whole movie. It turns status anxiety into comedy and makes Bateman look ridiculous."),
                new ReviewSummary(
                    "rv-focus-2",
                    "tt0144084",
                    "detaillover",
                    8,
                    45,
                    0,
                    new DateOnly(2024, 1, 12),
                    "Funny and precise",
                    "I still think about the business cards and the way the scene escalates. Reviewers who call the film empty miss how exact that social satire is."),
                new ReviewSummary(
                    "rv-generic-1",
                    "tt0144084",
                    "broader",
                    7,
                    240,
                    4,
                    new DateOnly(2024, 1, 5),
                    "Stylish but cold",
                    "The performances are strong and the soundtrack carries a lot of the energy, but the film can feel emotionally distant."),
                new ReviewSummary(
                    "rv-generic-2",
                    "tt0144084",
                    "mixedbag",
                    5,
                    14,
                    1,
                    new DateOnly(2024, 1, 3),
                    "Not for everyone",
                    "Some viewers will bounce off the violence, but the satire is obvious enough."),
            },
            RawJson: "{}");

        var repository = new FakeLibraryRepository
        {
            TitleDetails = details,
        };
        var service = new RetrievalService(repository);

        var result = await service.GetContextBlocksAsync(
            "tt0144084",
            "Explique la scene des cartes de visite et ce que les avis en pensent",
            limit: 8);
        var blocks = result.Blocks;

        Assert.Contains(
            blocks,
            block => block.SourceType == "query-focus" &&
                     block.Label.Contains("Signal direct", StringComparison.Ordinal) &&
                     block.Content.Contains("mentionnent directement", StringComparison.Ordinal));
        Assert.Contains(
            blocks,
            block => block.SourceType == "review-focus" &&
                     block.Content.Contains("business card", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            blocks.Where(block => block.SourceType == "review-focus"),
            block => block.Content.Contains("emotionally distant", StringComparison.OrdinalIgnoreCase));
        Assert.True(result.NeedsFocusedEvidence);
        Assert.True(result.DirectFocusedMatchCount >= 2);
    }

    [Fact]
    public async Task GetContextBlocksAsync_for_specific_question_without_direct_mentions_calls_out_gap()
    {
        using var culture = new CultureScope("en-US");
        var now = DateTimeOffset.UtcNow;
        var details = new TitleDetails(
            Summary: new TitleSummary(
                "tt0361748",
                "Inglourious Basterds",
                null,
                "movie",
                2009,
                8.4,
                1_600_000,
                2,
                2_900,
                new[] { "Adventure", "War" },
                "An alternate-history mission targets Nazi leadership.",
                null,
                Array.Empty<string>(),
                now,
                now),
            ReleaseDate: "2009-08-21",
            RuntimeMinutes: 153,
            Certificate: "R",
            ProductionStage: "Released",
            LatestTrailerId: null,
            Languages: new[] { "English" },
            Countries: new[] { "United States" },
            Lists: Array.Empty<ListMembership>(),
            Reviews: new[]
            {
                new ReviewSummary("rv1", "tt0361748", "critic1", 9, 60, 0, new DateOnly(2024, 1, 1), "Electric tension", "The opening is masterful and Christoph Waltz dominates the film."),
                new ReviewSummary("rv2", "tt0361748", "critic2", 8, 10, 0, new DateOnly(2024, 1, 2), "Crowd pleasing", "It is violent, funny, and extremely entertaining."),
            },
            RawJson: "{}");

        var repository = new FakeLibraryRepository
        {
            TitleDetails = details,
        };
        var service = new RetrievalService(repository);

        var result = await service.GetContextBlocksAsync(
            "tt0361748",
            "What do reviews say about the business card scene?",
            limit: 8);
        var blocks = result.Blocks;

        Assert.Contains(
            blocks,
            block => block.SourceType == "query-focus" &&
                     block.Content.Contains("No imported review directly mentions", StringComparison.Ordinal));
        Assert.DoesNotContain(blocks, block => block.SourceType == "review-focus");
        Assert.True(result.NeedsFocusedEvidence);
        Assert.Equal(0, result.DirectFocusedMatchCount);
    }
}
