using System.Text.Json;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Infrastructure;

public sealed class SearchService(
    IWorkerProcessHost workerProcessHost,
    ILibraryRepository libraryRepository) : ISearchService
{
    public async Task<IReadOnlyList<DiscoverResult>> DiscoverAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var result = await workerProcessHost.RunAsync(
            new WorkerCommandRequest(
                "discover",
                new[]
                {
                    "--query",
                    query,
                    "--limit",
                    limit.ToString(),
                }),
            cancellationToken: cancellationToken);
        EnsureWorkerSucceeded(result, "IMDb discovery failed");

        return await MergeWithLibraryAsync(ParseDiscoverPayload(result), cancellationToken);
    }

    public async Task<IReadOnlyList<DiscoverResult>> AdvancedSearchAsync(
        AdvancedSearchOptions options,
        CancellationToken cancellationToken = default)
    {
        var arguments = new List<string>
        {
            "--limit",
            options.Limit.ToString(),
        };

        AddOptionalArgument(arguments, "--query", options.Query);
        AddOptionalArgument(arguments, "--genre", options.Genre);
        AddOptionalArgument(arguments, "--title-type", options.TitleType);
        AddOptionalArgument(arguments, "--min-year", options.MinYear?.ToString());
        AddOptionalArgument(arguments, "--max-year", options.MaxYear?.ToString());
        AddOptionalArgument(arguments, "--min-rating", options.MinRating?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        AddOptionalArgument(arguments, "--max-rating", options.MaxRating?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        AddOptionalArgument(arguments, "--chart", options.Chart);

        var result = await workerProcessHost.RunAsync(
            new WorkerCommandRequest("advanced-search", arguments),
            cancellationToken: cancellationToken);
        EnsureWorkerSucceeded(result, "IMDb advanced search failed");

        return await MergeWithLibraryAsync(ParseDiscoverPayload(result), cancellationToken);
    }

    public Task<LibrarySearchResult> SearchLibraryAsync(
        LibrarySearchQuery query,
        CancellationToken cancellationToken = default)
    {
        return libraryRepository.SearchLibraryAsync(query, cancellationToken);
    }

    private async Task<IReadOnlyList<DiscoverResult>> MergeWithLibraryAsync(
        IReadOnlyList<DiscoverResult> discoverResults,
        CancellationToken cancellationToken)
    {
        var ids = discoverResults
            .Select(item => item.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var summaries = await libraryRepository.GetTitleSummariesAsync(ids, cancellationToken);
        var existingIds = await libraryRepository.GetExistingTitleIdsAsync(ids, cancellationToken);
        return discoverResults
            .Select(item => MergeWithLocalSummary(item, summaries, existingIds))
            .ToArray();
    }

    private static IReadOnlyList<DiscoverResult> ParseDiscoverPayload(WorkerCommandResult result)
    {
        var payload = result.Events.LastOrDefault(item => item.EventType == "completed")?.PayloadJson;
        if (string.IsNullOrWhiteSpace(payload))
        {
            return Array.Empty<DiscoverResult>();
        }

        using var document = JsonDocument.Parse(payload);
        if (!document.RootElement.TryGetProperty("results", out var resultsElement))
        {
            return Array.Empty<DiscoverResult>();
        }

        var results = new List<DiscoverResult>();
        foreach (var element in resultsElement.EnumerateArray())
        {
            results.Add(
                new DiscoverResult(
                    Id: element.GetProperty("id").GetString() ?? string.Empty,
                    Name: element.GetProperty("name").GetString() ?? string.Empty,
                    ResultType: element.TryGetProperty("type", out var typeElement) ? typeElement.GetString() ?? "Title" : "Title",
                    Year: element.TryGetProperty("year", out var yearElement) && yearElement.ValueKind != JsonValueKind.Null ? yearElement.GetInt32() : null,
                    Description: element.TryGetProperty("description", out var descriptionElement) ? descriptionElement.GetString() : null,
                    Rank: element.TryGetProperty("rank", out var rankElement) && rankElement.ValueKind != JsonValueKind.Null ? rankElement.GetInt32() : 0,
                    ImageUrl: element.TryGetProperty("image_url", out var imageElement) ? imageElement.GetString() : null,
                    IsInLibrary: false,
                    Rating: GetOptionalDouble(element, "rating"),
                    VoteCount: GetOptionalInt(element, "vote_count"),
                    ReviewCount: GetOptionalInt(element, "review_count") ?? 0,
                    ImdbReviewCount: GetOptionalInt(element, "imdb_review_count"),
                    Charts: GetOptionalStringList(element, "charts"),
                    Genres: GetOptionalStringList(element, "genres"),
                    ImportableReviewCount: GetOptionalInt(element, "importable_review_count")));
        }

        return results;
    }

    private static void AddOptionalArgument(List<string> arguments, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            arguments.Add(name);
            arguments.Add(value);
        }
    }

    private static void EnsureWorkerSucceeded(WorkerCommandResult result, string operationLabel)
    {
        if (result.ExitCode == 0)
        {
            return;
        }

        throw WorkerCommandFailures.CreateException(result, operationLabel);
    }

    private static int? GetOptionalInt(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var property) && property.ValueKind != JsonValueKind.Null
            ? property.GetInt32()
            : null;
    }

    private static double? GetOptionalDouble(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var property) && property.ValueKind != JsonValueKind.Null
            ? property.GetDouble()
            : null;
    }

    private static IReadOnlyList<string> GetOptionalStringList(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        return property
            .EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString())
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Cast<string>()
            .ToArray();
    }

    private static DiscoverResult MergeWithLocalSummary(
        DiscoverResult result,
        IReadOnlyDictionary<string, TitleSummary> summaries,
        IReadOnlySet<string> existingIds)
    {
        if (!summaries.TryGetValue(result.Id, out var summary))
        {
            return result with { IsInLibrary = existingIds.Contains(result.Id) || result.IsInLibrary };
        }

        return result with
        {
            IsInLibrary = true,
            Name = string.IsNullOrWhiteSpace(result.Name) ? summary.Title : result.Name,
            ResultType = string.Equals(result.ResultType, "Title", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(summary.TitleType)
                ? summary.TitleType!
                : result.ResultType,
            Year = result.Year ?? summary.Year,
            Description = result.Description ?? summary.Plot,
            ImageUrl = result.ImageUrl ?? summary.ImageUrl,
            Rating = result.Rating ?? summary.Rating,
            VoteCount = result.VoteCount ?? summary.VoteCount,
            ReviewCount = summary.ReviewCount > 0 ? summary.ReviewCount : result.ReviewCount,
            ImdbReviewCount = result.ImdbReviewCount ?? summary.ImdbReviewCount,
            ImportableReviewCount = summary.ImportableReviewCount ?? result.ImportableReviewCount,
            Charts = MergeLists(result.Charts, summary.Charts),
            Genres = MergeLists(result.Genres, summary.Genres),
        };
    }

    private static IReadOnlyList<string>? MergeLists(
        IReadOnlyList<string>? primary,
        IReadOnlyList<string> secondary)
    {
        if (primary is { Count: > 0 })
        {
            return primary;
        }

        return secondary.Count == 0 ? Array.Empty<string>() : secondary;
    }
}
