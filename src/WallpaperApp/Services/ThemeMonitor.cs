using Microsoft.Extensions.Hosting;
using Microsoft.Win32;
using Serilog;
using WallpaperApp.Interop;
using WallpaperApp.Models;

namespace WallpaperApp.Services;

/// <summary>
/// 主题监视器：每 ThemePollSeconds 轮询注册表为主，SystemEvents.UserPreferenceChanged
/// 作为加速器；两者都只检测主题变化，变化后（且 FollowTheme 开启）提交一次 Theme 触发，
/// 由 TriggerCoordinator 做同分钟去重。
/// </summary>
public sealed class ThemeMonitor : BackgroundService
{
    private readonly SystemThemeReader _reader;
    private readonly ConfigService _config;
    private readonly WallpaperStateStore _state;
    private readonly WallpaperEngine _engine;
    private readonly AppThemeService _themeService;
    private readonly IDispatcherService _dispatcher;
    private readonly ILogger _log;
    private readonly object _sync = new();
    private AppTheme? _lastTheme;
    private bool _eventHooked;

    public ThemeMonitor(
        SystemThemeReader reader,
        ConfigService config,
        WallpaperStateStore state,
        WallpaperEngine engine,
        AppThemeService themeService,
        IDispatcherService dispatcher,
        ILogger log)
    {
        _reader = reader;
        _config = config;
        _state = state;
        _engine = engine;
        _themeService = themeService;
        _dispatcher = dispatcher;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _lastTheme = _reader.Read();
        _log.Information("主题监视启动，当前主题={Theme}", _lastTheme);
        HookSystemEvent();

        // 启动时对齐：软件未运行期间用户切了系统主题时，_lastTheme 会被初始化成"新主题"，
        // 永远检测不到"变化"，壁纸会停留在旧主题的来源池（例如系统已深色却是浅色 tag）。
        // 这里显式比对状态里记录的壁纸主题与当前系统主题，不一致则补换一张。
        await ReconcileOnStartupAsync(stoppingToken).ConfigureAwait(false);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var cfg = await _config.LoadAsync().ConfigureAwait(false);
                var interval = TimeSpan.FromSeconds(Math.Max(5, cfg.ThemePollSeconds));

                try
                {
                    await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
                    await DetectAndHandleAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _log.Warning(ex, "主题轮询异常: {Message}", ex.Message);
                }
            }
        }
        finally
        {
            UnhookSystemEvent();
        }
    }

    /// <summary>
    /// 启动时对齐壁纸主题：仅当「跟随主题 + 主题定制」均开启、且当前壁纸记录的主题
    /// 与系统主题不同、且已有壁纸文件时，才补换一张。避免刚启动就无意义地联网换图。
    /// </summary>
    private async Task ReconcileOnStartupAsync(CancellationToken ct)
    {
        try
        {
            var cfg = await _config.LoadAsync().ConfigureAwait(false);
            if (cfg.ScheduledSwitch && cfg.ScheduleMode != ScheduleMode.Interval)
            {
                _log.Debug("启动对齐跳过：定时（时段/日出日落）已接管主题选择");
                return;
            }
            if (!cfg.FollowTheme || !cfg.ThemeCustomization)
            {
                _log.Debug("启动对齐跳过：跟随主题或主题定制未开启");
                return;
            }

            var state = await _state.LoadAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(state.SavedPath) || !File.Exists(state.SavedPath))
            {
                _log.Debug("启动对齐跳过：尚无壁纸文件");
                return;
            }

            var systemTheme = _reader.Read();
            if (state.Theme == systemTheme)
            {
                _log.Debug("启动对齐跳过：壁纸主题与系统主题一致 ({Theme})", systemTheme);
                return;
            }

            _log.Information("启动主题对齐：壁纸={WallpaperTheme} 系统={SystemTheme}，补换一张",
                state.Theme, systemTheme);
            await _engine.ChangeAsync(TriggerSource.Theme).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 退出中，忽略
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "启动主题对齐失败: {Message}", ex.Message);
        }
    }

    /// <summary>系统偏好变化事件：General 类别时立即检测主题（加速器）。</summary>
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await DetectAndHandleAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "主题事件加速检测异常: {Message}", ex.Message);
            }
        });
    }

    /// <summary>
    /// 检测主题是否变化并处理。用 lock 先更新 _lastTheme 再换图，
    /// 避免事件与轮询并发时重复触发（TriggerCoordinator 另有同分钟去重兜底）。
    /// </summary>
    private async Task DetectAndHandleAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        AppTheme current;
        AppTheme? previous;
        lock (_sync)
        {
            current = _reader.Read();
            if (current == _lastTheme)
            {
                return;
            }

            previous = _lastTheme;
            _lastTheme = current;
        }

        _log.Information("检测到主题切换: {From} -> {To}", previous, current);
        var cfg = await _config.LoadAsync().ConfigureAwait(false);

        // 软件自身外观在「跟随系统」模式下必须即时刷新。AppThemeService 会替换
        // Application.Resources 画刷字典，必须在 UI 线程执行，故经 dispatcher 封送。
        if (cfg.AppThemeMode == ThemeMode.FollowSystem)
        {
            await _dispatcher.InvokeAsync(() => _themeService.ApplyConfigured(cfg.AppThemeMode));
        }

        if (cfg.ScheduledSwitch && cfg.ScheduleMode != ScheduleMode.Interval)
        {
            _log.Debug("主题切换不换图：定时（时段/日出日落）已接管主题选择");
            return;
        }
        if (!cfg.FollowTheme)
        {
            _log.Debug("跟随主题关闭，主题切换不换图");
            return;
        }

        // 语义去重：系统偏好事件（尤其 Windows 写多个注册表值时）可能在几秒内反复触发，
        // 只要壁纸状态已经是目标主题就不必再联网换一张。
        var state = await _state.LoadAsync().ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(state.SavedPath) && state.Theme == current)
        {
            _log.Debug("主题切换不换图：壁纸已是 {Theme} 池", current);
            return;
        }

        var result = await _engine.ChangeAsync(TriggerSource.Theme).ConfigureAwait(false);
        if (!result.Success)
        {
            // 换图失败（如临时断网）时回滚检测标记，让下一轮轮询能重试；
            // 否则 _lastTheme 已置为 current，后续检测会一直短路，壁纸永久停在旧主题池。
            lock (_sync)
            {
                if (_lastTheme == current)
                {
                    _lastTheme = previous;
                    _log.Warning("主题换图失败，回滚检测标记以便重试: {Code}", result.ErrorCode);
                }
            }
        }
    }

    private void HookSystemEvent()
    {
        if (_eventHooked)
        {
            return;
        }

        try
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            _eventHooked = true;
            _log.Debug("主题变化事件加速器已订阅");
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "订阅主题变化事件失败: {Message}", ex.Message);
        }
    }

    private void UnhookSystemEvent()
    {
        if (!_eventHooked)
        {
            return;
        }

        try
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "取消订阅主题变化事件失败: {Message}", ex.Message);
        }
        finally
        {
            _eventHooked = false;
        }
    }

    public override void Dispose()
    {
        UnhookSystemEvent();
        base.Dispose();
    }
}
