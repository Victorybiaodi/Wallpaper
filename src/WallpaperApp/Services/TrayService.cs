using System.Drawing;
using System.Windows.Forms;

namespace WallpaperApp.Services;

/// <summary>
/// 系统托盘图标：常驻后台检测主题切换时提供运行状态感知与快捷入口。
/// WPF 与 WinForms 混用：NotifyIcon 依附于 WPF UI 线程的 Dispatcher 消息循环，
/// 左键单击/双击打开主界面，右键菜单提供「打开主界面」「退出」。
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Action _openMainWindow;
    private readonly Action _exitApplication;
    private bool _disposed;

    /// <summary>创建托盘图标。openMainWindow / exitApplication 均在 UI 线程被调用。</summary>
    public TrayService(Action openMainWindow, Action exitApplication)
    {
        _openMainWindow = openMainWindow;
        _exitApplication = exitApplication;

        _menu = new ContextMenuStrip();
        _menu.Items.Add("打开主界面", image: null, onClick: (_, _) => SafeInvoke(_openMainWindow));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出", image: null, onClick: (_, _) => SafeInvoke(_exitApplication));

        _notifyIcon = new NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "Wallpaper - 后台运行中",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.MouseClick += OnMouseClick;
        _notifyIcon.MouseDoubleClick += OnMouseDoubleClick;
    }

    /// <summary>更新悬停提示文本（用于反映当前运行状态）。</summary>
    public void SetText(string text)
    {
        if (!_disposed)
        {
            _notifyIcon.Text = text;
        }
    }

    private static void SafeInvoke(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // 托盘回调异常不应导致应用退出
        }
    }

    private void OnMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            SafeInvoke(_openMainWindow);
        }
    }

    private void OnMouseDoubleClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            SafeInvoke(_openMainWindow);
        }
    }

    /// <summary>优先使用项目内嵌的 app.ico，失败时回退系统图标。</summary>
    private static Icon CreateIcon()
    {
        try
        {
            var info = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Resources/app.ico", UriKind.Absolute));
            if (info?.Stream is not null)
            {
                using (info.Stream)
                {
                    return new Icon(info.Stream);
                }
            }
        }
        catch
        {
            // 资源缺失时回退
        }
        return SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        _notifyIcon.MouseClick -= OnMouseClick;
        _notifyIcon.MouseDoubleClick -= OnMouseDoubleClick;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip = null;
        _menu.Dispose();
        _notifyIcon.Dispose();
    }
}
