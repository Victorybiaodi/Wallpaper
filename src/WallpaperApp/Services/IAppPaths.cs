namespace WallpaperApp.Services;

/// <summary>
/// 统一的应用数据路径（全部位于 %LOCALAPPDATA%\win_wallpaper_tool\）。
/// </summary>
public interface IAppPaths
{
    /// <summary>应用数据根目录。</summary>
    string Root { get; }

    /// <summary>壁纸图片目录。</summary>
    string WallpapersDir { get; }

    /// <summary>日志目录。</summary>
    string LogsDir { get; }

    /// <summary>config.json 路径。</summary>
    string ConfigPath { get; }

    /// <summary>state.json 路径。</summary>
    string StatePath { get; }
}
