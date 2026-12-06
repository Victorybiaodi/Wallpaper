using System.Runtime.InteropServices;
using Microsoft.Win32;
using Serilog;
using WallpaperApp.Models;

namespace WallpaperApp.Interop;

/// <summary>
/// 桌面壁纸设置：写注册表（含每个虚拟桌面）+ 适应效果映射 + SPI 刷新。
/// </summary>
public sealed class WallpaperInterop
{
    private readonly VirtualDesktopRegistry _virtualDesktops;
    private readonly ILogger _log;

    public WallpaperInterop(VirtualDesktopRegistry virtualDesktops, ILogger log)
    {
        _virtualDesktops = virtualDesktops;
        _log = log;
    }

    /// <summary>
    /// 关闭 Win11 的「每个虚拟桌面独立壁纸」模式，让系统回到「所有桌面共用一张」。
    /// Win11 22H2+（尤其 26100/26220）原生支持每桌面独立壁纸：此时 Explorer 用
    /// TranscodedWallpaperCache 中各自的缓存图渲染，仅写 Desktops\{GUID}\Wallpaper
    /// 加一次 SPI 无法让其他桌面更新。关闭开关后，一次 SPI 即同步全部桌面。
    /// 注意：该开关需重启资源管理器或重新登录才会被 Explorer 重新读取。
    /// </summary>
    public void EnsureSingleDesktopMode()
    {
        try
        {
            using var wallpapers = Registry.CurrentUser.OpenSubKey(RegistryKeys.ExplorerWallpapers, writable: true)
                                   ?? Registry.CurrentUser.CreateSubKey(RegistryKeys.ExplorerWallpapers, writable: true);
            wallpapers?.SetValue("MultiDesktopWallpaperEnabled", 0, RegistryValueKind.DWord);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "关闭多桌面独立壁纸失败: {Message}", ex.Message);
        }
    }

    /// <summary>设置当前壁纸并同步所有虚拟桌面。</summary>
    public bool SetWallpaper(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _log.Warning("壁纸文件不存在: {Path}", path);
            return false;
        }

        // 先关闭每桌面独立壁纸，确保这一次 SPI 能同步所有桌面
        EnsureSingleDesktopMode();

        try
        {
            using (var desktop = Registry.CurrentUser.OpenSubKey(RegistryKeys.Desktop, writable: true))
            {
                desktop?.SetValue("WallPaper", path, RegistryValueKind.String);
            }
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "写 WallPaper 失败: {Message}", ex.Message);
        }

        try
        {
            using var wallpapers = Registry.CurrentUser.OpenSubKey(RegistryKeys.ExplorerWallpapers, writable: true)
                                   ?? Registry.CurrentUser.CreateSubKey(RegistryKeys.ExplorerWallpapers, writable: true);
            wallpapers?.SetValue("BackgroundType", 0, RegistryValueKind.DWord);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "写 BackgroundType 失败: {Message}", ex.Message);
        }

        var synced = _virtualDesktops.WriteWallpaper(path);
        _log.Information("已同步 {Count} 个虚拟桌面", synced);

        var ok = NativeMethods.SystemParametersInfoW(
            NativeMethods.SPI_SETDESKWALLPAPER,
            0,
            path,
            NativeMethods.SPIF_UPDATEINIFILE | NativeMethods.SPIF_SENDCHANGE);

        if (!ok)
        {
            _log.Warning("SystemParametersInfoW 返回失败: {Error}", Marshal.GetLastWin32Error());
        }

        return ok;
    }

    /// <summary>应用 5 种适应效果（写 WallpaperStyle/TileWallpaper）。</summary>
    public void ApplyFitMode(WallpaperFitMode mode)
    {
        var (style, tile) = mode switch
        {
            WallpaperFitMode.Fill => ("10", "0"),
            WallpaperFitMode.Fit => ("6", "0"),
            WallpaperFitMode.Center => ("0", "0"),
            WallpaperFitMode.Stretch => ("2", "0"),
            WallpaperFitMode.Tile => ("0", "1"),
            _ => ("10", "0")
        };

        try
        {
            using var desktop = Registry.CurrentUser.OpenSubKey(RegistryKeys.Desktop, writable: true);
            if (desktop is null)
            {
                return;
            }

            desktop.SetValue("WallpaperStyle", style, RegistryValueKind.String);
            desktop.SetValue("TileWallpaper", tile, RegistryValueKind.String);
            _log.Debug("适应效果已写入: {Mode} -> style={Style} tile={Tile}", mode, style, tile);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "写适应效果失败: {Message}", ex.Message);
        }
    }

    /// <summary>当前壁纸路径（供 SPI 刷新使用）。</summary>
    public string? GetCurrentPath()
    {
        try
        {
            using var desktop = Registry.CurrentUser.OpenSubKey(RegistryKeys.Desktop);
            return desktop?.GetValue("WallPaper") as string;
        }
        catch
        {
            return null;
        }
    }
}
