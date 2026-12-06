using Serilog.Core;
using Serilog.Events;

namespace WallpaperApp.Diagnostics;

/// <summary>
/// Serilog 富化器：把日志事件属性中的已登记密钥与 apikey= 查询参数替换为 ***REDACTED***。
/// </summary>
public sealed class SecretRedactionEnricher : ILogEventEnricher
{
    private const string Redacted = "***REDACTED***";
    private static readonly string[] ApiKeyMarkers = { "apikey=", "api_key=" };

    private readonly ISecretRegistry _secrets;

    public SecretRedactionEnricher(ISecretRegistry secrets)
    {
        _secrets = secrets;
    }

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var secrets = _secrets.GetAll();
        foreach (var property in logEvent.Properties.Keys.ToList())
        {
            if (logEvent.Properties[property] is not ScalarValue { Value: string text })
            {
                continue;
            }

            var redacted = text;
            foreach (var secret in secrets)
            {
                if (!string.IsNullOrEmpty(secret))
                {
                    redacted = redacted.Replace(secret, Redacted, StringComparison.Ordinal);
                }
            }

            redacted = RedactApiKeyParam(redacted);
            if (!ReferenceEquals(redacted, text) && redacted != text)
            {
                logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(property, redacted));
            }
        }
    }

    /// <summary>兜底：把形如 apikey=xxx / api_key=xxx 的查询参数替换为脱敏标记。</summary>
    private static string RedactApiKeyParam(string text)
    {
        var result = text;
        foreach (var marker in ApiKeyMarkers)
        {
            var idx = result.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            while (idx >= 0)
            {
                var start = idx + marker.Length;
                var end = start;
                while (end < result.Length && result[end] != '&' && result[end] != ' ' && result[end] != '"')
                {
                    end++;
                }

                if (end > start)
                {
                    result = result[..start] + Redacted + result[end..];
                }

                idx = result.IndexOf(marker, end, StringComparison.OrdinalIgnoreCase);
            }
        }

        return result;
    }
}
