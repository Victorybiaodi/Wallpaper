using System.Windows;
using System.Windows.Controls;

namespace WallpaperApp.Views.Controls;

/// <summary>常规/设置分段标签，通过 SelectedIndex 依赖属性驱动主窗口页面切换。</summary>
public partial class SegmentedTabs : UserControl
{
    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
        nameof(SelectedIndex),
        typeof(int),
        typeof(SegmentedTabs),
        new PropertyMetadata(0, OnSelectedIndexChanged));

    /// <summary>标签切换事件，参数为新的 SelectedIndex。</summary>
    public event EventHandler<int>? SelectedIndexChanged;

    /// <summary>0=常规，1=设置。</summary>
    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    public SegmentedTabs()
    {
        InitializeComponent();
        UpdateVisual();
    }

    private void TabGeneral_Click(object sender, RoutedEventArgs e) => SelectedIndex = 0;

    private void TabSettings_Click(object sender, RoutedEventArgs e) => SelectedIndex = 1;

    private static void OnSelectedIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SegmentedTabs tabs)
        {
            tabs.UpdateVisual();
            tabs.SelectedIndexChanged?.Invoke(tabs, tabs.SelectedIndex);
        }
    }

    private void UpdateVisual()
    {
        TabGeneral.Tag = SelectedIndex == 0 ? "Active" : "Inactive";
        TabSettings.Tag = SelectedIndex == 1 ? "Active" : "Inactive";
    }
}
