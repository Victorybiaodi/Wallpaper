using Serilog;
using Windows.Storage;
using Windows.System.UserProfile;

namespace WallpaperApp.Interop;

/// <summary>
/// 进程内 WinRT 锁屏同步：不启动任何外部进程，从根上杜绝黑窗口。
/// 依赖 net8.0-windows10.0.19041.0 的 WinRT 投影。
/// </summary>
public sealed class WinRtLockScreen
{
    private readonly ILogger _log;

    public WinRtLockScreen(ILogger log)
    {
        _log = log;
    }

    /// <summary>把指定图片设为锁屏壁纸。</summary>
    public async Task SetImageFileAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException("锁屏图片不存在", path);
        }

        var file = await StorageFile.GetFileFromPathAsync(path);
        await LockScreen.SetImageFileAsync(file);
        _log.Information("锁屏壁纸已同步: {Name}", Path.GetFileName(path));
    }
}
