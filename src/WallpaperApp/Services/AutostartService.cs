using Microsoft.Win32;
using Serilog;
using WallpaperApp.Interop;

namespace WallpaperApp.Services;

/// <summary>开机自启：HKCU\Software\Microsoft\Windows\CurrentVersion\Run 增删。</summary>
public sealed class AutostartService
{
    private readonly ILogger _log;

    public AutostartService(ILogger log)
    {
        _log = log;
    }

    /// <summary>查询是否已启用自启。</summary>
    public bool IsEnabled()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RegistryKeys.AutostartRun);
            var value = run?.GetValue(RegistryKeys.AutostartValueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "查询自启失败: {Message}", ex.Message);
            return false;
        }
    }

    /// <summary>
    /// 迁移旧版自启命令：程序集由 WallpaperApp.exe 改名为 Wallpaper.exe 后，
    /// 注册表里的旧路径需在启动时更新，否则开机自启会失效。
    /// </summary>
    public void MigrateLegacyExecutable(string currentExePath)
    {
        if (string.IsNullOrWhiteSpace(currentExePath)) return;
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RegistryKeys.AutostartRun, writable: true);
            var command = run?.GetValue(RegistryKeys.AutostartValueName) as string;
            if (string.IsNullOrWhiteSpace(command) ||
                !command.Contains("WallpaperApp.exe", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var suffix = command.Contains("--startup", StringComparison.OrdinalIgnoreCase) ? " --startup" : string.Empty;
            run!.SetValue(RegistryKeys.AutostartValueName, $"\"{currentExePath}\"{suffix}", RegistryValueKind.String);
            _log.Information("已迁移旧版自启路径到: {Path}", currentExePath);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "迁移自启路径失败: {Message}", ex.Message);
        }
    }

    /// <summary>启用或关闭自启。</summary>
    public void SetEnabled(bool enabled, string exePath)
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RegistryKeys.AutostartRun, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RegistryKeys.AutostartRun, writable: true);
            if (run is null)
            {
                return;
            }

            if (enabled)
            {
                // 静默后台启动：附加 --startup 参数
                var command = $"\"{exePath}\" --startup";
                run.SetValue(RegistryKeys.AutostartValueName, command, RegistryValueKind.String);
                _log.Information("已启用开机自启: {Command}", command);
            }
            else
            {
                run.DeleteValue(RegistryKeys.AutostartValueName, throwOnMissingValue: false);
                _log.Information("已关闭开机自启");
            }
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "设置自启失败: {Message}", ex.Message);
        }
    }
}
