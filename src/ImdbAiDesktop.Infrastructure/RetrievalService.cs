using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Infrastructure;

public sealed class RetrievalService(ILibraryRepository libraryRepository) : IRetrievalService
{
    private static readonly string[] PositiveTokens =
    [
        "adore",
        "amazing",
        "beautiful",
        "brilliant",
        "emotional",
        "engaging",
        "excellent",
        "fantastic",
        "funny",
        "genial",
        "great",
        "impressive",
        "love",
        "loved",
        "magnifique",
        "masterpiece",
        "moving",
        "powerful",
        "strong",
        "touchant",
    ];

    private static readonly string[] NegativeTokens =
    [
        "awful",
        "bad",
        "bland",
        "boring",
        "confusing",
        "decevant",
        "disappointing",
        "dull",
        "ennuyeux",
        "faible",
        "flat",
        "hate",
        "hated",
        "mediocre",
        "mess",
        "mauvais",
        "poor",
        "predictable",
        "ratage",
        "terrible",
        "waste",
        "weak",
    ];

    private static readonly HashSet<string> GenericQueryTokens = new(StringComparer.Ordinal)
    {
        "about",
        "acteur",
        "actors",
        "actrice",
        "analysis",
        "analyse",
        "answer",
        "avis",
        "ceci",
        "cela",
        "celle",
        "celui",
        "comment",
        "dans",
        "des",
        "dette",
        "dit",
        "disent",
        "does",
        "est",
        "explain",
        "explanation",
        "explique",
        "film",
        "gens",
        "global",
        "give",
        "given",
        "how",
        "imdb",
        "info",
        "infos",
        "les",
        "leurs",
        "movie",
        "nous",
        "opinion",
        "opinions",
        "people",
        "pensent",
        "pourquoi",
        "pour",
        "pense",
        "que",
        "quel",
        "quelle",
        "quelles",
        "quels",
        "quoi",
        "rated",
        "rating",
        "ratings",
        "regarding",
        "review",
        "reviews",
        "said",
        "say",
        "says",
        "sont",
        "sur",
        "tell",
        "the",
        "this",
        "that",
        "those",
        "thoughts",
        "title",
        "titre",
        "understand",
        "what",
        "which",
        "why",
        "your",
    };

    private static readonly string[] SceneTokens =
    [
        "scene",
        "scenes",
        "sequence",
        "sequences",
        "moment",
        "moments",
        "passage",
        "passages",
    ];

    private static readonly string[] CharacterTokens =
    [
        "character",
        "characters",
        "hero",
        "heroes",
        "lead",
        "personnage",
        "personnages",
        "protagonist",
        "protagonists",
        "villain",
        "villains",
    ];

    private static readonly string[] EndingTokens =
    [
        "ending",
        "endings",
        "final",
        "finale",
        "finales",
        "fin",
        "endingscene",
    ];

    private static readonly string[] DialogueTokens =
    [
        "citation",
        "citations",
        "dialog",
        "dialogue",
        "dialogues",
        "line",
        "lines",
        "monologue",
        "monologues",
        "quote",
        "quotes",
        "replique",
        "repliques",
        "speech",
        "speeches",
    ];

    private static readonly HashSet<string> AbstractFocusTokens = new(StringComparer.Ordinal)
    {
        "agreement",
        "aligned",
        "consensus",
        "critical",
        "decalage",
        "desaccord",
        "disagreement",
        "divergence",
        "divergent",
        "ecart",
        "great",
        "hate",
        "hated",
        "histoire",
        "intrigue",
        "love",
        "loved",
        "mismatch",
        "negative",
        "note",
        "notes",
        "plot",
        "positive",
        "premise",
        "premisse",
        "rated",
        "rating",
        "ratings",
        "scenario",
        "scenar",
        "score",
        "scores",
        "story",
    };

    private static readonly (string Trigger, string[] Expansions)[] QueryPhraseExpansions =
    [
        (
            "carte de visite",
            ["carte de visite", "cartes de visite", "business card", "business cards"]),
        (
            "cartes de visite",
            ["carte de visite", "cartes de visite", "business card", "business cards"]),
        (
            "business card",
            ["business card", "business cards", "card scene"]),
        (
            "business cards",
            ["business card", "business cards", "card scene"]),
        (
            "scene finale",
            ["scene finale", "final scene", "ending scene", "ending"]),
        (
            "final scene",
            ["scene finale", "final scene", "ending scene", "ending"]),
        (
            "post generique",
            ["post generique", "post credit", "post credits", "post-credit"]),
        (
            "post credit",
            ["post generique", "post credit", "post credits", "post-credit"]),
    ];

    private const double DirectFocusThreshold = 1.15d;

