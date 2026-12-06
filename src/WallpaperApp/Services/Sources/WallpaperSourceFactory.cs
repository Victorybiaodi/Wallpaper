using WallpaperApp.Models;

namespace WallpaperApp.Services.Sources;

/// <summary>按来源类型返回对应 IWallpaperSource 实例。</summary>
public sealed class WallpaperSourceFactory
{
    private readonly WallhavenSource _wallhaven;
    private readonly BingSource _bing;

    public WallpaperSourceFactory(WallhavenSource wallhaven, BingSource bing)
    {
        _wallhaven = wallhaven;
        _bing = bing;
    }

    /// <summary>取得来源实例。</summary>
    public IWallpaperSource Get(SourceKind kind)
    {
        return kind switch
        {
            SourceKind.Wallhaven => _wallhaven,
            SourceKind.Bing => _bing,
            _ => _wallhaven
        };
    }
}
