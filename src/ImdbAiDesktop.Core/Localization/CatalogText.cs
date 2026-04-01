using System.Globalization;

namespace ImdbAiDesktop.Core.Localization;

public static class CatalogText
{
    private static readonly IReadOnlyDictionary<string, string> EnglishTitleTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = "Title",
            ["movie"] = "Movie",
            ["tvseries"] = "TV series",
            ["tvminiseries"] = "TV mini-series",
            ["tvepisode"] = "TV episode",
            ["tvmovie"] = "TV movie",
            ["short"] = "Short",
            ["videogame"] = "Video game",
            ["tvspecial"] = "TV special",
            ["podcastseries"] = "Podcast series",
            ["podcastepisode"] = "Podcast episode",
            ["tv short"] = "TV short",
        };

    private static readonly IReadOnlyDictionary<string, string> FrenchTitleTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = "Titre",
            ["movie"] = "Film",
            ["tvseries"] = "Serie TV",
            ["tvminiseries"] = "Mini-serie TV",
            ["tvepisode"] = "Episode TV",
            ["tvmovie"] = "Telefilm",
            ["short"] = "Court metrage",
            ["videogame"] = "Jeu video",
            ["tvspecial"] = "Emission speciale TV",
            ["podcastseries"] = "Serie de podcasts",
            ["podcastepisode"] = "Episode de podcast",
            ["tv short"] = "Court format TV",
        };

    private static readonly IReadOnlyDictionary<string, string> EnglishGenres =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["action"] = "Action",
            ["adventure"] = "Adventure",
            ["animation"] = "Animation",
            ["biography"] = "Biography",
            ["comedy"] = "Comedy",
            ["crime"] = "Crime",
            ["documentary"] = "Documentary",
            ["drama"] = "Drama",
            ["family"] = "Family",
            ["fantasy"] = "Fantasy",
            ["film-noir"] = "Film-noir",
            ["history"] = "History",
            ["horror"] = "Horror",
            ["music"] = "Music",
            ["musical"] = "Musical",
            ["mystery"] = "Mystery",
            ["news"] = "News",
            ["reality-tv"] = "Reality TV",
            ["romance"] = "Romance",
            ["sci-fi"] = "Sci-Fi",
            ["sport"] = "Sport",
            ["talk-show"] = "Talk show",
            ["thriller"] = "Thriller",
            ["war"] = "War",
            ["western"] = "Western",
        };

    private static readonly IReadOnlyDictionary<string, string> FrenchGenres =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["action"] = "Action",
            ["adventure"] = "Aventure",
            ["animation"] = "Animation",
            ["biography"] = "Biographie",
            ["comedy"] = "Comedie",
            ["crime"] = "Policier",
            ["documentary"] = "Documentaire",
            ["drama"] = "Drame",
            ["family"] = "Famille",
            ["fantasy"] = "Fantastique",
            ["film-noir"] = "Film noir",
            ["history"] = "Historique",
            ["horror"] = "Horreur",
            ["music"] = "Musique",
            ["musical"] = "Comedie musicale",
            ["mystery"] = "Mystere",
            ["news"] = "Actualites",
            ["reality-tv"] = "Tele-realite",
            ["romance"] = "Romance",
            ["sci-fi"] = "Science-fiction",
            ["sport"] = "Sport",
            ["talk-show"] = "Talk-show",
            ["thriller"] = "Thriller",
            ["war"] = "Guerre",
            ["western"] = "Western",
        };

    private static readonly IReadOnlyDictionary<string, string> EnglishCharts =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["top"] = "Top rated movies",
            ["toptv"] = "Top rated TV shows",
            ["bottom"] = "Lowest rated movies",
            ["moviemeter"] = "Most popular movies",
            ["tvmeter"] = "Most popular TV shows",
        };

    private static readonly IReadOnlyDictionary<string, string> FrenchCharts =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["top"] = "Films les mieux notes",
            ["toptv"] = "Series TV les mieux notees",
            ["bottom"] = "Films les moins bien notes",
            ["moviemeter"] = "Films les plus populaires",
            ["tvmeter"] = "Series TV les plus populaires",
        };

    private static readonly Lazy<IReadOnlyDictionary<string, string>> LanguageLookup = new(BuildLanguageLookup);
    private static readonly Lazy<IReadOnlyDictionary<string, string>> CountryLookup = new(BuildCountryLookup);

    public static string GetTitleTypeLabel(string? titleType)
        => GetMappedValue(titleType, EnglishTitleTypes, FrenchTitleTypes);

    public static string GetGenreLabel(string? genre)
        => GetMappedValue(genre, EnglishGenres, FrenchGenres);

    public static string GetChartLabel(string? chart)
        => GetMappedValue(chart, EnglishCharts, FrenchCharts);

    public static string GetLanguageLabel(string? language)
        => GetLookupValue(LanguageLookup.Value, language);

    public static string GetCountryLabel(string? country)
        => GetLookupValue(CountryLookup.Value, country);

    public static string JoinGenreLabels(IEnumerable<string>? genres, string separator = " · ")
        => JoinLocalizedItems(genres, GetGenreLabel, separator);

    public static string JoinChartLabels(IEnumerable<string>? charts, string separator = " · ")
        => JoinLocalizedItems(charts, GetChartLabel, separator);

    public static string JoinLanguageLabels(IEnumerable<string>? languages, string separator = ", ")
        => JoinLocalizedItems(languages, GetLanguageLabel, separator);

    public static string JoinCountryLabels(IEnumerable<string>? countries, string separator = ", ")
        => JoinLocalizedItems(countries, GetCountryLabel, separator);

    private static string JoinLocalizedItems(
        IEnumerable<string>? values,
        Func<string?, string> map,
        string separator)
    {
        if (values is null)
        {
            return string.Empty;
        }

        return string.Join(
            separator,
            values
                .Select(map)
                .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static string GetMappedValue(
        string? value,
        IReadOnlyDictionary<string, string> englishValues,
        IReadOnlyDictionary<string, string> frenchValues)
    {
        var normalized = NormalizeKey(value);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        var dictionary = AppLocalization.UsesFrenchText() ? frenchValues : englishValues;
        if (dictionary.TryGetValue(normalized, out var mapped))
        {
            return mapped;
        }

        return englishValues.TryGetValue(normalized, out mapped)
            ? mapped
            : value!.Trim();
    }

    private static string GetLookupValue(IReadOnlyDictionary<string, string> lookup, string? value)
    {
        var normalized = NormalizeKey(value);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        return lookup.TryGetValue(normalized, out var mapped)
            ? mapped
            : value!.Trim();
    }

    private static IReadOnlyDictionary<string, string> BuildLanguageLookup()
    {
        var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures | CultureTypes.SpecificCultures))
        {
            if (string.IsNullOrWhiteSpace(culture.Name))
            {
                continue;
            }

            try
            {
                var labelCulture = culture.IsNeutralCulture
                    ? culture
                    : CultureInfo.GetCultureInfo(culture.TwoLetterISOLanguageName);

                AddLookupValue(lookup, labelCulture.Name, labelCulture.DisplayName);
                AddLookupValue(lookup, labelCulture.TwoLetterISOLanguageName, labelCulture.DisplayName);
                AddLookupValue(lookup, labelCulture.ThreeLetterISOLanguageName, labelCulture.DisplayName);
                AddLookupValue(lookup, labelCulture.EnglishName, labelCulture.DisplayName);
                AddLookupValue(lookup, labelCulture.NativeName, labelCulture.DisplayName);
            }
            catch (CultureNotFoundException)
            {
            }
        }

        return lookup;
    }

    private static IReadOnlyDictionary<string, string> BuildCountryLookup()
    {
        var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            if (string.IsNullOrWhiteSpace(culture.Name))
            {
                continue;
            }

            try
            {
                var region = new RegionInfo(culture.Name);
                AddLookupValue(lookup, region.Name, region.DisplayName);
                AddLookupValue(lookup, region.TwoLetterISORegionName, region.DisplayName);
                AddLookupValue(lookup, region.ThreeLetterISORegionName, region.DisplayName);
                AddLookupValue(lookup, region.EnglishName, region.DisplayName);
                AddLookupValue(lookup, region.NativeName, region.DisplayName);
            }
            catch (ArgumentException)
            {
            }
        }

        return lookup;
    }

    private static void AddLookupValue(IDictionary<string, string> lookup, string? key, string? value)
    {
        var normalizedKey = NormalizeKey(key);
        if (string.IsNullOrWhiteSpace(normalizedKey) || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        lookup.TryAdd(normalizedKey, value);
    }

    private static string NormalizeKey(string? value)
        => value?.Trim() ?? string.Empty;
}
