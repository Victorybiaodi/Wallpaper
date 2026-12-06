using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace WallpaperApp.Converters;

/// <summary>枚举值 ↔ 单选按钮勾选；ConverterParameter 传枚举名字符串。</summary>
public sealed class EnumToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value?.ToString() == parameter?.ToString();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is true && parameter is string name && Enum.TryParse(targetType, name, out var result))
        {
            return result;
        }

        return Binding.DoNothing;
    }
}
