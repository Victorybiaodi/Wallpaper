using Serilog;
using WallpaperApp.Interop;
using WallpaperApp.Models;

namespace WallpaperApp.Services;

/// <summary>锁屏同步服务：读配置决定是否同步，失败只记日志不影响桌面换图。</summary>
public sealed class LockScreenService
{
    private readonly WinRtLockScreen _winrt;
    private readonly ConfigService _config;
    private readonly ILogger _log;

    public LockScreenService(WinRtLockScreen winrt, ConfigService config, ILogger log)
    {
        _winrt = winrt;
        _config = config;
        _log = log;
    }

    /// <summary>按配置同步锁屏。</summary>
    public async Task<OperationResult> SyncAsync(string imagePath)
    {
        var cfg = await _config.LoadAsync().ConfigureAwait(false);
        if (!cfg.SyncLockScreen)
        {
            return OperationResult.Ok("同步锁屏未开启，已跳过");
        }

        try
        {
            await _winrt.SetImageFileAsync(imagePath).ConfigureAwait(false);
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "锁屏同步失败（不影响桌面壁纸）: {Message}", ex.Message);
            return OperationResult.Fail("LOCKSCREEN_FAIL", ex.Message);
        }
    }
}
