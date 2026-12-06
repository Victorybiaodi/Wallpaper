namespace WallpaperApp.Models;

/// <summary>
/// 应用全局配置（对应 config.json）。所有路径相关的持久化由 AppPaths 负责。
/// </summary>
public sealed class AppConfig
{
    /// <summary>配置结构版本，用于兼容升级。</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>主题定制开关：开→浅/深各一套来源，关→单一来源。</summary>
    public bool ThemeCustomization { get; set; } = true;

    /// <summary>浅色主题来源。</summary>
    public SourceConfig LightSource { get; set; } = new();

    /// <summary>深色主题来源。</summary>
    public SourceConfig DarkSource { get; set; } = new();

    /// <summary>单一来源（主题定制关闭时生效）。</summary>
    public SourceConfig SingleSource { get; set; } = new();

    /// <summary>壁纸适应效果。</summary>
    public WallpaperFitMode FitMode { get; set; } = WallpaperFitMode.Fill;

    /// <summary>开机自启。</summary>
    public bool Autostart { get; set; }

    /// <summary>跟随主题切换壁纸。</summary>
    public bool FollowTheme { get; set; } = true;

    /// <summary>软件外观模式。</summary>
    public ThemeMode AppThemeMode { get; set; } = ThemeMode.FollowSystem;

    /// <summary>旧版日出日落标志，保留兼容；新逻辑以 ScheduleMode 为准。</summary>
    public bool SunriseMode { get; set; }

    /// <summary>定时切换总开关。</summary>
    public bool ScheduledSwitch { get; set; }

    /// <summary>定时方式：日出日落 / 指定时间。</summary>
    public ScheduleMode ScheduleMode { get; set; } = ScheduleMode.FixedTime;

    /// <summary>指定时间下的方式：固定时刻 / 按间隔。</summary>
    public FixedTimeMode FixedTimeMode { get; set; } = FixedTimeMode.AtTime;

    /// <summary>旧版指定换图时刻（HH:mm），保留兼容；新固定时段模式见 DarkStartTime/LightStartTime。</summary>
    public string ScheduledTime { get; set; } = "06:30";

    /// <summary>固定时段：进入深色壁纸池的时刻（HH:mm），默认 18:00。</summary>
    public string DarkStartTime { get; set; } = "18:00";

    /// <summary>固定时段：离开深色壁纸池、回到浅色的时刻（HH:mm），默认 06:00。</summary>
    public string LightStartTime { get; set; } = "06:00";

    /// <summary>按间隔切换时的间隔分钟数。</summary>
    public int ScheduleIntervalMinutes { get; set; } = 30;

    /// <summary>日出时刻偏移分钟（可正可负，提前/推迟切换）。</summary>
    public int SunriseOffsetMinutes { get; set; }

    /// <summary>日落时刻偏移分钟（可正可负，提前/推迟切换）。</summary>
    public int SunsetOffsetMinutes { get; set; }

    /// <summary>日出日落计算用纬度（-90 ~ 90），默认北京。</summary>
    public double Latitude { get; set; } = 39.9042;

    /// <summary>日出日落计算用经度（-180 ~ 180），默认北京。</summary>
    public double Longitude { get; set; } = 116.4074;

    /// <summary>同步锁屏。</summary>
    public bool SyncLockScreen { get; set; } = true;

    /// <summary>主题轮询周期（秒）。</summary>
    public int ThemePollSeconds { get; set; } = 15;

    /// <summary>换图失败重试次数。</summary>
    public int RetryCount { get; set; } = 3;

    /// <summary>重试间隔（秒）。</summary>
    public int RetryDelaySeconds { get; set; } = 4;