    public async Task<RetrievalContextResult> GetContextBlocksAsync(
        string titleId,
        string query,
        int limit = 6,
        CancellationToken cancellationToken = default)
    {
        var details = await libraryRepository.GetTitleDetailsAsync(
            titleId,
            ReviewSortOption.HelpfulnessDescending,
            reviewKeyword: null,
            cancellationToken);

        if (details is null)
        {
            return new RetrievalContextResult(
                Blocks: Array.Empty<RetrievalContextBlock>(),
                NeedsFocusedEvidence: false,
                DirectFocusedMatchCount: 0,
                ImportedReviewCount: 0,
                ImdbReviewCount: null,
                ImportableReviewCount: null);
        }

        var useFrench = AppLocalization.UsesFrenchText();
        var queryAnalysis = AnalyzeQuery(query);
        var scoredReviews = details.Reviews
            .Select(review =>
            {
                var focusedSnippet = BuildFocusedSnippet(review, queryAnalysis);
                var focusScore = focusedSnippet?.Score ?? 0d;
                return new RankedReview(
                    review,
                    ScoreReview(review, queryAnalysis, focusScore),
                    InferTone(review),
                    focusScore,
                    focusedSnippet?.Text);
            })
            .OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.FocusScore)
            .ThenByDescending(item => item.Review.HelpfulUpVotes ?? 0)
            .ThenByDescending(item => item.Review.SubmissionDate)
            .ToArray();

        var directFocusedMatchCount = queryAnalysis.NeedsFocusedEvidence
            ? scoredReviews.Count(item => item.FocusScore >= DirectFocusThreshold &&
                                          !string.IsNullOrWhiteSpace(item.FocusSnippet))
            : 0;

        var blocks = new List<RetrievalContextBlock>
        {
            new(
                SourceType: "title-facts",
                SourceId: details.Summary.Id,
                TitleId: details.Summary.Id,
                Label: useFrench
                    ? $"{details.Summary.Title} - instantane de note"
                    : $"{details.Summary.Title} rating snapshot",
                Content: BuildTitleFacts(details, useFrench),
                Score: 1.000),
            new(
                SourceType: "review-corpus",
                SourceId: $"{details.Summary.Id}:corpus",
                TitleId: details.Summary.Id,
                Label: useFrench ? "Corpus local de reviews importees" : "Imported review corpus",
                Content: BuildReviewCorpusSnapshot(details, useFrench),
                Score: 0.985),
        };

        var consensusBlock = BuildConsensusBlock(details);
        if (!string.IsNullOrWhiteSpace(consensusBlock))
        {
            blocks.Add(
                new RetrievalContextBlock(
                    SourceType: "consensus",
                    SourceId: $"{details.Summary.Id}:consensus",
                    TitleId: details.Summary.Id,
                    Label: useFrench ? "Signal de consensus et de decalage" : "Consensus and mismatch signal",
                    Content: consensusBlock,
                    Score: 0.955));
        }

        var queryFocusBlock = BuildQueryFocusBlock(details, queryAnalysis, scoredReviews, directFocusedMatchCount, useFrench);
        if (queryFocusBlock is not null)
        {
            blocks.Add(queryFocusBlock);
        }

        if (!string.IsNullOrWhiteSpace(details.Summary.Plot))
        {
            blocks.Add(
                new RetrievalContextBlock(
                    SourceType: "plot",
                    SourceId: details.Summary.Id,
                    TitleId: details.Summary.Id,
                    Label: useFrench ? $"Resume du plot de {details.Summary.Title}" : $"{details.Summary.Title} plot",
                    Content: details.Summary.Plot!,
                    Score: queryAnalysis.HintsPlot ? 0.905 : 0.760));
        }

        var positiveBlock = BuildToneBlock(details, scoredReviews, ReviewTone.Positive, queryAnalysis, useFrench);
        if (positiveBlock is not null)
        {
            blocks.Add(positiveBlock);
        }

        var negativeBlock = BuildToneBlock(details, scoredReviews, ReviewTone.Negative, queryAnalysis, useFrench);
        if (negativeBlock is not null)
        {
            blocks.Add(negativeBlock);
        }

        var reservedReviewIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (queryAnalysis.NeedsFocusedEvidence)
        {
            var maxFocusedBlocks = Math.Max(2, Math.Min(4, limit / 3));
            foreach (var focusedReview in scoredReviews
                         .Where(item => item.FocusScore >= DirectFocusThreshold &&
                                        !string.IsNullOrWhiteSpace(item.FocusSnippet))
                         .Take(maxFocusedBlocks))
            {
                blocks.Add(
                    new RetrievalContextBlock(
                        SourceType: "review-focus",
                        SourceId: focusedReview.Review.Id,
                        TitleId: focusedReview.Review.TitleId,
                        Label: GetFocusedReviewLabel(focusedReview.Review, useFrench),
                        Content: BuildFocusedReviewBlock(focusedReview, useFrench),
                        Score: Math.Round(0.932 + Math.Min(0.04, focusedReview.FocusScore / 40d), 3)));
                reservedReviewIds.Add(focusedReview.Review.Id);
            }
        }

        var remainingSlots = Math.Max(limit - blocks.Count, 0);
        foreach (var rankedReview in scoredReviews
                     .Where(item => !reservedReviewIds.Contains(item.Review.Id))
                     .Take(remainingSlots))
        {
            blocks.Add(
                new RetrievalContextBlock(
                    SourceType: "review",
                    SourceId: rankedReview.Review.Id,
                    TitleId: rankedReview.Review.TitleId,
                    Label: rankedReview.Review.Summary ?? GetReviewLabel(rankedReview.Review, useFrench),
                    Content: BuildRawReviewBlock(rankedReview.Review, useFrench, rankedReview.FocusSnippet),
                    Score: rankedReview.Score));
        }

