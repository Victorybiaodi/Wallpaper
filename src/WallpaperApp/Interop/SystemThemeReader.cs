using Microsoft.Win32;
using Serilog;
using WallpaperApp.Models;

namespace WallpaperApp.Interop;

/// <summary>
/// 读取系统深浅色主题（SystemUsesLightTheme 优先，AppsUseLightTheme 兜底）。
/// </summary>
public sealed class SystemThemeReader
{
    private readonly ILogger _log;

    public SystemThemeReader(ILogger log)
    {
        _log = log;
    }

    /// <summary>读取当前系统主题。</summary>
    public AppTheme Read()
    {
        var (systemLight, appsLight) = ReadRaw();
        // 与 Python 脚本一致：以 SystemUsesLightTheme 判定；缺失时退回 apps。
        var isLight = systemLight ?? appsLight ?? true;
        return isLight ? AppTheme.Light : AppTheme.Dark;
    }

    /// <summary>是否为浅色主题。</summary>
    public bool IsLightTheme() => Read() == AppTheme.Light;

    /// <summary>读取两个原始 DWORD 值（缺失返回 null）。</summary>
    public (bool? SystemLight, bool? AppsLight) ReadRaw()
    {
        bool? systemLight = null;
        bool? appsLight = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryKeys.ThemePersonalize);
            if (key is null)
            {
                _log.Debug("主题注册表键不存在，按浅色处理");
                return (null, null);
            }

            systemLight = ReadDword(key, "SystemUsesLightTheme");
            appsLight = ReadDword(key, "AppsUseLightTheme");
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "读取主题注册表失败: {Message}", ex.Message);
        }

        return (systemLight, appsLight);
    }

    private static bool? ReadDword(RegistryKey key, string name)
    {
        var value = key.GetValue(name);
        return value switch
        {
            int i => i != 0,
            long l => l != 0,
            _ => null
        };
    }
}
