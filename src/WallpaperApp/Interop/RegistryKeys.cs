namespace WallpaperApp.Interop;

/// <summary>注册表键路径集中声明。</summary>
internal static class RegistryKeys
{
    public const string ThemePersonalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string Desktop = @"Control Panel\Desktop";
    public const string ExplorerWallpapers = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
    public const string VirtualDesktopsParent = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    public const string VirtualDesktopsSub = VirtualDesktopsParent + @"\Desktops";
    public const string AutostartRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string AutostartValueName = "WinWallpaperTool";
}
