using WallpaperApp.Models;

namespace WallpaperApp.Services;

/// <summary>
/// 触发协调器：自动触发（Theme/Schedule）按自然分钟去重；Manual 绕过去重并取消在途自动换图。
/// </summary>
public sealed class TriggerCoordinator
{
    private DateTime _lastAutoMinute = DateTime.MinValue;
    private CancellationTokenSource? _autoCts;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// 尝试执行换图动作；返回操作结果。被去重丢弃时返回 Ok("DUPLICATED")。
    /// </summary>
    public async Task<OperationResult> TryRunAsync(
        TriggerSource source, Func<CancellationToken, Task<OperationResult>> action)
    {
        var isManual = source == TriggerSource.Manual;
        CancellationToken token;

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!isManual && IsAutoDuplicate(source))
            {
                return OperationResult.Ok("DUPLICATED");
            }

            // 任何新触发都取消在途的「自动」换图；手动触发自身的 token 独立，
            // 不会被后续触发取消（用户显式意图优先）。
            _autoCts?.Cancel();
            _autoCts?.Dispose();
            _autoCts = null;

            if (isManual)
            {
                token = CancellationToken.None;
            }
            else
            {
                _autoCts = new CancellationTokenSource();
                token = _autoCts.Token;
                // 只有 Schedule 触发才推进分钟去重戳。Theme 已豁免去重，
                // 若这里也更新时间戳，会误杀同一分钟内的定时换图。
                if (source == TriggerSource.Schedule)
                {
                    _lastAutoMinute = DateTime.Now;
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            return await action(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return OperationResult.Ok("CANCELLED");
        }
    }

    /// <summary>
    /// 自动触发在同分钟内是否已放行过。
    /// 主题切换必须豁免：用户在系统设置里切浅色再切回深色经常发生在同一分钟内，
    /// 按分钟去重会把第二次（切回深色）直接丢弃，表现为「切回去没反应」。
    /// 主题触发由 ThemeMonitor 用「壁纸主题 vs 当前系统主题」做语义去重，这里不再按时间拦截。
    /// </summary>
    private bool IsAutoDuplicate(TriggerSource source)
    {
        if (source == TriggerSource.Theme)
        {
            return false;
        }

        var now = DateTime.Now;
        var sameMinute = _lastAutoMinute.Year == now.Year
                         && _lastAutoMinute.Month == now.Month
                         && _lastAutoMinute.Day == now.Day
                         && _lastAutoMinute.Hour == now.Hour
                         && _lastAutoMinute.Minute == now.Minute;
        return sameMinute;
    }
}
