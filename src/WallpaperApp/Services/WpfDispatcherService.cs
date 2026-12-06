using System.Windows;

namespace WallpaperApp.Services;

/// <summary>基于 WPF Application.Current.Dispatcher 的实现。</summary>
public sealed class WpfDispatcherService : IDispatcherService
{
    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action).Task;
    }
}
