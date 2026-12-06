using System.Globalization;
using System.Windows.Data;

namespace WallpaperApp.Converters;

/// <summary>布尔转透明度（true→1.0, false→0.45），用于禁用态淡化。</summary>
public sealed class BoolToOpacityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        return flag ? 1.0 : 0.45;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is double d && d >= 1.0;
    }
}
