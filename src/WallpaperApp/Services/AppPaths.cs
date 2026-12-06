namespace WallpaperApp.Services;

/// <summary>
/// 默认路径实现：%LOCALAPPDATA%\win_wallpaper_tool\。
/// </summary>
public sealed class AppPaths : IAppPaths
{
    public string Root { get; }
    public string WallpapersDir { get; }
    public string LogsDir { get; }
    public string ConfigPath { get; }
    public string StatePath { get; }

    public AppPaths()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            localAppData = Path.Combine(Path.GetTempPath(), "win_wallpaper_tool_fallback");
        }

        Root = Path.Combine(localAppData, "win_wallpaper_tool");
        WallpapersDir = Path.Combine(Root, "wallpapers");
        LogsDir = Path.Combine(Root, "logs");
        ConfigPath = Path.Combine(Root, "config.json");
        StatePath = Path.Combine(Root, "state.json");

        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(WallpapersDir);
        Directory.CreateDirectory(LogsDir);
    }
}
