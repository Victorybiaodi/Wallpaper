namespace WallpaperApp.Models;

/// <summary>系统主题（由注册表 SystemUsesLightTheme 判定）。</summary>
public enum AppTheme
{
    Light,
    Dark
}

/// <summary>软件自身外观模式（不改变系统主题与壁纸）。</summary>
public enum ThemeMode
{
    FollowSystem,
    Light,
    Dark
}

/// <summary>壁纸来源类型。</summary>
public enum SourceKind
{
    Wallhaven,
    Bing
}

/// <summary>Wallhaven 内容级别（对应 purity 掩码）。</summary>
public enum PurityLevel
{
    Safe,       // SFW  -> 第 1 位
    Sketchy,    // 可疑 -> 第 2 位
    Nsfw        // 危险 -> 第 3 位
}

/// <summary>壁纸适应效果（映射 WallpaperStyle/TileWallpaper）。</summary>
public enum WallpaperFitMode
{
    Fill,
    Fit,
    Center,
    Stretch,
    Tile
}

/// <summary>定时切换方式（参照主流深色模式软件：关闭 / 固定时段 / 日出到日落 / 按间隔）。</summary>
public enum ScheduleMode
{
    /// <summary>固定时段：在指定起止时刻之间用深色壁纸池，其余用浅色池。</summary>
    FixedTime = 0,
    /// <summary>按当地日出日落切换浅/深壁纸池。</summary>
    SunriseSunset = 1,
    /// <summary>按间隔换一张（保留原有能力）。</summary>
    Interval = 2
}

/// <summary>设置页「定时切换」模式下拉的四项。</summary>
public enum ScheduleUiMode
{
    /// <summary>计划已关闭。</summary>
    Off = 0,
    /// <summary>固定时段：指定起止时刻切换深浅壁纸池。</summary>
    FixedHours = 1,
    /// <summary>日出到日落：按当地日出日落切换深浅壁纸池。</summary>
    SunriseSunset = 2,
    /// <summary>按间隔换一张。</summary>
    Interval = 3
}

/// <summary>「指定时间」下的细分方式（旧版兼容，UI 已并入 ScheduleUiMode）。</summary>
public enum FixedTimeMode
{
    /// <summary>每天在指定时刻换一张。</summary>
    AtTime = 0,
    /// <summary>每隔指定分钟数换一张。</summary>
    Interval = 1
}

/// <summary>换图触发来源（用于去重与优先级判断）。</summary>
public enum TriggerSource
{
    Manual,
    Theme,
    Schedule
}
