namespace ImdbAiDesktop.Core.Localization;

public sealed class AppTextBinding
{
    public static AppTextBinding Current { get; } = new();

    public string LibraryImdbButton => AppText.Get("Library.ImdbButton");

    public string LibraryImportButton => AppText.Get("Library.ImportButton");

    public string LibraryOpenDetailsButton => AppText.Get("Library.OpenDetailsButton");

    public string LibraryRemoveLocalButton => AppText.Get("Library.RemoveLocalButton");

    public string LibraryImportQuickPreset => AppText.Get("Library.ImportQuickPreset");

    public string LibraryImportDeepPreset => AppText.Get("Library.ImportDeepPreset");

    public string LibraryImportAllPreset => AppText.Get("Library.ImportAllPreset");

    public string LibraryRatingMetricCaption => AppText.Get("Library.RatingMetricCaption");

    public string LibraryVotesMetricCaption => AppText.Get("Library.VotesMetricCaption");
}
