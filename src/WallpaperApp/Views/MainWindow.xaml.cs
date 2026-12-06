using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using WallpaperApp.Interop;
using WallpaperApp.Services;
using WallpaperApp.ViewModels;

namespace WallpaperApp.Views;

/// <summary>
/// 主窗口：托管标题栏、壁纸预览、分段标签与常规/设置页；
/// 捕获 WM_SHOWME 激活已有实例；应用 Mica 背景。
/// </summary>
public partial class MainWindow : Window
{
    private readonly SingleInstanceService _singleInstance;
    private readonly DwmBackdropService _backdrop;
    private readonly AppThemeService _themeService;
    private readonly ConfigService _config;

    /// <summary>托盘「退出」时置 true，允许窗口真正关闭；否则关闭窗口只隐藏到托盘。</summary>
    public bool IsExitRequested { get; set; }

    public MainWindow(
        MainViewModel viewModel,
        SingleInstanceService singleInstance,
        DwmBackdropService backdrop,
        AppThemeService themeService,
        ConfigService config)
    {
        InitializeComponent();
        DataContext = viewModel;
        _singleInstance = singleInstance;
        _backdrop = backdrop;
        _themeService = themeService;
        _config = config;

        Tabs.SelectedIndexChanged += Tabs_SelectedIndexChanged;
        SourceInitialized += MainWindow_SourceInitialized;
        Loaded += MainWindow_Loaded;

        _themeService.AppearanceChanged += OnAppearanceChanged;
        Unloaded += (_, _) => _themeService.AppearanceChanged -= OnAppearanceChanged;
    }

    /// <summary>运行时切换主题模式后即时刷新 Mica 标题栏深色属性。</summary>
    private void OnAppearanceChanged(WallpaperApp.Models.AppTheme theme)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            _backdrop.ApplyMica(hwnd, theme == WallpaperApp.Models.AppTheme.Dark);
        }
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var cfg = await _config.LoadAsync().ConfigureAwait(true);
            // 先应用外观，再据已生效主题设置 Mica 标题栏
            _themeService.ApplyConfigured(cfg.AppThemeMode);
            var isDark = _themeService.AppliedTheme == WallpaperApp.Models.AppTheme.Dark;
            _backdrop.ApplyMica(hwnd, isDark);

            if (DataContext is MainViewModel vm)
            {
                await vm.InitializeAsync();
            }
        }
        catch (Exception ex)
        {
            // async void 异常不会被 App.OnStartup 的 try/catch 捕获，
            // 这里必须自行记录，避免变成无日志的静默闪退。
            Serilog.Log.Logger.Fatal(ex, "窗口加载失败: {Message}", ex.Message);
            System.Windows.MessageBox.Show($"窗口加载失败：{ex.Message}", "Wallpaper",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>捕获 WM_SHOWME，激活已有窗口。</summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_singleInstance.ShowMeMessage != 0 && msg == (int)_singleInstance.ShowMeMessage)
        {
            ShowAndActivate();
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>显示并激活窗口（从托盘/第二实例调用）。</summary>
    public void ShowAndActivate()
    {
        Dispatcher.Invoke(() =>
        {
            // EnsureHandle 保证静默实例也具备可激活的窗口句柄
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            NativeMethods.SetForegroundWindow(hwnd);
        });
    }

    /// <summary>
    /// 托盘常驻：关闭按钮/Alt+F4 只隐藏窗口，不销毁 HWND，
    /// 否则 WM_SHOWME hook 丢失、第二实例无法再次唤起。真正退出走托盘菜单。
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!IsExitRequested)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void Tabs_SelectedIndexChanged(object? sender, int index)
    {
        GeneralView.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
    }

}
