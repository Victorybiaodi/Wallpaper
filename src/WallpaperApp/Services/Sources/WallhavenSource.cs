using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using Serilog;
using WallpaperApp.Models;

namespace WallpaperApp.Services.Sources;

/// <summary>
/// Wallhaven 图源：多 Tag 随机、排除上一张、purity 掩码、atleast/ratios、下载校验。
/// </summary>
public sealed class WallhavenSource : IWallpaperSource
{
    private const string SearchEndpoint = "https://wallhaven.cc/api/v1/search";
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36";
    private const int MinBytes = 50_000;

    private readonly HttpClient _http;
    private readonly ILogger _log;

    public WallhavenSource(HttpClient http, ILogger log)
    {
        _http = http;
        _log = log;
    }

    public SourceKind Kind => SourceKind.Wallhaven;

    public async Task<WallpaperCandidate> FetchAsync(SourceConfig config, FetchContext context, CancellationToken ct)
    {
        var tag = PickTag(config, context.ExcludeTag);
        var query = BuildQuery(config, context, tag);
        using var metaRequest = new HttpRequestMessage(HttpMethod.Get, query);
        metaRequest.Headers.UserAgent.ParseAdd(UserAgent);
        metaRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(config.ApiKey))
        {
            metaRequest.Headers.TryAddWithoutValidation("X-API-Key", config.ApiKey);
        }

        using var metaTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var metaLinked = CancellationTokenSource.CreateLinkedTokenSource(ct, metaTimeout.Token);
        using var metaResponse = await _http.SendAsync(metaRequest, HttpCompletionOption.ResponseHeadersRead, metaLinked.Token).ConfigureAwait(false);
        metaResponse.EnsureSuccessStatusCode();

        var json = await metaResponse.Content.ReadAsStringAsync(metaLinked.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var items) || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0)
        {
            throw new InvalidOperationException($"Tag 无结果: {tag}");
        }

        // 命中上一张 URL 时跳到下一张
        JsonElement? pick = null;
        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("path", out var pathProp))
            {
                continue;
            }

            var path = pathProp.GetString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(context.ExcludeUrl) &&
                string.Equals(path, context.ExcludeUrl, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            pick = item;
            break;
        }

        var chosen = pick ?? items[0];
        var imgUrl = chosen.TryGetProperty("path", out var p) ? p.GetString() ?? string.Empty : string.Empty;
        if (string.IsNullOrWhiteSpace(imgUrl))
        {
            throw new InvalidOperationException("API 结果缺少 path");
        }

        var wallpaperId = chosen.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "unknown" : "unknown";

        using var imgRequest = new HttpRequestMessage(HttpMethod.Get, imgUrl);
        imgRequest.Headers.UserAgent.ParseAdd(UserAgent);
        using var imgTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var imgLinked = CancellationTokenSource.CreateLinkedTokenSource(ct, imgTimeout.Token);
        using var imgResponse = await _http.SendAsync(imgRequest, HttpCompletionOption.ResponseHeadersRead, imgLinked.Token).ConfigureAwait(false);
        imgResponse.EnsureSuccessStatusCode();

        var bytes = await imgResponse.Content.ReadAsByteArrayAsync(imgLinked.Token).ConfigureAwait(false);
        if (bytes.Length < MinBytes)
        {
            throw new InvalidOperationException($"图片过小: {bytes.Length} 字节");
        }

        var ext = imgUrl.Contains(".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var fileName = $"wp-{config.Kind}-{context.Attempt}-{stamp}-{Sanitize(wallpaperId)}{ext}";
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "win_wallpaper_tool", "wallpapers");
        Directory.CreateDirectory(dir);
        var localPath = Path.Combine(dir, fileName);
        await File.WriteAllBytesAsync(localPath, bytes, ct).ConfigureAwait(false);

        _log.Debug("Wallhaven 拉取成功: tag={Tag} id={Id} bytes={Bytes}", tag, wallpaperId, bytes.Length);

        return new WallpaperCandidate
        {
            LocalPath = localPath,
            SourceUrl = imgUrl,
            WallpaperId = wallpaperId,
            Tag = tag
        };
    }

    /// <summary>构造 search 查询串（apikey 走 header，URL 中不出现密钥）。</summary>
    internal string BuildQuery(SourceConfig config, FetchContext context, string tag)
    {
        var purity = MapPurity(config.Purity);
        var parts = new List<string>
        {
            $"q=id:{Uri.EscapeDataString(tag)}",
            $"atleast={Uri.EscapeDataString(config.AtLeast)}",
            $"ratios={Uri.EscapeDataString(config.Ratios)}",
            "sorting=random",
            "categories=111",
            $"purity={purity}"
        };
        return SearchEndpoint + "?" + string.Join("&", parts);
    }

    /// <summary>从 Tag 池随机取一个，尽量排除上一张；仅剩 1 个时不排除。</summary>
    internal string PickTag(SourceConfig config, string excludeTag)
    {
        var pool = config.TagIds.Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        if (pool.Count == 0)
        {
            throw new InvalidOperationException("Tag ID 池为空");
        }

        var choices = pool.Count > 1
            ? pool.Where(t => !string.Equals(t, excludeTag, StringComparison.OrdinalIgnoreCase)).ToList()
            : pool;
        if (choices.Count == 0)
        {
            choices = pool;
        }

        var index = Random.Shared.Next(choices.Count);
        return choices[index].Trim();
    }

    /// <summary>级别列表 → 3 位 purity 掩码；空列表按仅 SFW(100)。</summary>
    internal string MapPurity(IReadOnlyCollection<string> levels)
    {
        var safe = 0;
        var sketchy = 0;
        var nsfw = 0;

        foreach (var level in levels)
        {
            switch (level)
            {
                case nameof(PurityLevel.Safe): safe = 1; break;
                case nameof(PurityLevel.Sketchy): sketchy = 1; break;
                case nameof(PurityLevel.Nsfw): nsfw = 1; break;
            }
        }

        if (safe == 0 && sketchy == 0 && nsfw == 0)
        {
            safe = 1; // 未勾选 → 默认仅 SFW
        }

        return string.Concat(safe.ToString(CultureInfo.InvariantCulture),
            sketchy.ToString(CultureInfo.InvariantCulture),
            nsfw.ToString(CultureInfo.InvariantCulture));
    }

    private static string Sanitize(string value)
    {
        var chars = value.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').Take(24).ToArray();
        return chars.Length == 0 ? "x" : new string(chars);
    }
}
