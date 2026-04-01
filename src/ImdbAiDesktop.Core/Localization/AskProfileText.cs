using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Core.Localization;

public static class AskProfileText
{
    public static string GetProfileLabel(AskResponseProfile profile)
    {
        return profile switch
        {
            AskResponseProfile.Fast => AppText.Get("AskProfile.FastLabel"),
            AskResponseProfile.Deep => AppText.Get("AskProfile.DeepLabel"),
            _ => AppText.Get("AskProfile.BalancedLabel"),
        };
    }

    public static string GetProfileSummary(AskProfileDefinition profile)
    {
        return profile.Profile switch
        {
            AskResponseProfile.Fast => AppText.Get("Settings.AskProfileFast"),
            AskResponseProfile.Deep => AppText.Get("Settings.AskProfileDeep"),
            _ => AppText.Get("Settings.AskProfileBalanced"),
        };
    }

    public static string GetReasoningEffortText(string effort)
    {
        return NormalizeToken(effort) switch
        {
            "none" => AppText.Get("AskProfile.ReasoningNone"),
            "low" => AppText.Get("AskProfile.ReasoningLow"),
            "medium" => AppText.Get("AskProfile.ReasoningMedium"),
            "high" => AppText.Get("AskProfile.ReasoningHigh"),
            "xhigh" => AppText.Get("AskProfile.ReasoningXHigh"),
            _ => effort,
        };
    }

    public static string GetVerbosityText(string verbosity)
    {
        return NormalizeToken(verbosity) switch
        {
            "low" => AppText.Get("AskProfile.VerbosityLow"),
            "medium" => AppText.Get("AskProfile.VerbosityMedium"),
            "high" => AppText.Get("AskProfile.VerbosityHigh"),
            _ => verbosity,
        };
    }

    public static string BuildInlineSummary(AskProfileDefinition profile)
    {
        return AppText.Format(
            "AskProfile.InlineSummary",
            GetProfileLabel(profile.Profile),
            GetReasoningEffortText(profile.ReasoningEffort),
            GetVerbosityText(profile.TextVerbosity),
            profile.RetrievalLimit);
    }

    private static string NormalizeToken(string value)
        => value.Trim().ToLowerInvariant();
}
