using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Tests.TestSupport;

namespace ImdbAiDesktop.Tests;

public sealed class CatalogTextTests
{
    [Fact]
    public void French_mode_localizes_catalog_labels_and_ask_profiles()
    {
        using var culture = new CultureScope("fr-FR");

        var profiles = OpenAiModels.GetAskProfiles().ToDictionary(profile => profile.Profile);

        Assert.Equal("Rapide", profiles[AskResponseProfile.Fast].Label);
        Assert.Equal("Equilibre", profiles[AskResponseProfile.Balanced].Label);
        Assert.Equal("Approfondi", profiles[AskResponseProfile.Deep].Label);
        Assert.Equal("Film", CatalogText.GetTitleTypeLabel("movie"));
        Assert.Equal("Serie TV", CatalogText.GetTitleTypeLabel("tvSeries"));
        Assert.Equal("Policier", CatalogText.GetGenreLabel("Crime"));
        Assert.Equal("Films les plus populaires", CatalogText.GetChartLabel("moviemeter"));
    }

    [Fact]
    public void English_mode_keeps_catalog_labels_readable()
    {
        using var culture = new CultureScope("en-US");

        Assert.Equal("Movie", CatalogText.GetTitleTypeLabel("movie"));
        Assert.Equal("TV series", CatalogText.GetTitleTypeLabel("tvSeries"));
        Assert.Equal("Crime", CatalogText.GetGenreLabel("Crime"));
        Assert.Equal("Most popular movies", CatalogText.GetChartLabel("moviemeter"));
    }
}
