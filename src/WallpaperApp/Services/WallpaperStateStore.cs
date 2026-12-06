using System.Text;
using System.Text.Json;
using Serilog;
using WallpaperApp.Models;

namespace WallpaperApp.Services;

/// <summary>当前壁纸状态持久化（state.json）。</summary>
public sealed class WallpaperStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // 与 config.json 保持一致，产物统一 camelCase；大小写不敏感保证旧 state.json 可读。
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly IAppPaths _paths;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WallpaperStateStore(IAppPaths paths, ILogger log)
    {
        _paths = paths;
        _log = log;
    }

    /// <summary>读取状态；文件不存在或损坏时返回空状态。</summary>
    public async Task<WallpaperState> LoadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!File.Exists(_paths.StatePath))
            {
                return new WallpaperState();
            }

            try
            {
                var json = await File.ReadAllTextAsync(_paths.StatePath, Encoding.UTF8).ConfigureAwait(false);
                return JsonSerializer.Deserialize<WallpaperState>(json, JsonOptions) ?? new WallpaperState();
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "状态读取失败，使用空状态: {Message}", ex.Message);
                return new WallpaperState();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>保存状态（原子写）。</summary>
    public async Task SaveAsync(WallpaperState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var json = JsonSerializer.Serialize(state, JsonOptions);
            var tmp = _paths.StatePath + ".tmp";
            await File.WriteAllTextAsync(tmp, json, new UTF8Encoding(false)).ConfigureAwait(false);
            File.Move(tmp, _paths.StatePath, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }
}
