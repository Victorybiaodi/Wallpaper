namespace WallpaperApp.Models;

/// <summary>
/// 单套壁纸来源配置（浅色 / 深色 / 单一来源共用此结构）。
/// </summary>
public sealed class SourceConfig
{
    /// <summary>来源类型。</summary>
    public SourceKind Kind { get; set; } = SourceKind.Wallhaven;

    /// <summary>API 密钥（保存时为 enc: 前缀密文，运行时为明文）。</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>勾选的级别列表；空列表表示「未勾选」→查询时按仅 SFW 处理。</summary>
    public List<string> Purity { get; set; } = new();

    /// <summary>Wallhaven Tag ID 池。</summary>
    public List<string> TagIds { get; set; } = new();

    /// <summary>最小尺寸，如 2560x1440。</summary>
    public string AtLeast { get; set; } = "1920x1080";

    /// <summary>横屏比例过滤串。</summary>
    public string Ratios { get; set; } = "16x9,16x10,3x2,4x3,5x4,21x9";

    /// <summary>创建一套深拷贝，避免 ViewModel 与配置相互引用。</summary>
    public SourceConfig Clone()
    {
        return new SourceConfig
        {
            Kind = Kind,
            ApiKey = ApiKey,
            Purity = new List<string>(Purity),
            TagIds = new List<string>(TagIds),
            AtLeast = AtLeast,
            Ratios = Ratios
        };
    }
}
