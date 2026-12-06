using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Serilog;
using WallpaperApp.Diagnostics;
using WallpaperApp.Models;

namespace WallpaperApp.Services;

/// <summary>
/// 配置读写服务：API 密钥用 DPAPI 加密后以 enc: 前缀保存，并登记到脱敏管线。
/// </summary>
public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // 产物统一 camelCase，符合 ARCHITECTURE.md §8.2 配置样例；
        // PropertyNameCaseInsensitive 保证旧版 PascalCase 的 config.json 仍可正常读取。
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    // DPAPI 附加熵，降低同机其他程序解密的可能性（固定值以便重启后可解密）。
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("win_wallpaper_tool_v1_entropy");

    private readonly IAppPaths _paths;
    private readonly ISecretRegistry _secrets;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AppConfig? _cache;

    public ConfigService(IAppPaths paths, ISecretRegistry secrets, ILogger log)
    {
        _paths = paths;
        _secrets = secrets;
        _log = log;
    }

    /// <summary>读取配置；文件不存在或损坏时返回默认配置。</summary>
    public async Task<AppConfig> LoadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_cache is not null)
            {
                // 返回副本：ViewModel 会直接改字段后保存，若交出缓存本体，
                // 未点保存的改动也会污染缓存并可能被其它保存路径写盘。
                return _cache.DeepClone();
            }

            AppConfig config;
            if (!File.Exists(_paths.ConfigPath))
            {
                config = AppConfig.CreateDefault();
                await SaveCoreAsync(config).ConfigureAwait(false);
            }
            else
            {
                try
                {
                    var json = await File.ReadAllTextAsync(_paths.ConfigPath, Encoding.UTF8).ConfigureAwait(false);
                    config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? AppConfig.CreateDefault();
                }
                catch (Exception ex)
                {
                    _log.Warning(ex, "配置读取失败，使用默认配置: {Message}", ex.Message);
                    config = AppConfig.CreateDefault();
                }
            }

            config.EnsureDefaults();
            // P0 修复：反序列化后 ApiKey 是 enc: 密文，必须解密回填为明文供运行时使用，
            // 否则 WallhavenSource 会把 enc:xxx 原样塞进 X-API-Key 请求头，UI 也会显示密文。
            DecryptKeys(config);
            RegisterSecrets(config);
            _cache = config;
            return config.DeepClone();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>保存配置（加密密钥后写盘），并刷新缓存。</summary>
    public async Task SaveAsync(AppConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        cfg.EnsureDefaults();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await SaveCoreAsync(cfg).ConfigureAwait(false);
            RegisterSecrets(cfg);
            _cache = cfg.DeepClone();
            _log.Information("配置已保存: 主题定制={ThemeCustomization} 跟随主题={FollowTheme} 外观={AppThemeMode} 适应={FitMode}",
                cfg.ThemeCustomization, cfg.FollowTheme, cfg.AppThemeMode, cfg.FitMode);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>使内存缓存失效（外部修改配置文件后调用）。</summary>
    public void Invalidate()
    {
        _cache = null;
    }

    private async Task SaveCoreAsync(AppConfig cfg)
    {
        // 写出前把三套来源的密钥换成密文副本，避免污染运行时的明文对象。
        var copy = new AppConfig
        {
            SchemaVersion = cfg.SchemaVersion,
            ThemeCustomization = cfg.ThemeCustomization,
            LightSource = CloneWithEncryptedKey(cfg.LightSource),
            DarkSource = CloneWithEncryptedKey(cfg.DarkSource),
            SingleSource = CloneWithEncryptedKey(cfg.SingleSource),
            FitMode = cfg.FitMode,
            Autostart = cfg.Autostart,
            FollowTheme = cfg.FollowTheme,
            AppThemeMode = cfg.AppThemeMode,
            SunriseMode = cfg.SunriseMode,
            ScheduledSwitch = cfg.ScheduledSwitch,
            ScheduleMode = cfg.ScheduleMode,
            FixedTimeMode = cfg.FixedTimeMode,
            ScheduledTime = cfg.ScheduledTime,
            DarkStartTime = cfg.DarkStartTime,
            LightStartTime = cfg.LightStartTime,
            ScheduleIntervalMinutes = cfg.ScheduleIntervalMinutes,
            SunriseOffsetMinutes = cfg.SunriseOffsetMinutes,
            SunsetOffsetMinutes = cfg.SunsetOffsetMinutes,
            Latitude = cfg.Latitude,
            Longitude = cfg.Longitude,
            SyncLockScreen = cfg.SyncLockScreen,
            ThemePollSeconds = cfg.ThemePollSeconds,
            RetryCount = cfg.RetryCount,
            RetryDelaySeconds = cfg.RetryDelaySeconds
        };

        var json = JsonSerializer.Serialize(copy, JsonOptions);
        var tmp = _paths.ConfigPath + ".tmp";
        await File.WriteAllTextAsync(tmp, json, new UTF8Encoding(false)).ConfigureAwait(false);
        File.Move(tmp, _paths.ConfigPath, overwrite: true);
    }

    private SourceConfig CloneWithEncryptedKey(SourceConfig source)
    {
        var clone = source.Clone();
        clone.ApiKey = Encrypt(source.ApiKey);
        return clone;
    }

    /// <summary>把三套来源的 ApiKey 由 enc: 密文解密回填为明文（对明文输入幂等）。</summary>
    private void DecryptKeys(AppConfig cfg)
    {
        cfg.LightSource.ApiKey = Decrypt(cfg.LightSource.ApiKey);
        cfg.DarkSource.ApiKey = Decrypt(cfg.DarkSource.ApiKey);
        cfg.SingleSource.ApiKey = Decrypt(cfg.SingleSource.ApiKey);
    }

    /// <summary>登记明文密钥供日志脱敏（调用前 ApiKey 已是明文）。</summary>
    private void RegisterSecrets(AppConfig cfg)
    {
        _secrets.Register(cfg.LightSource.ApiKey);
        _secrets.Register(cfg.DarkSource.ApiKey);
        _secrets.Register(cfg.SingleSource.ApiKey);
    }

    /// <summary>加密明文；已是 enc: 前缀则原样返回。</summary>
    internal string Encrypt(string plain)
    {
        if (string.IsNullOrEmpty(plain) || plain.StartsWith("enc:", StringComparison.Ordinal))
        {
            return plain;
        }

        try
        {
            var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
            return "enc:" + Convert.ToBase64String(bytes);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "API 密钥加密失败，改为空值保存: {Message}", ex.Message);
            return string.Empty;
        }
    }

    /// <summary>解密 enc: 前缀密文；非密文原样返回。</summary>
    internal string Decrypt(string stored)
    {
        if (string.IsNullOrEmpty(stored) || !stored.StartsWith("enc:", StringComparison.Ordinal))
        {
            return stored;
        }

        try
        {
            var bytes = Convert.FromBase64String(stored[4..]);
            var plain = ProtectedData.Unprotect(bytes, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "API 密钥解密失败: {Message}", ex.Message);
            return string.Empty;
        }
    }
}
