using ImdbAiDesktop.Core.Localization;

namespace ImdbAiDesktop.Core.Models;

public sealed record AskProfileDefinition(
    AskResponseProfile Profile,
    string Label,
    string ReasoningEffort,
    string TextVerbosity,
    int RetrievalLimit,
    int MaxPromptBlockLength);

public static class OpenAiModels
{
    public const string DefaultPreferredModel = "gpt-5.4-mini";
    public const string LegacyDefaultPreferredModel = "gpt-4.1-mini";
    public const AskResponseProfile DefaultAskProfile = AskResponseProfile.Balanced;

    public static IReadOnlyList<AskProfileDefinition> GetAskProfiles() =>
    [
        new(
            AskResponseProfile.Fast,
            AppText.Get("AskProfile.FastLabel"),
            "none",
            "low",
            8,
            1200),
        new(
            AskResponseProfile.Balanced,
            AppText.Get("AskProfile.BalancedLabel"),
            "low",
            "low",
            10,
            1600),
        new(
            AskResponseProfile.Deep,
            AppText.Get("AskProfile.DeepLabel"),
            "medium",
            "medium",
            14,
            2200),
    ];

    public static AskProfileDefinition GetAskProfile(AskResponseProfile profile)
    {
        var profiles = GetAskProfiles();
        return profiles.FirstOrDefault(item => item.Profile == profile) ??
               profiles.First(item => item.Profile == DefaultAskProfile);
    }

    public static string NormalizePreferredModel(string? model)
    {
        return DefaultPreferredModel;
    }

    public static bool IsLegacyDefault(string? model)
    {
        return string.Equals(
            model?.Trim(),
            LegacyDefaultPreferredModel,
            StringComparison.OrdinalIgnoreCase);
    }
}
