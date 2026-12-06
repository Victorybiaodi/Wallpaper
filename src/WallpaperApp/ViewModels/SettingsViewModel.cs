using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using WallpaperApp.Models;
using WallpaperApp.Services;

namespace WallpaperApp.ViewModels;

/// <summary>
/// 「设置」页 ViewModel：开机自启、跟随主题、主题模式、定时切换、同步锁屏。
/// 定时切换参照主流深色模式软件：模式下拉（关/固定时段/日出到日落/按间隔）+ 24 小时时间轴。
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly ConfigService _config;
    private readonly AutostartService _autostart;
    private readonly AppThemeService _themeService;
    private readonly IDispatcherService _dispatcher;
    private readonly ILogger _log;
    private readonly string _exePath;
    private bool _loading;
    private double _latitude = 39.9042;
    private double _longitude = 116.4074;

    [ObservableProperty] private bool autostart;
    [ObservableProperty] private bool followTheme = true;
    [ObservableProperty] private ThemeMode appThemeMode = ThemeMode.FollowSystem;
    [ObservableProperty] private ScheduleUiMode scheduleUiMode = ScheduleUiMode.Off;
    [ObservableProperty] private bool syncLockScreen = true;
    [ObservableProperty] private bool locationExpanded;
    [ObservableProperty] private bool hasPendingChanges;

    // 固定时段：深色起止时刻的文本框绑定（HH:mm）
    [ObservableProperty] private TimeOnly darkStartTime = new(18, 0);
    [ObservableProperty] private TimeOnly lightStartTime = new(6, 0);

    // 日出日落偏移（分钟）
    [ObservableProperty] private int sunriseOffsetMinutes;
    [ObservableProperty] private int sunsetOffsetMinutes;

    // 按间隔换图
    [ObservableProperty] private int scheduleIntervalMinutes = 30;

    // ── 时间文本框（失焦提交，避免逐字输入被覆盖）────────────────────
    // 参考图用「时 | 分」两格输入，这里拆成小时/分钟属性，内部合成 TimeOnly。
    public string DarkStartHourText
    {
        get => DarkStartTime.Hour.ToString("00");
        set { ApplyPart(value, 0, 23, h => DarkStartTime = new TimeOnly(h, DarkStartTime.Minute)); OnPropertyChanged(nameof(DarkStartHourText)); }
    }

    public string DarkStartMinuteText
    {
        get => DarkStartTime.Minute.ToString("00");
        set { ApplyPart(value, 0, 59, m => DarkStartTime = new TimeOnly(DarkStartTime.Hour, m)); OnPropertyChanged(nameof(DarkStartMinuteText)); }
    }

    public string LightStartHourText
    {
        get => LightStartTime.Hour.ToString("00");
        set { ApplyPart(value, 0, 23, h => LightStartTime = new TimeOnly(h, LightStartTime.Minute)); OnPropertyChanged(nameof(LightStartHourText)); }
    }

    public string LightStartMinuteText
    {
        get => LightStartTime.Minute.ToString("00");
        set { ApplyPart(value, 0, 59, m => LightStartTime = new TimeOnly(LightStartTime.Hour, m)); OnPropertyChanged(nameof(LightStartMinuteText)); }
    }

    public string ScheduleIntervalText
    {
        get => ScheduleIntervalMinutes.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 1440)
                ScheduleIntervalMinutes = n;
            OnPropertyChanged(nameof(ScheduleIntervalText));
        }
    }

    public string LatitudeText
    {
        get => Latitude.ToString("0.####", CultureInfo.InvariantCulture);
        set
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v is >= -90 and <= 90)
                Latitude = v;
            OnPropertyChanged(nameof(LatitudeText));
            OnPropertyChanged(nameof(LocationText));
            RefreshTimeline();
        }
    }

    public string LongitudeText
    {
        get => Longitude.ToString("0.####", CultureInfo.InvariantCulture);
        set
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v is >= -180 and <= 180)
                Longitude = v;
            OnPropertyChanged(nameof(LongitudeText));
            OnPropertyChanged(nameof(LocationText));
            RefreshTimeline();
        }
    }

    public string SunriseOffsetText
    {
        get => SunriseOffsetMinutes.ToString(CultureInfo.InvariantCulture);
        set { ApplyInt(value, -240, 240, v => SunriseOffsetMinutes = v); OnPropertyChanged(nameof(SunriseOffsetText)); }
    }

    public string SunsetOffsetText
    {
        get => SunsetOffsetMinutes.ToString(CultureInfo.InvariantCulture);
        set { ApplyInt(value, -240, 240, v => SunsetOffsetMinutes = v); OnPropertyChanged(nameof(SunsetOffsetText)); }
    }

    private double Latitude
    {
        get => _latitude;
        set { _latitude = value; MarkDirty(); }
    }

    private double Longitude
    {
        get => _longitude;
        set { _longitude = value; MarkDirty(); }
    }

    /// <summary>位置显示文本（度）</summary>
    public string LocationText => $"{Latitude:0.#}°, {Longitude:0.#}°";

    // ── 模式显隐 ──────────────────────────────────────────────────────
    public bool IsOff => ScheduleUiMode == ScheduleUiMode.Off;
    public bool IsFixedHours => ScheduleUiMode == ScheduleUiMode.FixedHours;
    public bool IsSunriseMode => ScheduleUiMode == ScheduleUiMode.SunriseSunset;
    public bool IsIntervalMode => ScheduleUiMode == ScheduleUiMode.Interval;
    public bool IsTimelineVisible => IsFixedHours || IsSunriseMode;

    // ── 时间轴数据（由模式/时刻/位置/偏移实时计算）────────────────────
    private TimeOnly _timelineDarkStart = new(18, 0);
    private TimeOnly _timelineLightStart = new(6, 0);
    private string _timelineDarkLabel = "18:00";
    private string _timelineLightLabel = "6:00";

    public TimeOnly TimelineDarkStart { get => _timelineDarkStart; private set => SetProperty(ref _timelineDarkStart, value); }
    public TimeOnly TimelineLightStart { get => _timelineLightStart; private set => SetProperty(ref _timelineLightStart, value); }
    public string TimelineDarkLabel { get => _timelineDarkLabel; private set => SetProperty(ref _timelineDarkLabel, value); }
    public string TimelineLightLabel { get => _timelineLightLabel; private set => SetProperty(ref _timelineLightLabel, value); }

    // ── 下拉项 ────────────────────────────────────────────────────────
    public ScheduleModeItem[] ScheduleModes { get; } =
    {
        new(ScheduleUiMode.Off, "关"),
        new(ScheduleUiMode.FixedHours, "固定时段"),
        new(ScheduleUiMode.SunriseSunset, "日出到日落"),
        new(ScheduleUiMode.Interval, "按间隔换图")
    };

    public ThemeModeItem[] ThemeModes { get; } =
    {
        new(ThemeMode.FollowSystem, "跟随系统"),
        new(ThemeMode.Light, "浅色"),
        new(ThemeMode.Dark, "深色")
    };

    public sealed record ScheduleModeItem(ScheduleUiMode Value, string Label);
    public sealed record ThemeModeItem(ThemeMode Value, string Label);

    public SettingsViewModel(
        ConfigService config,
        AutostartService autostart,
        AppThemeService themeService,
        IDispatcherService dispatcher,
        ILogger log)
    {
        _config = config;
        _autostart = autostart;
        _themeService = themeService;
        _dispatcher = dispatcher;
        _log = log;
        _exePath = Environment.ProcessPath ?? string.Empty;
    }

    [RelayCommand]
    private void ToggleLocation() => LocationExpanded = !LocationExpanded;

    private static void ApplyPart(string value, int min, int max, Action<int> assign)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max)
            assign(n);
    }

    private static void ApplyInt(string value, int min, int max, Action<int> assign)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= -240 and <= 240)
            assign(Math.Clamp(n, min, max));
    }

    partial void OnDarkStartTimeChanged(TimeOnly value)
    {
        OnPropertyChanged(nameof(DarkStartHourText));
        OnPropertyChanged(nameof(DarkStartMinuteText));
        RefreshTimeline();
        MarkDirty();
    }

    partial void OnLightStartTimeChanged(TimeOnly value)
    {
        OnPropertyChanged(nameof(LightStartHourText));
        OnPropertyChanged(nameof(LightStartMinuteText));
        RefreshTimeline();
        MarkDirty();
    }

    partial void OnScheduleUiModeChanged(ScheduleUiMode value)
    {
        OnPropertyChanged(nameof(IsOff));
        OnPropertyChanged(nameof(IsFixedHours));
        OnPropertyChanged(nameof(IsSunriseMode));
        OnPropertyChanged(nameof(IsIntervalMode));
        OnPropertyChanged(nameof(IsTimelineVisible));
        RefreshTimeline();
        MarkDirty();
    }

    partial void OnSunriseOffsetMinutesChanged(int value)
    {
        OnPropertyChanged(nameof(SunriseOffsetText));
        RefreshTimeline();
        MarkDirty();
    }

    partial void OnSunsetOffsetMinutesChanged(int value)
    {
        OnPropertyChanged(nameof(SunsetOffsetText));
        RefreshTimeline();
        MarkDirty();
    }

    partial void OnScheduleIntervalMinutesChanged(int value)
    {
        OnPropertyChanged(nameof(ScheduleIntervalText));
        MarkDirty();
    }

    partial void OnAutostartChanged(bool value) => MarkDirty();
    partial void OnFollowThemeChanged(bool value) => MarkDirty();
    partial void OnSyncLockScreenChanged(bool value) => MarkDirty();

    /// <summary>主题模式即时生效（无需点保存），但仍需点保存才会持久化。</summary>
    partial void OnAppThemeModeChanged(ThemeMode value)
    {
        _themeService.ApplyConfigured(value);
        MarkDirty();
    }

    private void MarkDirty()
    {
        if (!_loading) HasPendingChanges = true;
    }

    /// <summary>按当前模式计算时间轴要显示的深色起止时刻。</summary>
    private void RefreshTimeline()
    {
        if (IsSunriseMode)
        {
            var (sunrise, sunset) = SunriseSunsetCalculator.Calculate(
                DateOnly.FromDateTime(DateTime.Now), Latitude, Longitude);
            var dark = Shift(sunset, SunsetOffsetMinutes);
            var light = Shift(sunrise, SunriseOffsetMinutes);
            TimelineDarkStart = dark;
            TimelineLightStart = light;
            TimelineDarkLabel = dark.ToString("HH:mm");
            TimelineLightLabel = light.ToString("HH:mm");
        }
        else
        {
            TimelineDarkStart = DarkStartTime;
            TimelineLightStart = LightStartTime;
            TimelineDarkLabel = DarkStartTime.ToString("HH:mm");
            TimelineLightLabel = LightStartTime.ToString("HH:mm");
        }
    }

    private static TimeOnly Shift(TimeOnly t, int minutes)
    {
        var total = (t.Hour * 60 + t.Minute + minutes % 1440 + 1440) % 1440;
        return new TimeOnly(total / 60, total % 60);
    }

    /// <summary>从配置加载（加载过程不触发待保存状态）。</summary>
    public async Task LoadAsync()
    {
        var cfg = await _config.LoadAsync().ConfigureAwait(false);
        _loading = true;
        try
        {
            Autostart = cfg.Autostart;
            FollowTheme = cfg.FollowTheme;
            AppThemeMode = cfg.AppThemeMode;
            SyncLockScreen = cfg.SyncLockScreen;

            ScheduleUiMode = !cfg.ScheduledSwitch ? ScheduleUiMode.Off : cfg.ScheduleMode switch
            {
                ScheduleMode.SunriseSunset => ScheduleUiMode.SunriseSunset,
                ScheduleMode.Interval => ScheduleUiMode.Interval,
                _ => ScheduleUiMode.FixedHours
            };

            DarkStartTime = ParseTime(cfg.DarkStartTime, new TimeOnly(18, 0));
            LightStartTime = ParseTime(cfg.LightStartTime, new TimeOnly(6, 0));
            ScheduleIntervalMinutes = cfg.ScheduleIntervalMinutes;
            SunriseOffsetMinutes = cfg.SunriseOffsetMinutes;
            SunsetOffsetMinutes = cfg.SunsetOffsetMinutes;
            Latitude = cfg.Latitude;
            Longitude = cfg.Longitude;

            OnPropertyChanged(nameof(DarkStartHourText));
            OnPropertyChanged(nameof(DarkStartMinuteText));
            OnPropertyChanged(nameof(LightStartHourText));
            OnPropertyChanged(nameof(LightStartMinuteText));
            OnPropertyChanged(nameof(ScheduleIntervalText));
            OnPropertyChanged(nameof(LatitudeText));
            OnPropertyChanged(nameof(LongitudeText));
            OnPropertyChanged(nameof(SunriseOffsetText));
            OnPropertyChanged(nameof(SunsetOffsetText));
            OnPropertyChanged(nameof(LocationText));
            RefreshTimeline();
        }
        finally
        {
            _loading = false;
        }
    }

    private static TimeOnly ParseTime(string value, TimeOnly fallback)
        => TimeOnly.TryParse(value, out var t) ? t : fallback;

    /// <summary>保存设置并即时应用自启/外观；成功或失败只写日志。</summary>
    [RelayCommand]
    public async Task SaveAsync()
    {
        HasPendingChanges = false;
        try
        {
            var cfg = await _config.LoadAsync().ConfigureAwait(false);
            cfg.Autostart = Autostart;
            cfg.FollowTheme = FollowTheme;
            cfg.AppThemeMode = AppThemeMode;
            cfg.SyncLockScreen = SyncLockScreen;

            cfg.ScheduledSwitch = ScheduleUiMode != ScheduleUiMode.Off;
            cfg.ScheduleMode = ScheduleUiMode switch
            {
                ScheduleUiMode.SunriseSunset => ScheduleMode.SunriseSunset,
                ScheduleUiMode.Interval => ScheduleMode.Interval,
                _ => ScheduleMode.FixedTime
            };
            cfg.FixedTimeMode = ScheduleUiMode == ScheduleUiMode.Interval
                ? FixedTimeMode.Interval : FixedTimeMode.AtTime;
            cfg.SunriseMode = cfg.ScheduleMode == ScheduleMode.SunriseSunset; // 旧版兼容字段
            cfg.DarkStartTime = DarkStartTime.ToString("HH:mm");
            cfg.LightStartTime = LightStartTime.ToString("HH:mm");
            cfg.ScheduledTime = LightStartTime.ToString("HH:mm"); // 旧字段保持同步
            cfg.ScheduleIntervalMinutes = ScheduleIntervalMinutes;
            cfg.SunriseOffsetMinutes = SunriseOffsetMinutes;
            cfg.SunsetOffsetMinutes = SunsetOffsetMinutes;
            cfg.Latitude = Latitude;
            cfg.Longitude = Longitude;
            await _config.SaveAsync(cfg).ConfigureAwait(false);

            // 主题字典替换会改 Application.Resources，必须在 UI 线程执行。
            await _dispatcher.InvokeAsync(() =>
            {
                _autostart.SetEnabled(Autostart, _exePath);
                _themeService.ApplyConfigured(AppThemeMode);
            });
            _log.Information("设置已保存: 自启={Autostart} 跟随主题={FollowTheme} 外观={AppThemeMode} 定时={Mode} 锁屏={SyncLockScreen}",
                Autostart, FollowTheme, AppThemeMode, ScheduleUiMode, SyncLockScreen);
        }
        catch (Exception ex)
        {
            _log.Error(ex, "设置保存失败: {Message}", ex.Message);
            await _dispatcher.InvokeAsync(() => { HasPendingChanges = true; });
        }
    }
}
