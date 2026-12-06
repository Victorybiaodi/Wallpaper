using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using WallpaperApp.Models;
using WallpaperApp.Services;

namespace WallpaperApp.ViewModels;

/// <summary>主窗口 ViewModel：当前壁纸预览、换一张、错误提示、子页 ViewModel 聚合。</summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private readonly WallpaperEngine _engine;
    private readonly ConfigService _config;
    private readonly WallpaperStateStore _stateStore;
    private readonly IDispatcherService _dispatcher;
    private readonly ILogger _log;

    [ObservableProperty] private string title = "Wallpaper";
    [ObservableProperty] private WallpaperState? currentWallpaper;
    [ObservableProperty] private string statusText = "准备就绪";
    [ObservableProperty] private bool hasError;
    [ObservableProperty] private string errorText = string.Empty;
    [ObservableProperty] private BitmapImage? previewImage;
    [ObservableProperty] private bool isBusy;

    public GeneralViewModel General { get; }
    public SettingsViewModel Settings { get; }

    /// <summary>预览信息文本（壁纸分辨率 · 来源 · 适应方式 · 屏幕比例）。</summary>
    public string PreviewInfo => CurrentWallpaper is null
        ? "尚无壁纸，点击「换一张」开始 · 按当前显示器比例预览"
        : $"{CurrentWallpaper.Width}×{CurrentWallpaper.Height} · {CurrentWallpaper.SourceKind} · {FitLabel(CurrentWallpaper.FitMode)} · 屏幕 {ScreenSizeText}";

    private static string ScreenSizeText
    {
        get
        {
            try
            {
                var w = (int)System.Windows.SystemParameters.PrimaryScreenWidth;
                var h = (int)System.Windows.SystemParameters.PrimaryScreenHeight;
                return $"{w}×{h}";
            }
            catch
            {
                return "当前分辨率";
            }
        }
    }

    public MainViewModel(
        WallpaperEngine engine,
        ConfigService config,
        WallpaperStateStore stateStore,
        IDispatcherService dispatcher,
        GeneralViewModel general,
        SettingsViewModel settings,
        ILogger log)
    {
        _engine = engine;
        _config = config;
        _stateStore = stateStore;
        _dispatcher = dispatcher;
        _log = log;
        General = general;
        Settings = settings;

        _engine.WallpaperChanged += OnWallpaperChanged;
        _engine.WallpaperChangeFailed += OnChangeFailed;
    }

    /// <summary>
    /// 初始化：加载配置、各页与当前状态。
    /// 注意：本方法由 UI 线程调用，全程不使用 ConfigureAwait(false)，
    /// 保证 ObservableProperty（StatusText 等）的 setter 始终在 UI 线程触发，
    /// 否则绑定控件跨线程 SetValue 会抛 InvalidOperationException（Bug5 同类问题）。
    /// </summary>
    public async Task InitializeAsync()
    {
        try
        {
            await _config.LoadAsync();
            await General.LoadAsync();
            await Settings.LoadAsync();
            var state = await LoadStateAsync();
            if (state is not null)
            {
                ApplyState(state);
            }
            StatusText = "已就绪";
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "初始化失败: {Message}", ex.Message);
            StatusText = "初始化遇到问题";
        }
    }

    /// <summary>
    /// 换一张（手动，绕过去重）。
    /// 关键修复（Bug5）：此处绝不能使用 ConfigureAwait(false)。
    /// AsyncRelayCommand 在 UI 线程启动本方法，捕获 SynchronizationContext 后
    /// 所有 await 续体（尤其是 finally 里的 IsBusy = false）都会回到 UI 线程；
    /// 原实现用 ConfigureAwait(false) 导致 IsBusy 在线程池线程被赋值，
    /// 触发 HeroPreview.Refresh 在非 UI 线程 SetValue 而崩溃。
    /// </summary>
    [RelayCommand]
    private async Task ChangeWallpaperAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = "正在换图…";
        HasError = false;
        try
        {
            // 与常规页「换一张」保持一致：换图前先保存当前配置，避免使用过期设置
            await General.SaveSettingsAsync();
            await Settings.SaveAsync();
            var result = await _engine.ChangeAsync(TriggerSource.Manual, force: true);
            if (!result.Success && result.ErrorCode != "DUPLICATED" && result.ErrorCode != "CANCELLED")
            {
                StatusText = "换图失败";
            }
            else if (result.Success)
            {
                StatusText = "已更换壁纸";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>引擎换图成功回调（切回 UI 线程更新预览）。</summary>
    public void OnWallpaperChanged(WallpaperState state)
    {
        _dispatcher.InvokeAsync(() =>
        {
            ApplyState(state);
            StatusText = "壁纸已更新";
            HasError = false;
        });
    }

    /// <summary>引擎换图失败回调。</summary>
    public void OnChangeFailed(string message)
    {
        _dispatcher.InvokeAsync(() =>
        {
            HasError = true;
            ErrorText = string.IsNullOrWhiteSpace(message) ? "换图失败，已保留原壁纸" : message;
            StatusText = "换图失败（已保留原壁纸）";
        });
    }

    private void ApplyState(WallpaperState state)
    {
        CurrentWallpaper = state;
        OnPropertyChanged(nameof(PreviewInfo));
        if (!string.IsNullOrWhiteSpace(state.SavedPath) && File.Exists(state.SavedPath))
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(state.SavedPath);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                PreviewImage = image;
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "加载预览图失败: {Message}", ex.Message);
            }
        }
    }

    private async Task<WallpaperState?> LoadStateAsync()
    {
        return await _stateStore.LoadAsync();
    }

    private static string FitLabel(WallpaperFitMode mode) => mode switch
    {
        WallpaperFitMode.Fill => "填充",
        WallpaperFitMode.Fit => "适应",
        WallpaperFitMode.Center => "居中",
        WallpaperFitMode.Stretch => "拉伸",
        WallpaperFitMode.Tile => "平铺",
        _ => mode.ToString()
    };
}
