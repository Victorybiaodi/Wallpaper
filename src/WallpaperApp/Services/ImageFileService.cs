using System.Windows.Media.Imaging;
using Serilog;

namespace WallpaperApp.Services;

/// <summary>
/// 图片服务：读取分辨率（WPF BitmapDecoder）、只保留当前一张。
/// 下载已由各图源自行完成（含 50KB 校验），此处的 DownloadAsync 供通用场景调用。
/// </summary>
public sealed class ImageFileService
{
    private readonly IAppPaths _paths;
    private readonly ILogger _log;
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp"
    };

    public ImageFileService(IAppPaths paths, ILogger log)
    {
        _paths = paths;
        _log = log;
    }

    /// <summary>下载图片到壁纸目录（含大小下限校验）。</summary>
    public async Task<string> DownloadAsync(string url, CancellationToken ct)
    {
        const int minBytes = 50_000;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var bytes = await http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
        if (bytes.Length < minBytes)
        {
            throw new InvalidOperationException($"图片过小: {bytes.Length} 字节");
        }

        var ext = url.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
        var fileName = $"wp-{DateTime.Now:yyyyMMdd-HHmmss-fff}{ext}";
        var path = Path.Combine(_paths.WallpapersDir, fileName);
        await File.WriteAllBytesAsync(path, bytes, ct).ConfigureAwait(false);
        return path;
    }

    /// <summary>读取图片宽高；失败返回 0×0。</summary>
    public (int Width, int Height) ReadSize(string path)
    {
        try
        {
            var decoder = BitmapDecoder.Create(
                new Uri(path),
                BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.None);
            if (decoder.Frames.Count > 0)
            {
                var frame = decoder.Frames[0];
                return (frame.PixelWidth, frame.PixelHeight);
            }
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "读取图片尺寸失败: {Message}", ex.Message);
        }

        return (0, 0);
    }

    /// <summary>删除壁纸目录中除 keepPath 外的所有图片，失败不影响主流程。</summary>
    public Task KeepOnlyCurrentAsync(string keepPath)
    {
        try
        {
            var keep = Path.GetFullPath(keepPath);
            foreach (var file in Directory.EnumerateFiles(_paths.WallpapersDir))
            {
                if (!ImageExtensions.Contains(Path.GetExtension(file)))
                {
                    continue;
                }

                if (string.Equals(Path.GetFullPath(file), keep, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    File.Delete(file);
                    _log.Debug("删除旧壁纸: {Name}", Path.GetFileName(file));
                }
                catch (Exception ex)
                {
                    _log.Warning(ex, "删除旧壁纸失败 {Name}: {Message}", Path.GetFileName(file), ex.Message);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "清理壁纸目录失败: {Message}", ex.Message);
        }

        return Task.CompletedTask;
    }
}
