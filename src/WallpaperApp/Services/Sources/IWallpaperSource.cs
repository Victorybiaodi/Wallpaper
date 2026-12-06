using WallpaperApp.Models;

namespace WallpaperApp.Services.Sources;

/// <summary>壁纸数据源统一接口。</summary>
public interface IWallpaperSource
{
    /// <summary>来源类型。</summary>
    SourceKind Kind { get; }

    /// <summary>按配置与上下文拉取一张候选壁纸（已下载到本地）。</summary>
    Task<WallpaperCandidate> FetchAsync(SourceConfig config, FetchContext context, CancellationToken ct);
}
