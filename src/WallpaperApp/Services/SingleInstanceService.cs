using System.Runtime.InteropServices;
using WallpaperApp.Interop;

namespace WallpaperApp.Services;

/// <summary>
/// 单实例：命名 Mutex 判定首个实例；重复启动广播 WM_SHOWME 激活已有窗口。
/// </summary>
public sealed class SingleInstanceService
{
    public const string ShowMeMessageName = "WM_SHOWME_WIN_WALLPAPER_TOOL";
    private const string MutexName = @"Local\WinWallpaperTool_SingleInstance";

    private Mutex? _mutex;
    private bool _isFirst;
    private uint _showMeMessage;

    /// <summary>尝试获取单实例所有权；首个实例返回 true。</summary>
    public bool TryAcquire()
    {
        _mutex = new Mutex(true, MutexName, out _isFirst);
        _showMeMessage = NativeMethods.RegisterWindowMessage(ShowMeMessageName);
        return _isFirst;
    }

    /// <summary>是否首个实例。</summary>
    public bool IsFirstInstance => _isFirst;

    /// <summary>WM_SHOWME 消息 ID。</summary>
    public uint ShowMeMessage => _showMeMessage;

    /// <summary>通知已有实例显示并激活窗口（由第二个实例调用）。</summary>
    public void NotifyExistingInstance()
    {
        if (_showMeMessage == 0)
        {
            return;
        }

        try
        {
            NativeMethods.SendMessageTimeout(
                NativeMethods.HWND_BROADCAST,
                _showMeMessage,
                IntPtr.Zero,
                IntPtr.Zero,
                0x0002, // SMTO_ABORTIFHUNG
                1000,
                out _);
        }
        catch
        {
            // 广播失败不影响退出
        }
    }
}
