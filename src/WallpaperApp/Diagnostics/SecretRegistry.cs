using System.Collections.Concurrent;

namespace WallpaperApp.Diagnostics;

/// <summary>
/// 线程安全的敏感信息登记实现。
/// </summary>
public sealed class SecretRegistry : ISecretRegistry
{
    private readonly ConcurrentDictionary<string, byte> _secrets = new(StringComparer.Ordinal);

    public void Register(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret) || secret.StartsWith("enc:", StringComparison.Ordinal))
        {
            return;
        }

        _secrets.TryAdd(secret, 0);
    }

    public IReadOnlyCollection<string> GetAll()
    {
        return _secrets.Keys.ToArray();
    }
}
