namespace WallpaperApp.Models;

/// <summary>数据源拉取到的一张候选壁纸（已下载到本地）。</summary>
public sealed class WallpaperCandidate
{
    /// <summary>本地保存路径。</summary>
    public string LocalPath { get; set; } = string.Empty;

    /// <summary>源站图片 URL（用于排除上一张）。</summary>
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>壁纸站点 ID。</summary>
    public string WallpaperId { get; set; } = string.Empty;

    /// <summary>命中的 Tag ID。</summary>
    public string Tag { get; set; } = string.Empty;

    public int Width { get; set; }

    public int Height { get; set; }
}
