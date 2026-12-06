using Microsoft.Win32;
using Serilog;

namespace WallpaperApp.Interop;

/// <summary>
/// 虚拟桌面壁纸同步：以 VirtualDesktopIDs（每 16 字节一个 GUID）为准，
/// 缺失时回退枚举 Desktops 子键。
/// </summary>
public sealed class VirtualDesktopRegistry
{
    private readonly ILogger _log;

    public VirtualDesktopRegistry(ILogger log)
    {
        _log = log;
    }

    /// <summary>列出活跃虚拟桌面 GUID（带花括号大写）。</summary>
    public List<string> ListActiveGuids()
    {
        var guids = ReadVirtualDesktopIds();
        if (guids.Count > 0)
        {
            return guids;
        }

        return EnumerateSubKeys();
    }

    /// <summary>把同一张壁纸写入每个活跃虚拟桌面，返回写入数。</summary>
    public int WriteWallpaper(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return 0;
        }

        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(RegistryKeys.VirtualDesktopsSub, writable: true);
            if (root is null)
            {
                return 0; // 无多桌面配置
            }

            var count = 0;
            foreach (var guid in ListActiveGuids())
            {
                try
                {
                    using var sub = root.OpenSubKey(guid, writable: true) ?? root.CreateSubKey(guid, writable: true);
                    if (sub is null)
                    {
                        continue;
                    }

                    sub.SetValue("Wallpaper", path, RegistryValueKind.String);
                    count++;
                }
                catch (Exception ex)
                {
                    _log.Warning(ex, "同步虚拟桌面 {Guid} 失败: {Message}", guid, ex.Message);
                }
            }

            return count;
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "打开虚拟桌面注册表失败: {Message}", ex.Message);
            return 0;
        }
    }

    private List<string> ReadVirtualDesktopIds()
    {
        var result = new List<string>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryKeys.VirtualDesktopsParent);
            if (key?.GetValue("VirtualDesktopIDs") is not byte[] raw)
            {
                return result;
            }

            for (var i = 0; i + 16 <= raw.Length; i += 16)
            {
                // new Guid(ReadOnlySpan<byte>) 采用小端，与 Python uuid.UUID(bytes_le=...) 等价。
                var guid = new Guid(raw.AsSpan(i, 16));
                result.Add("{" + guid.ToString().ToUpperInvariant() + "}");
            }
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "读取 VirtualDesktopIDs 失败: {Message}", ex.Message);
        }

        return result;
    }

    private List<string> EnumerateSubKeys()
    {
        var result = new List<string>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(RegistryKeys.VirtualDesktopsSub);
            if (root is null)
            {
                return result;
            }

            foreach (var name in root.GetSubKeyNames())
            {
                if (!result.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(name);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "枚举虚拟桌面子键失败: {Message}", ex.Message);
        }

        return result;
    }
}