        var orderedBlocks = blocks
            .OrderByDescending(block => block.Score)
            .Take(limit)
            .ToArray();

        return new RetrievalContextResult(
            Blocks: orderedBlocks,
            NeedsFocusedEvidence: queryAnalysis.NeedsFocusedEvidence,
            DirectFocusedMatchCount: directFocusedMatchCount,
            ImportedReviewCount: details.Summary.ReviewCount,
            ImdbReviewCount: details.Summary.ImdbReviewCount,
            ImportableReviewCount: details.Summary.ImportableReviewCount);
    }

    private static string BuildTitleFacts(TitleDetails details, bool useFrench)
    {
        var parts = new List<string>
        {
            useFrench
                ? $"{details.Summary.Title} est classe comme {CatalogText.GetTitleTypeLabel(details.Summary.TitleType)}"
                : $"{details.Summary.Title} is a {CatalogText.GetTitleTypeLabel(details.Summary.TitleType)}",
        };

        if (details.Summary.Year is int year)
        {
            parts.Add(useFrench ? $"sorti en {year}" : $"released in {year}");
        }

        if (details.Summary.Rating is double rating)
        {
            if (details.Summary.VoteCount is int voteCount)
            {
                parts.Add(
                    useFrench
                        ? $"note actuelle {rating:0.0}/10 sur {FormatCompactNumber(voteCount)} votes IMDb"
                        : $"currently rated {rating:0.0}/10 from {FormatCompactNumber(voteCount)} IMDb votes");
            }
            else
            {
                parts.Add(
                    useFrench
                        ? $"note actuelle {rating:0.0}/10 sur IMDb"
                        : $"currently rated {rating:0.0}/10 on IMDb");
            }
        }

        if (details.Summary.ImdbReviewCount is int imdbReviewCount)
        {
            parts.Add(
                details.Summary.ReviewCount > 0
                    ? useFrench
                        ? $"avec {details.Summary.ReviewCount} review(s) importee(s) sur environ {FormatCompactNumber(imdbReviewCount)} review(s) IMDb"
                        : $"with {details.Summary.ReviewCount} imported reviews out of roughly {FormatCompactNumber(imdbReviewCount)} IMDb review(s)"
                    : useFrench
                        ? $"avec environ {FormatCompactNumber(imdbReviewCount)} review(s) IMDb disponibles"
                        : $"with roughly {FormatCompactNumber(imdbReviewCount)} IMDb review(s) available");
        }
        else if (details.Summary.ReviewCount > 0)
        {
            parts.Add(
                useFrench
                    ? $"avec {details.Summary.ReviewCount} review(s) importee(s) dans la bibliotheque locale"
                    : $"with {details.Summary.ReviewCount} imported review(s) in the local library");
        }

        var genres = details.Summary.Genres
            .Take(3)
            .Select(CatalogText.GetGenreLabel)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToArray();
        if (genres.Length > 0)
        {
            parts.Add(
                useFrench
                    ? $"dans des genres comme {string.Join(", ", genres)}"
                    : $"across genres such as {string.Join(", ", genres)}");
        }

        if (!string.IsNullOrWhiteSpace(details.Certificate))
        {
            parts.Add(useFrench ? $"avec une classification {details.Certificate}" : $"and a certificate of {details.Certificate}");
        }

        if (!string.IsNullOrWhiteSpace(details.ProductionStage))
        {
            parts.Add(useFrench ? $"Stade de production : {details.ProductionStage}." : $"Production stage: {details.ProductionStage}.");
        }

        return string.Join(" ", parts).Trim();
    }

    private static string BuildReviewCorpusSnapshot(TitleDetails details, bool useFrench)
    {
        var builder = new StringBuilder();
        var importedCount = details.Summary.ReviewCount;
        var imdbCount = details.Summary.ImdbReviewCount;
        var helpfulVotes = details.Reviews.Sum(review => Math.Max(review.HelpfulUpVotes ?? 0, 0));
        var authorRatings = details.Reviews
            .Where(review => review.AuthorRating.HasValue)
            .Select(review => review.AuthorRating!.Value)
            .ToArray();
        var earliestDate = details.Reviews
            .Where(review => review.SubmissionDate.HasValue)
            .Select(review => review.SubmissionDate!.Value)
            .DefaultIfEmpty()
            .Min();
        var latestDate = details.Reviews
            .Where(review => review.SubmissionDate.HasValue)
            .Select(review => review.SubmissionDate!.Value)
            .DefaultIfEmpty()
            .Max();

        if (imdbCount is > 0)
        {
            var coverageRatio = importedCount <= 0
                ? 0d
                : importedCount / (double)imdbCount.Value;
            builder.Append(
                importedCount > 0
                    ? AppText.Format(
                        "TitleDetails.CoverageImported",
                        FormatCompactNumber(importedCount),
                        FormatCompactNumber(imdbCount.Value),
                        coverageRatio.ToString("0.0%", CultureInfo.CurrentCulture))
                    : AppText.Format("TitleDetails.CoverageNoneImported", FormatCompactNumber(imdbCount.Value)));
            builder.Append(' ');

            if (details.Summary.ImportableReviewCount is int importableReviewCount &&
                importableReviewCount < imdbCount.Value &&
                importedCount >= importableReviewCount)
            {
                builder.Append(
                    useFrench
                        ? $"Le flux accessible s'epuise actuellement a {FormatCompactNumber(importableReviewCount)} review(s), meme si IMDb en annonce {FormatCompactNumber(imdbCount.Value)}. "
                        : $"The accessible review feed currently exhausts at {FormatCompactNumber(importableReviewCount)} review(s), even though IMDb reports {FormatCompactNumber(imdbCount.Value)}. ");
            }
        }
        else if (importedCount > 0)
        {
            builder.Append(AppText.Format("TitleDetails.CoverageLocalOnly", FormatCompactNumber(importedCount)));
            builder.Append(' ');
        }
        else
        {
            builder.Append(AppText.Get("TitleDetails.NoReviewCorpus"));
            builder.Append(' ');
        }

        if (authorRatings.Length > 0)
        {
            builder.Append(
                useFrench
                    ? $"La moyenne des notes auteur est de {authorRatings.Average():0.0}/10. "
                    : $"Author ratings average {authorRatings.Average():0.0}/10. ");
        }

        if (helpfulVotes > 0)
        {
            builder.Append(
                useFrench
                    ? $"Les reviews importees cumulent {FormatCompactNumber(helpfulVotes)} vote(s) utiles. "
                    : $"Imported reviews account for {FormatCompactNumber(helpfulVotes)} helpful vote(s). ");
        }

        if (earliestDate != default && latestDate != default)
        {
            builder.Append(
                useFrench
                    ? $"L'echantillon importe couvre {earliestDate:yyyy-MM-dd} a {latestDate:yyyy-MM-dd}. "
                    : $"The imported review sample spans {earliestDate:yyyy-MM-dd} to {latestDate:yyyy-MM-dd}. ");
        }

        builder.Append(GetCoverageGuidance(importedCount, imdbCount, useFrench));
        return builder.ToString().Trim();
    }

    private static string BuildConsensusBlock(TitleDetails details)
    {
        var importedRatings = details.Reviews
            .Where(review => review.AuthorRating.HasValue)
            .Select(review => review.AuthorRating!.Value)
            .ToArray();
        var imdbRating = details.Summary.Rating;

        if (importedRatings.Length == 0 && imdbRating is null)
        {
            return string.Empty;
        }

        if (importedRatings.Length == 0)
        {
            return AppText.Format("TitleDetails.ConsensusAggregateOnly", imdbRating);
        }

        var importedAverage = importedRatings.Average();
        if (imdbRating is null)
        {
            return AppText.Format("TitleDetails.ConsensusImportedOnly", importedAverage);
        }

        var delta = importedAverage - imdbRating.Value;
        var alignmentText = Math.Abs(delta) switch
        {
            < 0.5 => AppText.Get("TitleDetails.ConsensusAligned"),
            < 1.5 when delta > 0 => AppText.Get("TitleDetails.ConsensusSlightlyPositive"),
            < 1.5 => AppText.Get("TitleDetails.ConsensusSlightlyCritical"),
            _ when delta > 0 => AppText.Get("TitleDetails.ConsensusMateriallyPositive"),
            _ => AppText.Get("TitleDetails.ConsensusMateriallyCritical"),
        };

        return AppText.Format("TitleDetails.ConsensusBoth", imdbRating, importedAverage, alignmentText);
    }

    private static RetrievalContextBlock? BuildToneBlock(
        TitleDetails details,
        IReadOnlyList<RankedReview> rankedReviews,
        ReviewTone tone,
        QueryAnalysis queryAnalysis,
        bool useFrench)
    {
        var selected = rankedReviews
            .Where(item => item.Tone == tone)
            .OrderByDescending(item => queryAnalysis.NeedsFocusedEvidence ? item.FocusScore : 0d)
            .ThenByDescending(item => item.Score)
            .Take(4)
            .ToArray();
        if (selected.Length == 0)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder.AppendLine(
            tone == ReviewTone.Positive
                ? useFrench
                    ? "Signaux positifs recurrents dans les reviews importees :"
                    : "Recurring positive signals in imported reviews:"
                : useFrench
                    ? "Signaux critiques recurrents dans les reviews importees :"
                    : "Recurring critical signals in imported reviews:");

        foreach (var item in selected)
        {
            builder.Append("- ");
            builder.Append(FormatReviewLead(item.Review, useFrench));
            builder.Append(": ");
            var snippet = queryAnalysis.NeedsFocusedEvidence && item.FocusScore >= DirectFocusThreshold
                ? item.FocusSnippet
                : item.Review.Summary ?? item.Review.ReviewText;
            builder.AppendLine(TrimBlockText(snippet ?? item.Review.ReviewText, 240));
        }

        var label = tone == ReviewTone.Positive
            ? useFrench ? "Themes positifs des reviews" : "Positive review themes"
            : useFrench ? "Themes critiques des reviews" : "Critical review themes";
        var sourceId = tone == ReviewTone.Positive ? $"{details.Summary.Id}:positive" : $"{details.Summary.Id}:critical";
        var score = queryAnalysis.NeedsFocusedEvidence
            ? tone == ReviewTone.Positive ? 0.865 : 0.855
            : tone == ReviewTone.Positive ? 0.915 : 0.905;

        return new RetrievalContextBlock(
            SourceType: tone == ReviewTone.Positive ? "positive-signals" : "critical-signals",
            SourceId: sourceId,
            TitleId: details.Summary.Id,
            Label: label,
            Content: builder.ToString().Trim(),
            Score: score);
    }

    private static RetrievalContextBlock? BuildQueryFocusBlock(
        TitleDetails details,
        QueryAnalysis queryAnalysis,
        IReadOnlyList<RankedReview> rankedReviews,
        int directMatchCount,
        bool useFrench)
    {
        if (!queryAnalysis.NeedsFocusedEvidence)
        {
            return null;
        }

        var directMatches = rankedReviews
            .Where(item => item.FocusScore >= DirectFocusThreshold &&
                           !string.IsNullOrWhiteSpace(item.FocusSnippet))
            .Take(3)
            .ToArray();

        var builder = new StringBuilder();
        if (directMatchCount == 0)
        {
            builder.Append(
                useFrench
                    ? "Aucune review importee ne mentionne directement la scene, le personnage ou le detail demande avec un match lexical proche. Reponds a partir du contexte plus large et signale explicitement cette limite."
                    : "No imported review directly mentions the requested scene, character, or detail with a close lexical match. Answer from the broader context and name that limit explicitly.");
        }
        else
        {
            var coverageText = directMatchCount switch
            {
                >= 8 => useFrench
                    ? "Le signal direct est large dans les reviews importees."
                    : "Direct evidence is broad across the imported reviews.",
                >= 4 => useFrench
                    ? "Le signal direct est present, mais reste partiel."
                    : "Direct evidence is present, but still partial.",
                _ => useFrench
                    ? "Le signal direct existe, mais il reste etroit."
                    : "Direct evidence exists, but it is still narrow.",
            };

            builder.Append(
                useFrench
                    ? $"{directMatchCount} review(s) importee(s) mentionnent directement le focus de la question. {coverageText}"
                    : $"{directMatchCount} imported review(s) directly mention the question focus. {coverageText}");

            foreach (var item in directMatches)
            {
                builder.AppendLine();
                builder.Append("- ");
                builder.Append(FormatReviewLead(item.Review, useFrench));
                builder.Append(": ");
                builder.Append(TrimBlockText(item.FocusSnippet!, 220));
            }
        }

        return new RetrievalContextBlock(
            SourceType: "query-focus",
            SourceId: $"{details.Summary.Id}:query-focus",
            TitleId: details.Summary.Id,
            Label: useFrench ? "Signal direct sur la question" : "Direct question signal",
            Content: builder.ToString().Trim(),
            Score: directMatchCount > 0 ? 0.968 : 0.942);
    }

    private static string BuildRawReviewBlock(ReviewSummary review, bool useFrench, string? focusedSnippet = null)
    {
        var builder = new StringBuilder();
        builder.Append(FormatReviewLead(review, useFrench));
        builder.Append(". ");
        builder.Append(TrimBlockText(focusedSnippet ?? review.ReviewText, focusedSnippet is null ? 1000 : 560));
        return builder.ToString().Trim();
    }

    private static string BuildFocusedReviewBlock(RankedReview rankedReview, bool useFrench)
    {
        var builder = new StringBuilder();
        builder.Append(FormatReviewLead(rankedReview.Review, useFrench));
        builder.Append(". ");
        builder.Append(useFrench ? "Extrait aligne sur la question : " : "Query-aligned excerpt: ");
        builder.Append(TrimBlockText(rankedReview.FocusSnippet ?? rankedReview.Review.ReviewText, 520));
        return builder.ToString().Trim();
    }

    private static string FormatReviewLead(ReviewSummary review, bool useFrench)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(review.AuthorNickname))
        {
            parts.Add(review.AuthorNickname!);
        }

        if (review.AuthorRating is double authorRating)
        {
            parts.Add($"{authorRating:0.#}/10");
        }

        if (review.HelpfulUpVotes is > 0)
        {
            parts.Add(useFrench ? $"{review.HelpfulUpVotes} utiles" : $"{review.HelpfulUpVotes} helpful");
        }

        if (review.SubmissionDate is DateOnly submissionDate)
        {
            parts.Add(submissionDate.ToString("yyyy-MM-dd"));
        }

        return parts.Count == 0 ? (useFrench ? "Review IMDb" : "IMDb review") : string.Join(" · ", parts);
    }

    private static string GetReviewLabel(ReviewSummary review, bool useFrench)
    {
        var fallbackAuthor = string.IsNullOrWhiteSpace(review.AuthorNickname)
            ? (useFrench ? "utilisateur IMDb" : "IMDb user")
            : review.AuthorNickname!;

        return useFrench ? $"Review de {fallbackAuthor}" : $"Review by {fallbackAuthor}";
    }

    private static string GetFocusedReviewLabel(ReviewSummary review, bool useFrench)
    {
        var fallbackAuthor = string.IsNullOrWhiteSpace(review.AuthorNickname)
            ? (useFrench ? "utilisateur IMDb" : "IMDb user")
            : review.AuthorNickname!;

        return useFrench ? $"Extrait cible de {fallbackAuthor}" : $"Focused excerpt from {fallbackAuthor}";
    }

    private static QueryAnalysis AnalyzeQuery(string query)
    {
        var normalizedQuery = NormalizeForMatching(query);
        var phrases = ExtractQueryPhrases(query, normalizedQuery);
        var tokens = ExtractQueryTokens(normalizedQuery, phrases);
        var focusTokens = tokens
            .Where(IsFocusToken)
            .Take(10)
            .ToArray();
        var concreteFocusTokens = focusTokens
            .Where(IsConcreteFocusToken)
            .ToArray();
        var hintsPlot = QueryHintsPlot(tokens);
        var hintsScene = tokens.Any(token => SceneTokens.Contains(token, StringComparer.Ordinal));
        var hintsCharacter = tokens.Any(token => CharacterTokens.Contains(token, StringComparer.Ordinal));
        var hintsEnding = tokens.Any(token => EndingTokens.Contains(token, StringComparer.Ordinal));
        var hintsDialogue = tokens.Any(token => DialogueTokens.Contains(token, StringComparer.Ordinal));
        var needsFocusedEvidence = phrases.Count > 0 ||
                                   hintsScene ||
                                   hintsCharacter ||
                                   hintsEnding ||
                                   hintsDialogue ||
                                   (!hintsPlot && concreteFocusTokens.Length >= 2);

        return new QueryAnalysis(
            tokens,
            focusTokens,
            concreteFocusTokens,
            phrases,
            needsFocusedEvidence,
            hintsPlot);
    }

    private static IReadOnlyList<string> ExtractQueryTokens(string normalizedQuery, IReadOnlyList<string> phrases)
    {
        if (string.IsNullOrWhiteSpace(normalizedQuery))
        {
            return Array.Empty<string>();
        }

        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawToken in normalizedQuery.Split(
                     new[] { ' ', '\r', '\n', '\t', ',', '.', ';', ':', '?', '!', '\'', '\"', '(', ')', '[', ']', '{', '}', '/', '\\', '|', '-', '’' },
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (rawToken.Length < 3 || ShouldIgnoreQueryToken(rawToken))
            {
                continue;
            }

            AddTokenWithVariants(tokens, rawToken);
            foreach (var expandedToken in ExpandQueryToken(rawToken))
            {
                AddTokenWithVariants(tokens, expandedToken);
            }
        }

        foreach (var phrase in phrases)
        {
            foreach (var phraseToken in phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                AddTokenWithVariants(tokens, phraseToken);
            }
        }

        return tokens.ToArray();
    }

    private static IEnumerable<string> ExpandQueryToken(string token)
    {
        return token switch
        {
            "intrigue" or "histoire" or "scenario" or "scenar" or "premisse" => ["plot", "story", "premise"],
            "note" or "notes" or "notation" or "score" or "scores" => ["rating", "ratings", "rated"],
            "avis" or "review" or "reviews" or "critique" or "critiques" => ["review", "reviews"],
            "consensus" or "alignement" or "accord" => ["consensus", "agreement", "aligned"],
            "decalage" or "ecart" or "desaccord" or "divergence" => ["mismatch", "disagreement", "divergent"],
            "aime" or "aiment" or "adore" or "adorent" or "positif" or "positive" or "positives" => ["love", "loved", "positive", "great"],
            "deteste" or "detestent" or "negatif" or "negative" or "negatives" => ["hate", "hated", "negative", "bad"],
            "scene" or "scenes" or "sequence" or "sequences" or "moment" or "moments" => ["scene", "sequence", "moment"],
            "personnage" or "personnages" => ["character", "characters", "protagonist", "lead"],
            "fin" or "final" or "finale" => ["ending", "finale", "final"],
            "citation" or "citations" or "quote" or "quotes" or "dialogue" or "dialogues" or "replique" or "repliques" or "line" or "lines" => ["quote", "quotes", "line", "lines", "dialogue", "speech"],
            "carte" or "cartes" or "visite" or "visites" => ["business", "card", "cards"],
            _ => Array.Empty<string>(),
        };
    }

    private static double ScoreReview(ReviewSummary review, QueryAnalysis queryAnalysis, double focusScore)
    {
        var score = 0.32d;
        if (review.AuthorRating is double authorRating)
        {
            score += Math.Clamp(authorRating / 18d, 0d, 0.55);
        }

        if ((review.HelpfulUpVotes ?? 0) > 0)
        {
            score += Math.Min(0.22, Math.Log10((review.HelpfulUpVotes ?? 0) + 1) / 5d);
        }

        if ((review.HelpfulDownVotes ?? 0) > 0)
        {
            score -= Math.Min(0.08, Math.Log10((review.HelpfulDownVotes ?? 0) + 1) / 12d);
        }

        if (review.SubmissionDate is DateOnly submissionDate)
        {
            var daysOld = Math.Max(1, DateOnly.FromDateTime(DateTime.UtcNow).DayNumber - submissionDate.DayNumber);
            score += Math.Max(0d, 0.08 - (Math.Min(daysOld, 3650) / 3650d) * 0.08);
        }

        if (queryAnalysis.Tokens.Count > 0)
        {
            var summary = NormalizeForMatching(review.Summary ?? string.Empty);
            var haystack = NormalizeForMatching($"{review.Summary} {review.ReviewText}");
            var tokenMatches = queryAnalysis.Tokens.Count(token => haystack.Contains(token, StringComparison.Ordinal));
            var focusTokenMatches = queryAnalysis.ConcreteFocusTokens.Count(token => haystack.Contains(token, StringComparison.Ordinal));
            var phraseMatches = queryAnalysis.Phrases.Count(phrase => haystack.Contains(phrase, StringComparison.Ordinal));
            var summaryMatches = queryAnalysis.ConcreteFocusTokens.Count(token => summary.Contains(token, StringComparison.Ordinal)) +
                                 queryAnalysis.Phrases.Count(phrase => summary.Contains(phrase, StringComparison.Ordinal));
            score += Math.Min(0.22, tokenMatches * 0.04);
            score += Math.Min(0.22, focusTokenMatches * 0.06);
            score += Math.Min(0.24, phraseMatches * 0.10);
            score += Math.Min(0.12, summaryMatches * 0.05);
        }

        if (queryAnalysis.NeedsFocusedEvidence)
        {
            score += Math.Min(0.42, focusScore / 8d);
            if (focusScore < DirectFocusThreshold && queryAnalysis.ConcreteFocusTokens.Count > 0)
            {
                score -= 0.03;
            }
        }

        return Math.Round(score, 3);
    }

    private static ReviewTone InferTone(ReviewSummary review)
    {
        if (review.AuthorRating is >= 8)
        {
            return ReviewTone.Positive;
        }

        if (review.AuthorRating is <= 4)
        {
            return ReviewTone.Negative;
        }

        var text = NormalizeForMatching($"{review.Summary} {review.ReviewText}");
        var positiveHits = PositiveTokens.Count(token => text.Contains(token, StringComparison.Ordinal));
        var negativeHits = NegativeTokens.Count(token => text.Contains(token, StringComparison.Ordinal));
        return positiveHits == negativeHits
            ? ReviewTone.Mixed
            : positiveHits > negativeHits
                ? ReviewTone.Positive
                : ReviewTone.Negative;
    }

    private static FocusedSnippet? BuildFocusedSnippet(ReviewSummary review, QueryAnalysis queryAnalysis)
    {
        if (!queryAnalysis.NeedsFocusedEvidence)
        {
            return null;
        }

        var bestSummaryScore = ScoreTextAgainstQuery(review.Summary, queryAnalysis);
        var sentences = SplitIntoSentences(review.ReviewText);
        var sentenceScores = sentences
            .Select(sentence => ScoreTextAgainstQuery(sentence, queryAnalysis))
            .ToArray();

        var bestSentenceIndex = Array.FindIndex(sentenceScores, score => score == sentenceScores.DefaultIfEmpty().Max());
        var bestSentenceScore = bestSentenceIndex >= 0 ? sentenceScores[bestSentenceIndex] : 0d;

        if (bestSummaryScore <= 0d && bestSentenceScore <= 0d)
        {
            return null;
        }

        if (bestSummaryScore >= bestSentenceScore)
        {
            return new FocusedSnippet(TrimBlockText(review.Summary!, 320), Math.Round(bestSummaryScore + 0.15d, 3));
        }

        var excerpt = ExpandSentenceWindow(sentences, sentenceScores, bestSentenceIndex);
        return new FocusedSnippet(TrimBlockText(excerpt, 420), Math.Round(bestSentenceScore, 3));
    }

    private static double ScoreTextAgainstQuery(string? text, QueryAnalysis queryAnalysis)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0d;
        }

        var normalized = NormalizeForMatching(text);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return 0d;
        }

        var phraseMatches = queryAnalysis.Phrases.Count(phrase => normalized.Contains(phrase, StringComparison.Ordinal));
        var focusTokenMatches = queryAnalysis.ConcreteFocusTokens.Count(token => normalized.Contains(token, StringComparison.Ordinal));
        var tokenMatches = queryAnalysis.Tokens.Count(token => normalized.Contains(token, StringComparison.Ordinal));
        var score = phraseMatches * 1.8d + focusTokenMatches * 0.75d + tokenMatches * 0.25d;
        if (phraseMatches > 0 && focusTokenMatches > 0)
        {
            score += 0.4d;
        }

        return score;
    }

    private static IReadOnlyList<string> ExtractQueryPhrases(string query, string normalizedQuery)
    {
        var phrases = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(normalizedQuery))
        {
            return Array.Empty<string>();
        }

        foreach (Match match in Regex.Matches(query, "[\"“”](?<phrase>[^\"“”]{3,80})[\"“”]"))
        {
            var phrase = NormalizeForMatching(match.Groups["phrase"].Value);
            if (phrase.Length >= 3)
            {
                phrases.Add(phrase);
            }
        }

        foreach (var (trigger, expansions) in QueryPhraseExpansions)
        {
            if (!normalizedQuery.Contains(trigger, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var expansion in expansions)
            {
                var phrase = NormalizeForMatching(expansion);
                if (phrase.Length >= 3)
                {
                    phrases.Add(phrase);
                }
            }
        }

        return phrases.ToArray();
    }

    private static string ExpandSentenceWindow(IReadOnlyList<string> sentences, IReadOnlyList<double> sentenceScores, int bestIndex)
    {
        if (bestIndex < 0 || bestIndex >= sentences.Count)
        {
            return string.Empty;
        }

        var start = bestIndex;
        var end = bestIndex;
        var snippet = sentences[bestIndex].Trim();

        if (bestIndex > 0 && (sentenceScores[bestIndex - 1] > 0.45d || snippet.Length < 120))
        {
            start = bestIndex - 1;
        }

        if (bestIndex + 1 < sentences.Count && (sentenceScores[bestIndex + 1] > 0.45d || snippet.Length < 160))
        {
            end = bestIndex + 1;
        }

        var builder = new StringBuilder();
        for (var index = start; index <= end; index++)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(sentences[index].Trim());
        }

        return builder.ToString().Trim();
    }

    private static IReadOnlyList<string> SplitIntoSentences(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        return Regex.Split(value.ReplaceLineEndings(" ").Trim(), @"(?<=[\.\!\?])\s+")
            .Select(segment => segment.Trim())
            .Where(segment => !string.IsNullOrWhiteSpace(segment))
            .ToArray();
    }

    private static void AddTokenWithVariants(ISet<string> tokens, string token)
    {
        if (token.Length < 3 || ShouldIgnoreQueryToken(token))
        {
            return;
        }

        tokens.Add(token);

        if (token.EndsWith("s", StringComparison.Ordinal) && token.Length > 4)
        {
            tokens.Add(token[..^1]);
        }

        if (token.EndsWith("es", StringComparison.Ordinal) && token.Length > 5)
        {
            tokens.Add(token[..^2]);
        }
    }

    private static bool ShouldIgnoreQueryToken(string token)
        => GenericQueryTokens.Contains(token);

    private static bool IsFocusToken(string token)
        => token.Length >= 4 && !GenericQueryTokens.Contains(token);

    private static bool IsConcreteFocusToken(string token)
        => IsFocusToken(token) && !AbstractFocusTokens.Contains(token);

    private static bool QueryHintsPlot(IReadOnlyList<string> queryTokens)
        => queryTokens.Any(IsPlotToken);

    private static bool IsPlotToken(string token)
    {
        return token.Contains("plot", StringComparison.Ordinal) ||
               token.Contains("story", StringComparison.Ordinal) ||
               token.Contains("premis", StringComparison.Ordinal) ||
               token.Contains("scenar", StringComparison.Ordinal) ||
               token.Contains("intrigue", StringComparison.Ordinal) ||
               token.Contains("histoire", StringComparison.Ordinal);
    }

    private static string GetCoverageGuidance(int importedCount, int? imdbCount, bool useFrench)
    {
        if (importedCount <= 0)
        {
            return useFrench
                ? "Un import plus profond ameliorerait sensiblement les reponses ancrees."
                : "Deep import will materially improve grounded answers.";
        }

        if (imdbCount is > 0)
        {
            var coverageRatio = importedCount / (double)imdbCount.Value;
            if (coverageRatio >= 0.20 || importedCount >= 250)
            {
                return useFrench
                    ? "Le corpus local est deja large pour les questions ancrees."
                    : "This is a broad local corpus for grounded Ask prompts.";
            }

            if (coverageRatio >= 0.08 || importedCount >= 120)
            {
                return useFrench
                    ? "Le corpus local donne deja une bonne direction, mais ne couvre pas encore tout l'univers des reviews IMDb."
                    : "This is a directional local corpus: enough for recurring themes, but not the full review universe.";
            }

            return useFrench
                ? "L'echantillon local reste leger face au corpus complet de reviews IMDb."
                : "This is still a light local sample relative to IMDb's full review corpus.";
        }

        return importedCount >= 120
            ? useFrench
                ? "Le corpus local est deja large pour les questions ancrees."
                : "This is a broad local corpus for grounded Ask prompts."
            : importedCount >= 40
                ? useFrench
                    ? "Le corpus local reste directionnel, mais il suffit deja pour faire ressortir des themes repetes."
                    : "This is a directional local corpus: enough for repeated themes."
                : useFrench
                    ? "L'echantillon local reste encore petit."
                    : "This is still a small local sample.";
    }

    private static string TrimBlockText(string value, int maxLength)
    {
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength
            ? normalized
            : $"{normalized[..maxLength].Trim()}...";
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

    private static string NormalizeForMatching(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(character);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character) || char.IsWhiteSpace(character))
            {
                builder.Append(character);
            }
            else if (character is '-' or '_')
            {
                builder.Append(' ');
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private sealed record RankedReview(
        ReviewSummary Review,
        double Score,
        ReviewTone Tone,
        double FocusScore,
        string? FocusSnippet);

    private sealed record FocusedSnippet(
        string Text,
        double Score);

    private sealed record QueryAnalysis(
        IReadOnlyList<string> Tokens,
        IReadOnlyList<string> FocusTokens,
        IReadOnlyList<string> ConcreteFocusTokens,
        IReadOnlyList<string> Phrases,
        bool NeedsFocusedEvidence,
        bool HintsPlot);

    private enum ReviewTone
    {
        Positive,
        Negative,
        Mixed,
    }
}
