using System.Globalization;
using System.Windows.Data;
using WallpaperApp.Models;

namespace WallpaperApp.Converters;

/// <summary>把枚举类型生成带中文显示名的下拉项集合。</summary>
public sealed class EnumItemsSourceConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var enumType = value as Type ?? value?.GetType();
        if (enumType is null || !enumType.IsEnum)
        {
            return Array.Empty<EnumItem>();
        }

        return Enum.GetValues(enumType)
            .Cast<Enum>()
            .Select(e => new EnumItem(e, GetDisplayName(e)))
            .ToArray();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    private static string GetDisplayName(Enum value)
    {
        return value switch
        {
            WallpaperFitMode.Fill => "填充",
            WallpaperFitMode.Fit => "适应",
            WallpaperFitMode.Center => "居中",
            WallpaperFitMode.Stretch => "拉伸",
            WallpaperFitMode.Tile => "平铺",
            ThemeMode.FollowSystem => "跟随系统",
            ThemeMode.Light => "浅色",
            ThemeMode.Dark => "深色",
            SourceKind.Wallhaven => "Wallhaven",
            SourceKind.Bing => "Bing 每日推荐",
            _ => value.ToString()
        };
    }

    /// <summary>下拉项：Value 为枚举值，Label 为中文名。</summary>
    public sealed record EnumItem(Enum Value, string Label);
}
