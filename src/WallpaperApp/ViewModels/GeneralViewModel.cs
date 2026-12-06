using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using WallpaperApp.Models;
using WallpaperApp.Services;

namespace WallpaperApp.ViewModels;

/// <summary>「常规」页 ViewModel：主题定制单/双来源、适应效果与保存状态。</summary>
public sealed partial class GeneralViewModel : ViewModelBase
{
    private readonly ConfigService _config;
    private readonly WallpaperEngine _engine;
    private readonly IDispatcherService _dispatcher;
    private readonly ILogger _log;
    private bool _suppressFitApply;
    private bool _loading;

    [ObservableProperty] private bool themeCustomization = true;
    [ObservableProperty] private WallpaperFitMode fitMode = WallpaperFitMode.Fill;
    [ObservableProperty] private bool isBusy;
    /// <summary>是否存在尚未保存的改动（控制「保存」按钮可用性）。</summary>
    [ObservableProperty] private bool hasPendingChanges;

    public SourceConfigViewModel Light { get; } = new();
    public SourceConfigViewModel Dark { get; } = new();
    public SourceConfigViewModel Single { get; } = new();

    /// <summary>尺寸下拉项。</summary>
    public string[] Sizes { get; } = { "1920×1080", "1920×1680", "2560×1440", "2560×1600", "3840×2160" };

    /// <summary>适应效果下拉项。</summary>
    public IReadOnlyList<EnumItems> FitModes { get; } = new[]
    {
        new EnumItems(WallpaperFitMode.Fill, "填充"),
        new EnumItems(WallpaperFitMode.Fit, "适应"),
        new EnumItems(WallpaperFitMode.Center, "居中"),
        new EnumItems(WallpaperFitMode.Stretch, "拉伸"),
        new EnumItems(WallpaperFitMode.Tile, "平铺")
    };

    public GeneralViewModel(ConfigService config, WallpaperEngine engine, IDispatcherService dispatcher, ILogger log)
    {
        _config = config;
        _engine = engine;
        _dispatcher = dispatcher;
        _log = log;

        Light.Changed += OnSourceChanged;
        Dark.Changed += OnSourceChanged;
        Single.Changed += OnSourceChanged;
    }

    /// <summary>主题定制开关变更：标记为待保存。</summary>
    partial void OnThemeCustomizationChanged(bool value) => MarkDirty();

    /// <summary>
    /// 适应效果变更：立即重设桌面（加载配置阶段抑制），同时标记为待保存。
    /// 不再偷偷写配置，必须由用户点「保存」才持久化。
    /// </summary>
    partial void OnFitModeChanged(WallpaperFitMode value)
    {
        MarkDirty();
        if (!_suppressFitApply) _ = ApplyFitModeAsync(value);
    }

    private async Task ApplyFitModeAsync(WallpaperFitMode mode)
    {
        try
        {
            await _engine.ReapplyFitModeAsync(mode).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "即时应用适应效果失败: {Message}", ex.Message);
        }
    }

    private void OnSourceChanged() => MarkDirty();

    private void MarkDirty()
    {
        if (!_loading) HasPendingChanges = true;
    }

    /// <summary>从配置加载全部字段（加载过程不触发待保存状态）。</summary>
    public async Task LoadAsync()
    {
        var cfg = await _config.LoadAsync().ConfigureAwait(false);
        _loading = true;
        _suppressFitApply = true;
        try
        {
            ThemeCustomization = cfg.ThemeCustomization;
            FitMode = cfg.FitMode;
            Light.Load(cfg.LightSource);
            Dark.Load(cfg.DarkSource);
            Single.Load(cfg.SingleSource);
        }
        finally
        {
            _suppressFitApply = false;
            _loading = false;
        }
    }

    /// <summary>保存常规页配置；成功或失败只写日志，不再占用界面提示行。</summary>
    [RelayCommand]
    public async Task SaveSettingsAsync()
    {
        HasPendingChanges = false;
        try
        {
            var cfg = await _config.LoadAsync().ConfigureAwait(false);
            cfg.ThemeCustomization = ThemeCustomization;
            cfg.FitMode = FitMode;
            cfg.LightSource = Light.ToModel();
            cfg.DarkSource = Dark.ToModel();
            cfg.SingleSource = Single.ToModel();
            await _config.SaveAsync(cfg).ConfigureAwait(false);
            _log.Information("常规配置已保存");
        }
        catch (Exception ex)
        {
            _log.Error(ex, "常规配置保存失败: {Message}", ex.Message);
            // 保存失败时恢复可点击状态，让用户能重试
            await _dispatcher.InvokeAsync(() => { HasPendingChanges = true; });
        }
    }

    /// <summary>
    /// 点击「换一张」：先保存配置再触发换图（手动，绕过去重）。
    /// 与 MainViewModel 同理不使用 ConfigureAwait(false)，避免 IsBusy 在后台线程赋值。
    /// </summary>
    [RelayCommand]
    private async Task ChangeWallpaperAsync()
    {
        if (IsBusy) return;
        await SaveSettingsAsync();
        IsBusy = true;
        try
        {
            var result = await _engine.ChangeAsync(TriggerSource.Manual, force: true);
            if (!result.Success)
            {
                _log.Warning("换图返回: {Code} {Message}", result.ErrorCode, result.Message);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>下拉项载体。</summary>
    public sealed record EnumItems(WallpaperFitMode Value, string Label);
}
