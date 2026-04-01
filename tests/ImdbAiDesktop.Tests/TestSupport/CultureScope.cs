using System.Globalization;

namespace ImdbAiDesktop.Tests.TestSupport;

internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo originalCulture;
    private readonly CultureInfo originalUiCulture;

    public CultureScope(string cultureName)
        : this(CultureInfo.GetCultureInfo(cultureName))
    {
    }

    public CultureScope(CultureInfo culture)
    {
        originalCulture = CultureInfo.CurrentCulture;
        originalUiCulture = CultureInfo.CurrentUICulture;

        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        CultureInfo.CurrentUICulture = originalUiCulture;
    }
}
