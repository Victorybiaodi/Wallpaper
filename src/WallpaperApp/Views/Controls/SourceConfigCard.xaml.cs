using System.Windows;
using System.Windows.Controls;
using WallpaperApp.Models;

namespace WallpaperApp.Views.Controls;

/// <summary>
/// 单套来源配置卡片：Wallhaven/Bing 切换（选 Bing 隐藏 Wallhaven 字段）、
/// 级别全选/半选、Tag 增删、尺寸。DataContext 为 SourceConfigViewModel。
/// </summary>
public partial class SourceConfigCard : UserControl
{
    /// <summary>来源下拉项（Value=枚举，Label=中文显示）。</summary>
    public static readonly DependencyProperty SourceKindsProperty = DependencyProperty.Register(
        nameof(SourceKinds), typeof(SourceKindOption[]), typeof(SourceConfigCard),
        new PropertyMetadata(new[]
        {
            new SourceKindOption(SourceKind.Wallhaven, "Wallhaven"),
            new SourceKindOption(SourceKind.Bing, "Bing 每日推荐")
        }));

    public SourceKindOption[] SourceKinds
    {
        get => (SourceKindOption[])GetValue(SourceKindsProperty);
        set => SetValue(SourceKindsProperty, value);
    }

    /// <summary>尺寸下拉项。</summary>
    public static readonly DependencyProperty SizesProperty = DependencyProperty.Register(
        nameof(Sizes), typeof(string[]), typeof(SourceConfigCard),
        new PropertyMetadata(new[] { "1920x1080", "1920x1680", "2560x1440", "2560x1600", "3840x2160" }));

    public string[] Sizes
    {
        get => (string[])GetValue(SizesProperty);
        set => SetValue(SizesProperty, value);
    }

    public SourceConfigCard()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        UpdateFieldsVisibility();
    }

    private void SourceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateFieldsVisibility();
    }

    private void UpdateFieldsVisibility()
    {
        var isWallhaven = SourceCombo.SelectedValue is SourceKind kind
            ? kind == SourceKind.Wallhaven
            : true;
        WallhavenFields.Visibility = isWallhaven ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>来源下拉项载体。</summary>
    public sealed record SourceKindOption(SourceKind Value, string Label);
}
