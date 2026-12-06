namespace WallpaperApp.Models;

/// <summary>跨服务边界的统一操作结果（预期失败不抛异常）。</summary>
public sealed class OperationResult
{
    public bool Success { get; set; }
    public string ErrorCode { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;

    /// <summary>成功结果。</summary>
    public static OperationResult Ok(string message = "")
    {
        return new OperationResult { Success = true, Message = message };
    }

    /// <summary>失败结果。</summary>
    public static OperationResult Fail(string code, string message)
    {
        return new OperationResult { Success = false, ErrorCode = code, Message = message };
    }
}
