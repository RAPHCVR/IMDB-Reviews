using System.Globalization;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Core.Localization;

public sealed record AppUiLanguageOption(
    AppUiLanguage Value,
    string Label,
    string Description);

public static class AppLocalization
{
    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

    public static AppUiLanguage DefaultUiLanguage => AppUiLanguage.Auto;

    public static AppUiLanguage Normalize(AppUiLanguage value)
        => Enum.IsDefined(value) ? value : DefaultUiLanguage;

    public static AppUiLanguage Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DefaultUiLanguage;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "auto" => AppUiLanguage.Auto,
            "english" or "en" or "en-us" => AppUiLanguage.English,
            "french" or "fr" or "fr-fr" => AppUiLanguage.French,
            _ => DefaultUiLanguage,
        };
    }

    public static string ToStorageValue(AppUiLanguage value)
    {
        return Normalize(value) switch
        {
            AppUiLanguage.English => "en-US",
            AppUiLanguage.French => "fr-FR",
            _ => "auto",
        };
    }

    public static CultureInfo ResolveUiCulture(
        AppUiLanguage value,
        CultureInfo? systemCulture = null)
    {
        systemCulture ??= CultureInfo.CurrentUICulture;
        return Normalize(value) switch
        {
            AppUiLanguage.English => EnglishCulture,
            AppUiLanguage.French => FrenchCulture,
            _ => IsFrenchCulture(systemCulture) ? FrenchCulture : EnglishCulture,
        };
    }

    public static bool UsesFrenchText(CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentUICulture;
        return IsFrenchCulture(culture);
    }

    public static string ResolveDefaultLocale(CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (!string.IsNullOrWhiteSpace(culture.Name))
        {
            return culture.Name;
        }

        return ResolveUiCulture(DefaultUiLanguage, culture).Name;
    }

    public static string ResolveDefaultCountry(CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;

        try
        {
            var region = new RegionInfo(culture.Name);
            return region.TwoLetterISORegionName.ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            return IsFrenchCulture(culture) ? "FR" : "US";
        }
    }

    public static void ApplyCulture(
        AppUiLanguage value,
        CultureInfo? systemCulture = null)
    {
        var resolvedCulture = ResolveUiCulture(value, systemCulture);
        CultureInfo.DefaultThreadCurrentCulture = resolvedCulture;
        CultureInfo.DefaultThreadCurrentUICulture = resolvedCulture;
        CultureInfo.CurrentCulture = resolvedCulture;
        CultureInfo.CurrentUICulture = resolvedCulture;
    }

    public static IReadOnlyList<AppUiLanguageOption> GetUiLanguageOptions()
    {
        return
        [
            new(
                AppUiLanguage.Auto,
                AppText.Get("Language.AutoLabel"),
                AppText.Get("Language.AutoDescription")),
            new(
                AppUiLanguage.English,
                AppText.Get("Language.EnglishLabel"),
                AppText.Get("Language.EnglishDescription")),
            new(
                AppUiLanguage.French,
                AppText.Get("Language.FrenchLabel"),
                AppText.Get("Language.FrenchDescription")),
        ];
    }

    private static bool IsFrenchCulture(CultureInfo culture)
        => string.Equals(
            culture.TwoLetterISOLanguageName,
            "fr",
            StringComparison.OrdinalIgnoreCase);
}
