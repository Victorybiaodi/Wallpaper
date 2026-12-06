using Microsoft.Extensions.Hosting;
using Serilog;
using WallpaperApp.Models;

namespace WallpaperApp.Services;

/// <summary>
/// 定时监视器（参照主流深色模式软件的时间轴语义）：
/// - 固定时段：在「打开深色」与「关闭深色」时刻之间用深色壁纸池，其余用浅色池；
/// - 日出到日落：按经纬度算当地日出/日落（可加偏移分钟），白天浅色池、夜晚深色池；
/// - 按间隔：每隔 N 分钟换一张壁纸。
/// 前两种为「时段对齐」语义：按当前应处主题自愈，错过整点也能恢复；检查周期 15 秒。
/// </summary>
public sealed class ScheduleMonitor : BackgroundService
{
    private readonly ConfigService _config;
    private readonly WallpaperStateStore _state;
    private readonly WallpaperEngine _engine;
    private readonly ILogger _log;

    private string? _lastAlignedKey;
    private DateTime? _lastIntervalFired;

    public ScheduleMonitor(
        ConfigService config,
        WallpaperStateStore state,
        WallpaperEngine engine,
        ILogger log)
    {
        _config = config;
        _state = state;
        _engine = engine;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.Information("定时监视启动");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken).ConfigureAwait(false);

                var cfg = await _config.LoadAsync().ConfigureAwait(false);
                if (!cfg.ScheduledSwitch)
                {
                    ResetMarkers();
                    continue;
                }

                if (cfg.ScheduleMode == ScheduleMode.Interval)
                {
                    await HandleIntervalAsync(cfg).ConfigureAwait(false);
                }
                else if (cfg.ScheduleMode == ScheduleMode.SunriseSunset)
                {
                    var (sunrise, sunset) = SunriseSunsetCalculator.Calculate(
                        DateOnly.FromDateTime(DateTime.Now), cfg.Latitude, cfg.Longitude);
                    var dark = Shift(sunset, cfg.SunsetOffsetMinutes);
                    var light = Shift(sunrise, cfg.SunriseOffsetMinutes);
                    await AlignToThemeAsync(dark, light, $"日出 {light} 日落 {dark}", cfg).ConfigureAwait(false);
                }
                else
                {
                    var dark = ParseTime(cfg.DarkStartTime, new TimeOnly(18, 0));
                    var light = ParseTime(cfg.LightStartTime, new TimeOnly(6, 0));
                    await AlignToThemeAsync(dark, light, $"深色 {dark} 浅色 {light}", cfg).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "定时监视异常: {Message}", ex.Message);
            }
        }
    }

    /// <summary>
    /// 时段对齐：当前时刻落在 [dark, light) 内用深色池，否则浅色池。
    /// 跨午夜（如 18:00→06:00）由 IsInDarkRange 处理。仅在壁纸主题不符时换图。
    /// </summary>
    private async Task AlignToThemeAsync(TimeOnly dark, TimeOnly light, string description, AppConfig cfg)
    {
        var now = TimeOnly.FromDateTime(DateTime.Now);
        var desired = IsInDarkRange(now, dark, light) ? AppTheme.Dark : AppTheme.Light;

        var state = await _state.LoadAsync().ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(state.SavedPath) && state.Theme == desired)
        {
            return; // 已是目标主题池，避免重复联网换图
        }

        // 每个「日期 + 目标主题」只尝试一次；失败清标记允许下一轮重试
        var key = $"{DateOnly.FromDateTime(DateTime.Now):yyyy-MM-dd}-{desired}";
        if (_lastAlignedKey == key) return;
        _lastAlignedKey = key;

        _log.Information("定时切换：{Desc}，当前 {Now}，切换到 {Theme} 壁纸池", description, now, desired);
        var result = await _engine.ChangeAsync(TriggerSource.Schedule, themeOverride: desired).ConfigureAwait(false);
        if (!result.Success) _lastAlignedKey = null;
    }

    /// <summary>判断 now 是否处于深色时段 [dark, light)，支持跨午夜与相等（相等视为全天浅色）。</summary>
    internal static bool IsInDarkRange(TimeOnly now, TimeOnly dark, TimeOnly light)
    {
        if (dark == light) return false;
        return dark < light
            ? now >= dark && now < light
            : now >= dark || now < light;
    }

    /// <summary>按间隔换一张。</summary>
    private async Task HandleIntervalAsync(AppConfig cfg)
    {
        var now = DateTime.Now;
        var minutes = Math.Clamp(cfg.ScheduleIntervalMinutes, 1, 1440);
        var state = await _state.LoadAsync().ConfigureAwait(false);
        // 首次检查以当前壁纸的更换时间为锚点，避免刚开启定时就立刻换一张
        _lastIntervalFired ??= state.ChangedAt.LocalDateTime;
        if (now - _lastIntervalFired.Value < TimeSpan.FromMinutes(minutes)) return;

        _lastIntervalFired = now;
        _log.Information("间隔定时：已间隔 {Minutes} 分钟，换一张", minutes);
        await _engine.ChangeAsync(TriggerSource.Schedule).ConfigureAwait(false);
    }

    private static TimeOnly ParseTime(string value, TimeOnly fallback)
        => TimeOnly.TryParse(value, out var t) ? t : fallback;

    private static TimeOnly Shift(TimeOnly t, int minutes)
    {
        var total = (t.Hour * 60 + t.Minute + minutes % 1440 + 1440) % 1440;
        return new TimeOnly(total / 60, total % 60);
    }

    private void ResetMarkers()
    {
        _lastAlignedKey = null;
        _lastIntervalFired = null;
    }
}
