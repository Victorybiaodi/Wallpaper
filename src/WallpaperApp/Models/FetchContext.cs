namespace WallpaperApp.Models;

/// <summary>拉图上下文：携带「排除上一张」信息与重试计数。</summary>
public sealed class FetchContext
{
    /// <summary>上一张壁纸的源 URL（命中则跳过）。</summary>
    public string ExcludeUrl { get; set; } = string.Empty;

    /// <summary>上一张命中的 Tag（尽量不选同一个）。</summary>
    public string ExcludeTag { get; set; } = string.Empty;

    /// <summary>当前重试序号（从 1 开始）。</summary>
    public int Attempt { get; set; } = 1;
}
