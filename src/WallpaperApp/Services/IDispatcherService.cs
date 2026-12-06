namespace WallpaperApp.Services;

/// <summary>把后台线程的工作切回 UI Dispatcher。</summary>
public interface IDispatcherService
{
    /// <summary>在 UI 线程异步执行动作。</summary>
    Task InvokeAsync(Action action);
}
