namespace WallpaperApp.Diagnostics;

/// <summary>
/// 敏感信息登记处：把明文密钥登记进来，供日志管线统一脱敏。
/// </summary>
public interface ISecretRegistry
{
    /// <summary>登记一个需要脱敏的明文值。</summary>
    void Register(string? secret);

    /// <summary>获取全部已登记明文值。</summary>
    IReadOnlyCollection<string> GetAll();
}
