using System.Windows;
using System.Windows.Media;
using WallpaperApp.Interop;
using WallpaperApp.Models;

namespace WallpaperApp.Services;

/// <summary>
/// 软件外观服务：按 ThemeMode 切换深浅色画刷，仅改变软件自身外观，
/// 不改变系统主题与壁纸。通过修改单例 SolidColorBrush.Color 使 DynamicResource 自动刷新。
/// </summary>
public sealed class AppThemeService
{
    /// <summary>当前注入到 Application.Resources 的主题画刷字典（键为 App.XxxBrush）。</summary>
    private ResourceDictionary? _brushDictionary;

    private readonly SystemThemeReader _reader;
    private AppTheme? _applied;

    /// <summary>外观主题已变化（供窗口刷新 Mica 标题栏等）。</summary>
    public event Action<AppTheme>? AppearanceChanged;

    public AppThemeService(SystemThemeReader reader)
    {
        _reader = reader;
    }

    /// <summary>当前已应用的主题（提供内部判定）。</summary>
    public AppTheme AppliedTheme => _applied ?? _reader.Read();

    /// <summary>应用外观模式。</summary>
    public void Apply(ThemeMode mode, AppTheme systemTheme)
    {
        var effective = mode switch
        {
            ThemeMode.Light => AppTheme.Light,
            ThemeMode.Dark => AppTheme.Dark,
            _ => systemTheme
        };
        var changed = _applied != effective;
        _applied = effective;

        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var dark = effective == AppTheme.Dark;
        ApplyBrushDictionary(app, dark);

        if (changed)
        {
            AppearanceChanged?.Invoke(effective);
        }
        Serilog.Log.Logger.Information("外观主题已应用: 模式={Mode} 生效={Effective} 背景={Bg}",
            mode, effective, dark ? "#202020" : "#F3F3F3");
    }

    /// <summary>按配置应用（跟随系统时读取当前系统主题）。</summary>
    public void ApplyConfigured(ThemeMode mode)
    {
        Apply(mode, _reader.Read());
    }

    /// <summary>当前系统是否为深色，供 Mica 标题栏判定。</summary>
    public bool IsSystemDark()
    {
        return _reader.Read() == AppTheme.Dark;
    }

    /// <summary>
    /// 以「主题字典整体替换」方式注入画刷。每次生成全新的画刷字典并替换掉旧的，
    /// DynamicResource 会重新解析到新画刷，界面即时换色；绕开 WPF 冻结画刷无法改属性
    /// 的限制。旧字典从 MergedDictionaries 移除后由 GC 回收。
    /// </summary>
    private void ApplyBrushDictionary(Application app, bool dark)
    {
        var dict = new ResourceDictionary();
        void Add(string key, string hex) =>
            dict[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        Add("App.BackgroundBrush", dark ? "#202020" : "#F3F3F3");
        // 标题栏实色：与 DWMWA_CAPTION_COLOR 保持一致，遮住 Mica 透出的浅色补丁
        Add("App.CaptionBrush", dark ? "#2D2D2D" : "#FFFFFF");
        Add("App.CardBrush", dark ? "#2D2D2D" : "#FFFFFF");
        Add("App.CardAltBrush", dark ? "#323232" : "#FAFAFA");
        Add("App.TextBrush", dark ? "#F5F5F5" : "#1B1B1B");
        Add("App.TextSecondaryBrush", dark ? "#B8B8B8" : "#616161");
        Add("App.BorderBrush", dark ? "#3B3B3B" : "#E5E5E5");
        Add("App.DividerBrush", dark ? "#3B3B3B" : "#E5E5E5");
        Add("App.AccentBrush", dark ? "#4CC2FF" : "#0067C0");
        Add("App.AccentHoverBrush", dark ? "#63CBFF" : "#005A9E");
        Add("App.ToggleOffBrush", dark ? "#5A5A5A" : "#E6E6E6");
        Add("App.InputBrush", dark ? "#3B3B3B" : "#FFFFFF");
        Add("App.HoverBrush", dark ? "#0FFFFFFF" : "#0A000000");
        Add("App.DisabledBrush", dark ? "#3B3B3B" : "#E9E9E9");
        Add("App.ScrollThumbBrush", dark ? "#6A6A6A" : "#A8A8A8");
        Add("App.ScrollThumbHoverBrush", dark ? "#8A8A8A" : "#7A7A7A");
        // 预览显示器：浅色主题用黑色机身、深色主题用白色机身（反显保证任何背景下可见）
        Add("App.MonitorBezelBrush", dark ? "#E8E8E8" : "#161616");
        Add("App.MonitorBezelBorderBrush", dark ? "#FFFFFF" : "#3A3A3A");
        Add("App.MonitorStandBrush", dark ? "#CFCFCF" : "#2A2A2A");
        // 参考图式窄边框显示器：金属渐变按主题反显
        dict["App.MonitorBezelLightColor"] = (Color)ColorConverter.ConvertFromString(dark ? "#FFFFFF" : "#4A4A4A");
        dict["App.MonitorBezelColor"] = (Color)ColorConverter.ConvertFromString(dark ? "#E4E4E4" : "#242424");
        dict["App.MonitorBezelDarkColor"] = (Color)ColorConverter.ConvertFromString(dark ? "#B8B8B8" : "#0D0D0D");
        dict["App.MonitorStandLightColor"] = (Color)ColorConverter.ConvertFromString(dark ? "#FFFFFF" : "#5A5A5A");
        dict["App.MonitorStandDarkColor"] = (Color)ColorConverter.ConvertFromString(dark ? "#A8A8A8" : "#171717");

        var merged = app.Resources.MergedDictionaries;
        if (_brushDictionary is not null)
        {
            merged.Remove(_brushDictionary);
        }
        merged.Add(dict);
        _brushDictionary = dict;
    }
}
