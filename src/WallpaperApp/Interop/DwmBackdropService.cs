using System.Windows;
using System.Windows.Interop;
using Serilog;

namespace WallpaperApp.Interop;

/// <summary>
/// 窗口 Mica 背景与标题栏深色模式（Win11 22621+ 生效，Win10 自动回退纯色）。
/// </summary>
public sealed class DwmBackdropService
{
    private readonly ILogger _log;

    public DwmBackdropService(ILogger log)
    {
        _log = log;
    }

    /// <summary>对窗口应用 Mica 背景与深浅标题栏。</summary>
    public void ApplyMica(IntPtr hwnd, bool darkMode)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var backdrop = NativeMethods.DWMSBT_MAINWINDOW;
            var hr = NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
            LogHr("Mica 背景", hr);

            var dark = darkMode ? 1 : 0;
            hr = NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            LogHr("标题栏深色模式", hr);

            // 原生标题栏按钮区域与软件主题保持一致；否则系统会按「标题栏显示强调色」
            // 设置画成蓝色，与深色/浅色界面割裂。COLORREF 为 0x00BBGGRR。
            var caption = darkMode ? 0x002D2D2D : 0x00FFFFFF;
            hr = NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeMethods.DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
            LogHr("标题栏颜色", hr);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "应用 Mica 失败: {Message}", ex.Message);
        }
    }

    /// <summary>从 WPF Window 取句柄并在加载完成后应用。</summary>
    public void ApplyMica(Window window, bool darkMode)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        ApplyMica(hwnd, darkMode);
    }

    private void LogHr(string what, int hr)
    {
        if (hr < 0)
        {
            _log.Debug("{What} 不受当前系统支持 (hr={Hr})，已优雅回退", what, hr);
        }
    }
}
