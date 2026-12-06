using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WallpaperApp.Models;
using WallpaperApp.ViewModels;

namespace WallpaperApp.Views.Controls;

/// <summary>
/// 顶部预览控件：用系统当前显示器分辨率虚拟一台电脑屏幕，壁纸按真实适应效果
/// 完整显示在屏幕内，便于查看"桌面上的实际观感"。通过 DataContext 绑定 MainViewModel。
/// </summary>
public partial class HeroPreview : UserControl
{
    // Viewbox 内屏幕逻辑尺寸基准；实际比例由显示器分辨率决定。
    private const double ScreenLogicalHeight = 360;
    private double _screenAspect = 16.0 / 9.0;

    public HeroPreview()
    {
        InitializeComponent();
        _screenAspect = ReadScreenAspect();
        ApplyScreenAspect();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => { _screenAspect = ReadScreenAspect(); ApplyScreenAspect(); RefreshIfVm(); };
    }

    /// <summary>读取主显示器分辨率宽高比（DPI 无关，比例一致）。</summary>
    private static double ReadScreenAspect()
    {
        try
        {
            var w = SystemParameters.PrimaryScreenWidth;
            var h = SystemParameters.PrimaryScreenHeight;
            if (w > 0 && h > 0) return w / h;
        }
        catch
        {
            // ignore
        }
        return 16.0 / 9.0;
    }

    private void ApplyScreenAspect()
    {
        ScreenSurface.Width = ScreenLogicalHeight * _screenAspect;
        ScreenSurface.Height = ScreenLogicalHeight;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MainViewModel oldVm) oldVm.PropertyChanged -= Vm_PropertyChanged;
        if (e.NewValue is MainViewModel vm)
        {
            vm.PropertyChanged += Vm_PropertyChanged;
            Refresh(vm);
        }
    }

    private void RefreshIfVm()
    {
        if (DataContext is MainViewModel vm) Refresh(vm);
    }

    private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not MainViewModel vm) return;
        if (e.PropertyName is nameof(MainViewModel.PreviewImage)
            or nameof(MainViewModel.PreviewInfo)
            or nameof(MainViewModel.CurrentWallpaper)
            or nameof(MainViewModel.HasError)
            or nameof(MainViewModel.ErrorText)
            or nameof(MainViewModel.IsBusy))
        {
            // 防御性修复（Bug5）：即使 ViewModel 的某个属性未来在后台线程被更新，
            // 也必须先封送回 UI 线程再访问 DependencyObject，避免跨线程 SetValue 崩溃。
            if (Dispatcher.CheckAccess())
            {
                Refresh(vm);
            }
            else
            {
                Dispatcher.InvokeAsync(() => Refresh(vm));
            }
        }
    }

    private void Refresh(MainViewModel vm)
    {
        var hasImage = vm.PreviewImage is not null;
        Placeholder.Visibility = hasImage ? Visibility.Collapsed : Visibility.Visible;
        ScreenViewbox.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
        HeroImage.Source = vm.PreviewImage;

        if (hasImage && vm.CurrentWallpaper is not null)
        {
            ApplyFit(vm.CurrentWallpaper.FitMode);
        }

        InfoText.Text = vm.PreviewInfo;
        ErrorBar.Visibility = vm.HasError ? Visibility.Visible : Visibility.Collapsed;
        ErrorText.Text = vm.ErrorText;
        ChangeButton.IsEnabled = !vm.IsBusy;
        ChangeButton.Content = vm.IsBusy ? "处理中…" : "🔄 换一张";
    }

    /// <summary>WPF 的 Stretch 组合近似映射 Windows 5 种壁纸适应效果。</summary>
    private void ApplyFit(WallpaperFitMode mode)
    {
        switch (mode)
        {
            case WallpaperFitMode.Fill:      // 填充：铺满并裁切
                HeroImage.Stretch = Stretch.UniformToFill;
                HeroImage.HorizontalAlignment = HorizontalAlignment.Center;
                HeroImage.VerticalAlignment = VerticalAlignment.Center;
                break;
            case WallpaperFitMode.Fit:       // 适应：完整显示，可能留黑边
                HeroImage.Stretch = Stretch.Uniform;
                HeroImage.HorizontalAlignment = HorizontalAlignment.Center;
                HeroImage.VerticalAlignment = VerticalAlignment.Center;
                break;
            case WallpaperFitMode.Center:    // 居中：原尺寸不缩放
                HeroImage.Stretch = Stretch.None;
                HeroImage.HorizontalAlignment = HorizontalAlignment.Center;
                HeroImage.VerticalAlignment = VerticalAlignment.Center;
                break;
            case WallpaperFitMode.Stretch:   // 拉伸：铺满且变形
                HeroImage.Stretch = Stretch.Fill;
                HeroImage.HorizontalAlignment = HorizontalAlignment.Stretch;
                HeroImage.VerticalAlignment = VerticalAlignment.Stretch;
                break;
            case WallpaperFitMode.Tile:      // 平铺：以填充近似（WPF Image 无原生平铺）
            default:
                HeroImage.Stretch = Stretch.UniformToFill;
                HeroImage.HorizontalAlignment = HorizontalAlignment.Center;
                HeroImage.VerticalAlignment = VerticalAlignment.Center;
                break;
        }
    }

    private void ChangeButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && !vm.IsBusy)
        {
            vm.ChangeWallpaperCommand.Execute(null);
        }
    }
}
