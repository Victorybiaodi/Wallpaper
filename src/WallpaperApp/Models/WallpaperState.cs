namespace WallpaperApp.Models;

/// <summary>当前壁纸状态（对应 state.json）。</summary>
public sealed class WallpaperState
{
    public AppTheme Theme { get; set; } = AppTheme.Light;
    public SourceKind SourceKind { get; set; } = SourceKind.Wallhaven;
    public string TagId { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string SavedPath { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    public WallpaperFitMode FitMode { get; set; } = WallpaperFitMode.Fill;
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.Now;
}
