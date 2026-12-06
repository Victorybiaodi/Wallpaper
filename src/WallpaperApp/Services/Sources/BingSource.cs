using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using WallpaperApp.Models;

namespace WallpaperApp.Services.Sources;

/// <summary>Bing 每日推荐图源（P1，首版接入来源下拉，功能可用）。</summary>
public sealed class BingSource : IWallpaperSource
{
    // 取最近 2 张：当 idx=0 与上一张相同时可回退到索引 1，避免连续换图失败
    private const string ArchiveEndpoint = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=2";
    private const string BingBase = "https://www.bing.com";
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36";
    private const int MinBytes = 50_000;

    private readonly HttpClient _http;

    public BingSource(HttpClient http)
    {
        _http = http;
    }

    public SourceKind Kind => SourceKind.Bing;

    public async Task<WallpaperCandidate> FetchAsync(SourceConfig config, FetchContext context, CancellationToken ct)
    {
        using var metaRequest = new HttpRequestMessage(HttpMethod.Get, ArchiveEndpoint);
        metaRequest.Headers.UserAgent.ParseAdd(UserAgent);
        using var metaTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var metaLinked = CancellationTokenSource.CreateLinkedTokenSource(ct, metaTimeout.Token);
        using var metaResponse = await _http.SendAsync(metaRequest, metaLinked.Token).ConfigureAwait(false);
        metaResponse.EnsureSuccessStatusCode();

        var json = await metaResponse.Content.ReadAsStringAsync(metaLinked.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("images", out var images) || images.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Bing 当日无图片");
        }

        // 遍历候选（索引 0、1…），选第一张与上一张不同的 URL；全相同或只有一张时回退首张。
        JsonElement chosen = images[0];
        var chosenUrl = string.Empty;
        foreach (var candidate in images.EnumerateArray())
        {
            var rel = candidate.TryGetProperty("url", out var cu) ? cu.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(rel))
            {
                continue;
            }

            var full = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? rel : BingBase + rel;
            if (string.IsNullOrWhiteSpace(context.ExcludeUrl) ||
                !string.Equals(full, context.ExcludeUrl, StringComparison.OrdinalIgnoreCase))
            {
                chosen = candidate;
                chosenUrl = full;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(chosenUrl))
        {
            // 所有候选都与上一张相同（例如仅一张），回退首张，交由外层重试/去重处理
            var rel = images[0].TryGetProperty("url", out var fu) ? fu.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(rel))
            {
                throw new InvalidOperationException("Bing 结果缺少 url");
            }
            chosen = images[0];
            chosenUrl = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? rel : BingBase + rel;
        }

        var first = chosen;
        var imgUrl = chosenUrl;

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

        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "win_wallpaper_tool", "wallpapers");
        Directory.CreateDirectory(dir);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var localPath = Path.Combine(dir, $"wp-bing-{stamp}.jpg");
        await File.WriteAllBytesAsync(localPath, bytes, ct).ConfigureAwait(false);

        var id = first.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "bing" : "bing";

        return new WallpaperCandidate
        {
            LocalPath = localPath,
            SourceUrl = imgUrl,
            WallpaperId = id,
            Tag = "bing-daily"
        };
    }
}