    /// <summary>创建深拷贝：三套来源各自 Clone，避免 ViewModel 与缓存共享同一对象。</summary>
    public AppConfig DeepClone() => new()
    {
        SchemaVersion = SchemaVersion,
        ThemeCustomization = ThemeCustomization,
        LightSource = LightSource.Clone(),
        DarkSource = DarkSource.Clone(),
        SingleSource = SingleSource.Clone(),
        FitMode = FitMode,
        Autostart = Autostart,
        FollowTheme = FollowTheme,
        AppThemeMode = AppThemeMode,
        SunriseMode = SunriseMode,
        ScheduledSwitch = ScheduledSwitch,
        ScheduleMode = ScheduleMode,
        FixedTimeMode = FixedTimeMode,
        ScheduledTime = ScheduledTime,
        DarkStartTime = DarkStartTime,
        LightStartTime = LightStartTime,
        ScheduleIntervalMinutes = ScheduleIntervalMinutes,
        SunriseOffsetMinutes = SunriseOffsetMinutes,
        SunsetOffsetMinutes = SunsetOffsetMinutes,
        Latitude = Latitude,
        Longitude = Longitude,
        SyncLockScreen = SyncLockScreen,
        ThemePollSeconds = ThemePollSeconds,
        RetryCount = RetryCount,
        RetryDelaySeconds = RetryDelaySeconds
    };

    /// <summary>创建带三套独立来源的默认配置。</summary>
    public static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            SchemaVersion = 1,
            LightSource = new SourceConfig
            {
                Kind = SourceKind.Wallhaven,
                Purity = new List<string> { "Safe" },
                TagIds = new List<string> { "145114", "23803" },
                AtLeast = "2560x1440"
            },
            DarkSource = new SourceConfig
            {
                Kind = SourceKind.Wallhaven,
                Purity = new List<string> { "Safe" },
                TagIds = new List<string> { "125013", "91038" },
                AtLeast = "2560x1440"
            },
            SingleSource = new SourceConfig
            {
                Kind = SourceKind.Wallhaven,
                Purity = new List<string> { "Safe" },
                TagIds = new List<string> { "145114", "23803" },
                AtLeast = "1920x1080"
            }
        };
    }

    /// <summary>确保三套来源字段均非 null（反序列化旧配置时兜底）。</summary>
    public void EnsureDefaults()
    {
        LightSource ??= new SourceConfig();
        DarkSource ??= new SourceConfig();
        SingleSource ??= new SourceConfig();
        ScheduledTime = string.IsNullOrWhiteSpace(ScheduledTime) ? "06:30" : ScheduledTime;
        DarkStartTime = NormalizeTime(DarkStartTime, "18:00");
        LightStartTime = NormalizeTime(LightStartTime, "06:00");
        SunriseOffsetMinutes = Math.Clamp(SunriseOffsetMinutes, -240, 240);
        SunsetOffsetMinutes = Math.Clamp(SunsetOffsetMinutes, -240, 240);
        if (ScheduleIntervalMinutes <= 0) ScheduleIntervalMinutes = 30;
        if (Latitude is < -90 or > 90) Latitude = 39.9042;
        if (Longitude is < -180 or > 180) Longitude = 116.4074;
        if (ThemePollSeconds <= 0) ThemePollSeconds = 15;
        if (RetryCount <= 0) RetryCount = 3;
        if (RetryDelaySeconds <= 0) RetryDelaySeconds = 4;
        EnsureSourceDefaults(LightSource);
        EnsureSourceDefaults(DarkSource);
        EnsureSourceDefaults(SingleSource);
    }

    private static string NormalizeTime(string value, string fallback)
    {
        if (TimeOnly.TryParse(value, out var t)) return t.ToString("HH:mm");
        return fallback;
    }

    private static void EnsureSourceDefaults(SourceConfig source)
    {
        source.Purity ??= new List<string>();
        source.TagIds ??= new List<string>();
        if (string.IsNullOrWhiteSpace(source.AtLeast)) source.AtLeast = "1920x1080";
        if (string.IsNullOrWhiteSpace(source.Ratios))
            source.Ratios = "16x9,16x10,3x2,4x3,5x4,21x9";
    }
}
