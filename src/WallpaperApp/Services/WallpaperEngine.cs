using Serilog;
using WallpaperApp.Interop;
using WallpaperApp.Models;
using WallpaperApp.Services.Sources;

namespace WallpaperApp.Services;

/// <summary>
/// 壁纸引擎：编排「选源 → 重试拉图 → 适应效果 → 设桌面 → 同步锁屏 → 只留一张 → 存状态」，
/// 失败保留原壁纸并触发事件。单次换图用信号量串行化。
/// </summary>
public sealed class WallpaperEngine
{
    private readonly ConfigService _config;
    private readonly WallpaperStateStore _state;
    private readonly WallpaperSourceFactory _sources;
    private readonly ImageFileService _images;
    private readonly WallpaperInterop _interop;
    private readonly LockScreenService _lockScreen;
    private readonly TriggerCoordinator _coord;
    private readonly SystemThemeReader _themeReader;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _changeGate = new(1, 1);

    public event Action<WallpaperState>? WallpaperChanged;
    public event Action<string>? WallpaperChangeFailed;

    public WallpaperEngine(
        ConfigService config,
        WallpaperStateStore state,
        WallpaperSourceFactory sources,
        ImageFileService images,
        WallpaperInterop interop,
        LockScreenService lockScreen,
        TriggerCoordinator coord,
        SystemThemeReader themeReader,
        ILogger log)
    {
        _config = config;
        _state = state;
        _sources = sources;
        _images = images;
        _interop = interop;
        _lockScreen = lockScreen;
        _coord = coord;
        _themeReader = themeReader;
        _log = log;
    }

    /// <summary>
    /// 换一张。force=true 时按 Manual 语义提交，绕过去重并取消在途自动换图
    /// （Manual 来源本身即绕过去重，此处使 force 对任意来源都生效）。
    /// </summary>
    public Task<OperationResult> ChangeAsync(
        TriggerSource source, bool force = false, AppTheme? themeOverride = null)
    {
        var effectiveSource = force ? TriggerSource.Manual : source;
        return _coord.TryRunAsync(
            effectiveSource, ct => ChangeCoreAsync(effectiveSource, ct, themeOverride));
    }

    /// <summary>换图核心流程（含重试）。themeOverride 用于日出日落定时指定壁纸池。</summary>
    private async Task<OperationResult> ChangeCoreAsync(
        TriggerSource trigger, CancellationToken ct, AppTheme? themeOverride)
    {
        await _changeGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var cfg = await _config.LoadAsync().ConfigureAwait(false);
            var previous = await _state.LoadAsync().ConfigureAwait(false);
            var theme = themeOverride ?? _themeReader.Read();
            var sourceConfig = ResolveSourceConfig(cfg, theme);
            var source = _sources.Get(sourceConfig.Kind);

            WallpaperCandidate? candidate = null;
            Exception? lastError = null;
            var maxAttempts = Math.Max(1, cfg.RetryCount);
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var context = new FetchContext
                    {
                        ExcludeUrl = previous.Url,
                        ExcludeTag = previous.TagId,
                        Attempt = attempt
                    };
                    candidate = await source.FetchAsync(sourceConfig, context, ct).ConfigureAwait(false);
                    break;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    _log.Warning(ex, "换图失败(第 {Attempt} 次): {Message}", attempt, ex.Message);
                    if (attempt < maxAttempts)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, cfg.RetryDelaySeconds)), ct).ConfigureAwait(false);
                    }
                }
            }

            if (candidate is null)
            {
                var message = lastError?.Message ?? "未知错误";
                _log.Error("换图最终失败，保留原壁纸: {Message}", message);
                WallpaperChangeFailed?.Invoke(message);
                return OperationResult.Fail("FETCH_FAILED", message);
            }

            // 适应效果 → 设桌面（含全虚拟桌面）；失败则视为换图失败，保留原图
            _interop.ApplyFitMode(cfg.FitMode);
            if (!_interop.SetWallpaper(candidate.LocalPath))
            {
                const string message = "设置桌面壁纸失败";
                WallpaperChangeFailed?.Invoke(message);
                return OperationResult.Fail("SET_WALLPAPER_FAILED", message);
            }

            // 以下子步骤失败均不回滚已成功的桌面换图
            var (width, height) = _images.ReadSize(candidate.LocalPath);
            var newState = new WallpaperState
            {
                Theme = theme,
                SourceKind = sourceConfig.Kind,
                TagId = candidate.Tag,
                Url = candidate.SourceUrl,
                SavedPath = candidate.LocalPath,
                Width = width,
                Height = height,
                FitMode = cfg.FitMode,
                ChangedAt = DateTimeOffset.Now
            };

            try
            {
                await _state.SaveAsync(newState).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "保存状态失败（不影响换图）: {Message}", ex.Message);
            }

            try
            {
                await _lockScreen.SyncAsync(candidate.LocalPath).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "锁屏同步异常（不影响换图）: {Message}", ex.Message);
            }

            try
            {
                await _images.KeepOnlyCurrentAsync(candidate.LocalPath).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "清理旧图异常（不影响换图）: {Message}", ex.Message);
            }

            _log.Information("换图成功: trigger={Trigger} source={Source} tag={Tag} fit={Fit} size={W}x{H}",
                trigger, sourceConfig.Kind, candidate.Tag, cfg.FitMode, width, height);
            WallpaperChanged?.Invoke(newState);
            return OperationResult.Ok();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Error(ex, "换图流程异常: {Message}", ex.Message);
            WallpaperChangeFailed?.Invoke(ex.Message);
            return OperationResult.Fail("UNEXPECTED", ex.Message);
        }
        finally
        {
            _changeGate.Release();
        }
    }

    /// <summary>
    /// 仅重新应用壁纸适应效果（不换图）：写 WallpaperStyle/TileWallpaper 后用当前壁纸
    /// 路径再调一次 SPI 刷新，使改动立即在桌面生效。
    /// </summary>
    public async Task ReapplyFitModeAsync(WallpaperFitMode mode)
    {
        await _changeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var state = await _state.LoadAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(state.SavedPath) || !File.Exists(state.SavedPath))
            {
                // 尚无壁纸时只写注册表设置，等下次换图自然生效
                _interop.ApplyFitMode(mode);
                return;
            }

            _interop.ApplyFitMode(mode);
            _interop.SetWallpaper(state.SavedPath);
            state.FitMode = mode;
            await _state.SaveAsync(state).ConfigureAwait(false);
            WallpaperChanged?.Invoke(state);
            _log.Information("适应效果已即时应用: {Mode}", mode);
        }
        finally
        {
            _changeGate.Release();
        }
    }

    /// <summary>
    /// 依据主题定制开关与当前系统主题选择来源配置。
    /// 主题定制关闭时跟随主题仍生效（用同一来源换图）。
    /// </summary>
    private static SourceConfig ResolveSourceConfig(AppConfig cfg, AppTheme theme)
    {
        if (!cfg.ThemeCustomization)
        {
            return cfg.SingleSource;
        }

        return theme == AppTheme.Light ? cfg.LightSource : cfg.DarkSource;
    }
}
