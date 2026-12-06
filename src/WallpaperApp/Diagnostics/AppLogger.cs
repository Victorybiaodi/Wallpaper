using Serilog;
using Serilog.Core;
using WallpaperApp.Services;

namespace WallpaperApp.Diagnostics;

/// <summary>Serilog 日志管线初始化：滚动文件 + 脱敏 Enricher。</summary>
public static class AppLogger
{
    private static Logger? _logger;

    /// <summary>初始化全局 logger（进程启动早期调用一次）。</summary>
    public static ILogger Initialize(IAppPaths paths, ISecretRegistry secrets)
    {
        if (_logger is not null)
        {
            return _logger;
        }

        var enricher = new SecretRedactionEnricher(secrets);
        _logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .Enrich.With(enricher)
            .WriteTo.File(
                Path.Combine(paths.LogsDir, "app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        Log.Logger = _logger;
        _logger.Information("日志初始化完成，目录: {Dir}", paths.LogsDir);
        return _logger;
    }

    /// <summary>获取已初始化的 logger；未初始化时返回静默 logger。</summary>
    public static ILogger Current => _logger ?? Serilog.Log.Logger;

    /// <summary>刷新并释放日志管线。</summary>
    public static void Close()
    {
        _logger?.Dispose();
        _logger = null;
    }
}
