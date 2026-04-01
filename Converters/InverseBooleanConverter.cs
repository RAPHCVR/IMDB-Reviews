using Microsoft.UI.Xaml.Data;

namespace ImdbAiDesktop.Converters;

public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => value is bool flag ? !flag : true;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => value is bool flag ? !flag : false;
}
