# 壁纸工具（win_wallpaper_tool）系统架构设计与任务分解

> 文档版本：v1.0 ｜ 作者：高见远（架构师）｜ 语言：中文 ｜ 状态：可实施
> 输入：`docs/PRD.md`、`wallpaper-ui-mockup.html`（方案 C 定稿）、`wallhaven-theme-wallpaper.py`、`set-lockscreen.ps1`
> 项目根目录：仓库根目录（`./`）

---

## 设计目标与硬约束（验收锚点）

| 编号 | 能力 | 架构保证手段 |
| --- | --- | --- |
| G1 | 主题跟随换图（深浅色切换自动换） | `ThemeMonitor` 轮询注册表 + `TriggerCoordinator` 去重 → `WallpaperEngine` |
| G2 | 多 Tag 随机 + 排除上一张 | `IWallpaperSource.FetchAsync(FetchContext)` 传入 `ExcludeTag/ExcludeUrl`，各数据源自行保证 |
| G3 | 只保留当前一张 | `ImageFileService.KeepOnlyCurrentAsync()` 在换图成功后清理 `wallpapers/` 目录 |
| G4 | 全虚拟桌面同步 | `VirtualDesktopRegistry` 以 `VirtualDesktopIDs` 为准写每桌 `Wallpaper` 值，子键枚举兜底 |
| G5 | 壁纸适应效果 5 种 | `WallpaperInterop.ApplyFitMode()` 映射 `WallpaperStyle`/`TileWallpaper` + `SPI_SETDESKWALLPAPER` |
| G6 | 锁屏同步 | `WinRtLockScreen` 直接调 WinRT，**不启动任何外部进程**，从根上杜绝黑窗口 |
| G7 | DPAPI 加密 + 日志脱敏 | `ConfigService` 用 `ProtectedData(DPAPI)` 加密密钥，`SecretRegistry` + `SecretRedactionEnricher` 脱敏 |
| G8 | 单实例 + 激活已有窗口 | 命名 `Mutex` + `RegisterWindowMessage` 广播 `WM_SHOWME` |
| G9 | 双击 exe 即用 | `OutputType=WinExe` + `PublishSingleFile` + `SelfContained`，无 Python/PowerShell 运行时依赖 |

---

# Part A — 系统设计

## 1. 实现方案与技术选型

### 1.1 难点分析

| 难点 | 说明 | 应对方案 |
| --- | --- | --- |
| **深浅色主题检测** | `SystemEvents.UserPreferenceChanged` 在部分系统对 `ImmersiveColorSet` 不可靠；`SystemUsesLightTheme`/`AppsUseLightTheme` 由 PowerToys Light Switch 等写入注册表，无系统事件。 | 以 **15s 定时轮询注册表**为主（与 Python 脚本行为一致、可靠），`SystemEvents.UserPreferenceChanged(General)` 作为加速器；两者都只产生「主题变化」信号，不改变换图逻辑。 |
| **触发撞车** | 主题切换与定时换图可能同分钟命中，导致连换两张、旧图被误删。 | `TriggerCoordinator` 以「自然分钟」为去重键，同一分钟仅放行一次自动触发；**手动「换一张」绕过去重**（用户显式意图优先）。 |
| **虚拟桌面残留** | `VirtualDesktops\Desktops` 子键含已删除桌面的 GUID，逐个写入会污染。 | 优先解析 `VirtualDesktopIDs`（REG_BINARY，每 16 字节一个 GUID，`new Guid(span)` 与 Python `uuid.UUID(bytes_le=...)` 等价）；该值缺失时才回退枚举子键。 |
| **锁屏无黑窗口** | 原脚本用 `subprocess powershell.exe`，即使 `CREATE_NO_WINDOW` 仍有执行策略/健壮性风险，且违反"不依赖外部进程"。 | 使用 .NET 8 目标 TFM `net8.0-windows10.0.19041.0` 自带的 WinRT 投影，直接 `await LockScreen.SetImageFileAsync(await StorageFile.GetFileFromPathAsync(path))`。`set-lockscreen.ps1` 仅保留为参考，运行时**不调用**。 |
| **API 密钥安全** | 原型里示例密钥明文可见，配置文件泄漏即泄露。 | `ProtectedData.Protect(..., DataProtectionScope.CurrentUser)` 输出 `enc:` 前缀 Base64 存 `config.json`；密钥注册进 `SecretRegistry`，日志管线统一脱敏。 |
| **Mica 在 WPF 上生效** | 单纯设 DWM 属性不生效，需窗口背景透明 + `WindowChrome.GlassFrameThickness=-1`。 | `DwmBackdropService` 用 `DwmSetWindowAttribute(hwnd, 38 /*DWMWA_SYSTEMBACKDROP_TYPE*/, 2 /*DWMSBT_MAINWINDOW=Mica*/)`；Win11 22621+ 生效，Win10 自动回退纯色。标题栏另设属性 20（`DWMWA_USE_IMMERSIVE_DARK_MODE`）。 |
| **单实例激活** | 仅 `Mutex` 只能退出，无法把已有窗口带到前台。 | 首个实例启动后广播 `WM_SHOWME = RegisterWindowMessage("WM_SHOWME_WIN_WALLPAPER_TOOL")` 到 `HWND_BROADCAST`；已有窗口在 `MainWindow` 的 `WndProc`/`HwndSource.AddHook` 中捕获并 `Show() + SetForegroundWindow()`。 |

### 1.2 框架与库选型

| 领域 | 选型 | 理由 |
| --- | --- | --- |
| UI 框架 | **WPF（.NET 8）** | 单文件 self-contained 发布简单（无需 MSIX）；Fluent 风格控件可用原生样式模板实现；DWM Mica 有成熟 P/Invoke 路径。WinUI 3 打包/部署过重，WinForms 自定义控件与动画能力不足。 |
| 架构模式 | **MVVM + 分层（View / ViewModel / Service / Interop / Model）+ 依赖注入** | UI 与 Win32/WinRT 逻辑解耦；服务可独立测试；`CommunityToolkit.Mvvm` 源生成器减少样板代码。 |
| 后台任务 | `Microsoft.Extensions.Hosting` 的 `BackgroundService` + `Microsoft.Extensions.DependencyInjection` | 主题轮询、定时换图作为 HostedService 运行于线程池，通过 `IDispatcherService` 回 UI 线程，避免阻塞 Dispatcher。 |
| HTTP / JSON | `HttpClient` 单例 + `System.Text.Json`（框架内置） | 无需 Newtonsoft；`IHttpClientFactory` 可选，首版单例足够。 |
| 图片处理 | WPF 内置 `System.Windows.Media.Imaging.BitmapDecoder` | 仅读取当前壁纸宽高用于顶部预览信息展示；无第三方依赖。 |
| 日志 | `Serilog` + 滚动文件 Sink | 结构化、按天滚动、易加脱敏 Enricher。 |
| Fluent 控件 | **自绘 ResourceDictionary 样式**（ToggleSwitch / Segmented / Card） | 精确还原方案 C 原型，避免第三方控件库版本 API 漂移；`WPF-UI` 作为可选替代（见 §5）。 |

### 1.3 分层与依赖方向

```
View (XAML/code-behind)
   ↓ 仅依赖
ViewModel  ──────→ Service (WallpaperEngine / ConfigService / ...)
                       ↓
                 Interop (Win32 / WinRT / Registry)
                       ↓
                    Model
```
禁止反向依赖；`Interop` 不引用 `ViewModel`；`Model` 为纯 POCO。所有跨层通知通过事件或 `IDispatcherService` 回归 UI 线程。

### 1.4 决策落地对照表

| 问题 | 团队决策 | 架构落点 |
| --- | --- | --- |
| Q1 | 日出日落与主题为独立触发源，可共存；同分钟去重；首版=固定时刻 | `ThemeMonitor` + `ScheduleMonitor` 独立触发 → `TriggerCoordinator.TryRunAsync()`；`ScheduleMonitor` 读 `scheduledTime` |
| Q3 | 主题定制关闭时跟随主题仍生效（同一来源换图） | `WallpaperEngine.ResolveSourceConfig()`：`themeCustomization=false` 时用 `singleSource`，仍返回新图 |
| Q4 | 开机自启=HKCU Run，静默后台 + 单实例，托盘不做 | `AutostartService` + `SingleInstanceService`；启动时 `MainWindow.ShowInTaskbar` 可见但窗口可隐藏（`--startup` 参数控制） |
| Q5 | DPAPI 加密 + 日志脱敏 | `ConfigService` + `SecretRegistry` + `SecretRedactionEnricher` |

---

## 2. 完整文件列表（相对项目根目录）

```
wallpaper-app/
├─ WallpaperApp.sln
├─ Directory.Build.props
├─ README.md
├─ docs/
│  ├─ PRD.md
│  ├─ ARCHITECTURE.md                ← 本文档
│  ├─ system_design.md               ← 同内容副本（角色规范产物）
│  ├─ class-diagram.mermaid
│  └─ sequence-diagram.mermaid
└─ src/WallpaperApp/
   ├─ WallpaperApp.csproj
   ├─ App.xaml
   ├─ App.xaml.cs
   ├─ AssemblyInfo.cs
   ├─ Resources/
   │  └─ app.ico
   ├─ Models/
   │  ├─ Enums.cs                    (AppTheme, ThemeMode, SourceKind, PurityLevel, WallpaperFitMode, TriggerSource)
   │  ├─ AppConfig.cs
   │  ├─ SourceConfig.cs
   │  ├─ WallpaperState.cs
   │  ├─ WallpaperCandidate.cs
   │  ├─ FetchContext.cs
   │  └─ OperationResult.cs
   ├─ Services/
   │  ├─ IAppPaths.cs
   │  ├─ AppPaths.cs
   │  ├─ ConfigService.cs
   │  ├─ WallpaperStateStore.cs
   │  ├─ WallpaperEngine.cs
   │  ├─ TriggerCoordinator.cs
   │  ├─ ImageFileService.cs
   │  ├─ ThemeMonitor.cs
   │  ├─ ScheduleMonitor.cs
   │  ├─ AppThemeService.cs
   │  ├─ LockScreenService.cs
   │  ├─ AutostartService.cs
   │  ├─ SingleInstanceService.cs
   │  ├─ IDispatcherService.cs
   │  ├─ WpfDispatcherService.cs
   │  └─ Sources/
   │  │  ├─ IWallpaperSource.cs
   │  │  ├─ WallhavenSource.cs
   │  │  ├─ BingSource.cs
   │  │  └─ WallpaperSourceFactory.cs
   ├─ Interop/
   │  ├─ NativeMethods.cs
   │  ├─ RegistryKeys.cs
   │  ├─ SystemThemeReader.cs
   │  ├─ VirtualDesktopRegistry.cs
   │  ├─ WallpaperInterop.cs
   │  ├─ WinRtLockScreen.cs
   │  └─ DwmBackdropService.cs
   ├─ Diagnostics/
   │  ├─ ISecretRegistry.cs
   │  ├─ SecretRegistry.cs
   │  ├─ SecretRedactionEnricher.cs
   │  └─ AppLogger.cs
   ├─ ViewModels/
   │  ├─ ViewModelBase.cs
   │  ├─ MainViewModel.cs
   │  ├─ GeneralViewModel.cs
   │  ├─ SettingsViewModel.cs
   │  └─ SourceConfigViewModel.cs
   ├─ Views/
   │  ├─ MainWindow.xaml
   │  ├─ MainWindow.xaml.cs
   │  └─ Controls/
   │     ├─ HeroPreview.xaml
   │     ├─ HeroPreview.xaml.cs
   │     ├─ SegmentedTabs.xaml
   │     ├─ SegmentedTabs.xaml.cs
   │     ├─ SourceConfigCard.xaml
   │     ├─ SourceConfigCard.xaml.cs
   │     ├─ GeneralPage.xaml
   │     ├─ GeneralPage.xaml.cs
   │     ├─ SettingsPage.xaml
   │     └─ SettingsPage.xaml.cs
   ├─ Themes/
   │  ├─ FluentTokens.xaml
   │  ├─ Controls.xaml
   │  └─ Converters.xaml
   └─ Converters/
      ├─ InverseBoolToVisibilityConverter.cs
      ├─ EnumItemsSourceConverter.cs
      └─ BoolToOpacityConverter.cs
```

---

## 3. 核心类设计

### 3.1 类图

```mermaid
classDiagram
    direction LR

    %% ============ 模型层 ============
    class AppConfig {
        +int SchemaVersion
        +bool ThemeCustomization
        +SourceConfig LightSource
        +SourceConfig DarkSource
        +SourceConfig SingleSource
        +WallpaperFitMode FitMode
        +bool Autostart
        +bool FollowTheme
        +ThemeMode AppThemeMode
        +bool SunriseMode
        +bool ScheduledSwitch
        +string ScheduledTime
        +bool SyncLockScreen
        +int ThemePollSeconds
        +int RetryCount
        +int RetryDelaySeconds
    }
    class SourceConfig {
        +SourceKind Kind
        +string ApiKey
        +List~string~ Purity
        +List~string~ TagIds
        +string AtLeast
        +string Ratios
    }
    class WallpaperState {
        +AppTheme Theme
        +SourceKind SourceKind
        +string TagId
        +string Url
        +string SavedPath
        +int Width
        +int Height
        +WallpaperFitMode FitMode
        +DateTimeOffset ChangedAt
    }
    class WallpaperCandidate {
        +string LocalPath
        +string SourceUrl
        +string WallpaperId
        +string Tag
        +int Width
        +int Height
    }
    class FetchContext {
        +string ExcludeUrl
        +string ExcludeTag
        +int Attempt
    }
    class OperationResult {
        +bool Success
        +string ErrorCode
        +string Message
        +static Ok() OperationResult
        +static Fail(string code, string msg) OperationResult
    }
    class Enums {
        <<enumeration>>
        AppTheme
        ThemeMode
        SourceKind
        PurityLevel
        WallpaperFitMode
        TriggerSource
    }

    AppConfig *-- SourceConfig : 三套来源
    WallpaperCandidate o-- FetchContext : 由...产生

    %% ============ 数据源 ============
    class IWallpaperSource {
        <<interface>>
        +SourceKind Kind
        +Task~WallpaperCandidate~ FetchAsync(SourceConfig cfg, FetchContext ctx, CancellationToken ct)
    }
    class WallhavenSource {
        -HttpClient _http
        -ILogger _log
        +Task~WallpaperCandidate~ FetchAsync(SourceConfig cfg, FetchContext ctx, CancellationToken ct)
        -string BuildQuery(SourceConfig cfg, FetchContext ctx)
        -string PickTag(SourceConfig cfg, string excludeTag)
        -string MapPurity(List~string~ levels)
    }
    class BingSource {
        -HttpClient _http
        +Task~WallpaperCandidate~ FetchAsync(SourceConfig cfg, FetchContext ctx, CancellationToken ct)
    }
    class WallpaperSourceFactory {
        +IWallpaperSource Get(SourceKind kind)
    }
    IWallpaperSource <|.. WallhavenSource
    IWallpaperSource <|.. BingSource
    WallpaperSourceFactory ..> IWallpaperSource : 创建
    WallhavenSource --> FetchContext : 排除上一张
    BingSource --> FetchContext : 排除上一张

    %% ============ 服务层 ============
    class ConfigService {
        -IAppPaths _paths
        -ISecretRegistry _secrets
        +Task~AppConfig~ LoadAsync()
        +Task SaveAsync(AppConfig cfg)
        -string Encrypt(string plain)
        -string Decrypt(string encrypted)
    }
    class WallpaperStateStore {
        +Task~WallpaperState~ LoadAsync()
        +Task SaveAsync(WallpaperState state)
    }
    class ImageFileService {
        -IAppPaths _paths
        +Task~string~ DownloadAsync(string url, CancellationToken ct)
        +Size ReadSize(string path)
        +Task KeepOnlyCurrentAsync(string keepPath)
    }
    class TriggerCoordinator {
        -DateTime _lastAutoMinute
        -CancellationTokenSource _cts
        +Task~OperationResult~ TryRunAsync(TriggerSource source, Delegate action)
        -bool IsAutoDuplicate(TriggerSource source)
    }
    class WallpaperEngine {
        -ConfigService _config
        -WallpaperStateStore _state
        -WallpaperSourceFactory _sources
        -ImageFileService _images
        -WallpaperInterop _interop
        -LockScreenService _lockScreen
        -TriggerCoordinator _coord
        +event WallpaperChanged
        +event WallpaperChangeFailed
        +Task~OperationResult~ ChangeAsync(TriggerSource source, bool force)
        -SourceConfig ResolveSourceConfig(AppConfig cfg, AppTheme theme)
        -Task~OperationResult~ ChangeCoreAsync(TriggerSource source, CancellationToken ct)
    }
    class ThemeMonitor {
        -SystemThemeReader _reader
        -TriggerCoordinator _coord
        -WallpaperEngine _engine
        +Task StartAsync(CancellationToken ct)
        -AppTheme DetectChange()
    }
    class ScheduleMonitor {
        -ConfigService _config
        -TriggerCoordinator _coord
        -WallpaperEngine _engine
        +Task StartAsync(CancellationToken ct)
        -TimeOnly GetTargetTime()
    }
    class AppThemeService {
        +void Apply(ThemeMode mode, AppTheme systemTheme)
    }
    class LockScreenService {
        -WinRtLockScreen _winrt
        -ConfigService _config
        +Task~OperationResult~ SyncAsync(string imagePath)
    }
    class AutostartService {
        +bool IsEnabled()
        +void SetEnabled(bool enabled, string exePath)
    }
    class SingleInstanceService {
        +bool TryAcquire()
        +void NotifyExistingInstance()
    }
    class IDispatcherService {
        <<interface>>
        +Task InvokeAsync(Action action)
    }
    class WpfDispatcherService {
        +Task InvokeAsync(Action action)
    }
    IDispatcherService <|.. WpfDispatcherService
    WallpaperEngine --> ConfigService : 读取配置
    WallpaperEngine --> WallpaperStateStore : 读写状态
    WallpaperEngine --> WallpaperSourceFactory : 选源
    WallpaperEngine --> ImageFileService : 下载/清理
    WallpaperEngine --> WallpaperInterop : 设桌面
    WallpaperEngine --> LockScreenService : 同步锁屏
    WallpaperEngine --> TriggerCoordinator : 去重
    WallpaperEngine ..> OperationResult : 返回
    ThemeMonitor --> TriggerCoordinator : 提交触发
    ScheduleMonitor --> TriggerCoordinator : 提交触发
    ThemeMonitor --> SystemThemeReader : 读主题
    ConfigService --> ISecretRegistry : 登记密钥
    LockScreenService --> WinRtLockScreen : WinRT 调用

    %% ============ 互操作层 ============
    class SystemThemeReader {
        +AppTheme Read()
        +bool IsLightTheme()
    }
    class VirtualDesktopRegistry {
        +List~string~ ListActiveGuids()
        +int WriteWallpaper(string path)
    }
    class WallpaperInterop {
        +bool SetWallpaper(string path)
        +void ApplyFitMode(WallpaperFitMode mode)
        -List~string~ GetVirtualDesktops()
    }
    class WinRtLockScreen {
        +Task SetImageFileAsync(string path)
    }
    class DwmBackdropService {
        +void ApplyMica(IntPtr hwnd, bool darkMode)
    }
    class NativeMethods {
        <<static>>
        +SystemParametersInfoW(uint uiAction, uint uiParam, string pvParam, uint fWinIni) bool
        +DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size) int
        +RegisterWindowMessage(string name) uint
        +SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result) IntPtr
        +SetForegroundWindow(IntPtr hwnd) bool
    }
    WallpaperInterop --> VirtualDesktopRegistry : 全桌面同步
    WallpaperInterop --> NativeMethods : P-Invoke
    WinRtLockScreen --> NativeMethods : 无外部进程
    DwmBackdropService --> NativeMethods : P-Invoke
    SystemThemeReader --> RegistryKeys : 读取

    %% ============ UI 层 ============
    class ViewModelBase {
        <<abstract>>
        +event PropertyChanged
    }
    class MainViewModel {
        +string Title
        +WallpaperState CurrentWallpaper
        +IAsyncRelayCommand ChangeWallpaperCommand
        +void OnWallpaperChanged(WallpaperState state)
        +void OnChangeFailed(string msg)
    }
    class GeneralViewModel {
        +bool ThemeCustomization
        +SourceConfigViewModel Light
        +SourceConfigViewModel Dark
        +SourceConfigViewModel Single
        +WallpaperFitMode FitMode
        +void Save()
    }
    class SettingsViewModel {
        +bool Autostart
        +bool FollowTheme
        +ThemeMode AppThemeMode
        +bool SunriseMode
        +bool ScheduledSwitch
        +TimeOnly ScheduledTime
        +bool SyncLockScreen
        +void Save()
    }
    class SourceConfigViewModel {
        +SourceKind Kind
        +string ApiKey
        +bool PuritySafe
        +bool PuritySketchy
        +bool PurityNsfw
        +ObservableCollection~string~ TagIds
        +string NewTag
        +string AtLeast
        +void AddTag()
        +void RemoveTag(string tag)
        +SourceConfig ToModel()
    }
    class MainWindow {
        +void ShowAndActivate()
        -IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    }
    ViewModelBase <|-- MainViewModel
    ViewModelBase <|-- GeneralViewModel
    ViewModelBase <|-- SettingsViewModel
    ViewModelBase <|-- SourceConfigViewModel
    MainViewModel *-- GeneralViewModel
    MainViewModel *-- SettingsViewModel
    GeneralViewModel *-- SourceConfigViewModel : 三份
    MainWindow --> MainViewModel : DataContext
    MainViewModel --> IDispatcherService : 回 UI 线程
    GeneralViewModel --> ConfigService : 保存
    SettingsViewModel --> ConfigService : 保存
    SettingsViewModel --> AppThemeService : 外观
    SettingsViewModel --> AutostartService : 自启
```

> 同内容单独文件：`docs/class-diagram.mermaid`

### 3.2 关键接口签名（C# 草案）

```csharp
// Services/Sources/IWallpaperSource.cs
public interface IWallpaperSource
{
    SourceKind Kind { get; }
    Task<WallpaperCandidate> FetchAsync(
        SourceConfig config, FetchContext context, CancellationToken ct);
}

// Services/WallpaperEngine.cs
public sealed class WallpaperEngine
{
    public event Action<WallpaperState>? WallpaperChanged;
    public event Action<string>? WallpaperChangeFailed;
    public Task<OperationResult> ChangeAsync(TriggerSource source, bool force = false);
}

// Services/TriggerCoordinator.cs — 自动触发按自然分钟去重，Manual  bypass
public Task<OperationResult> TryRunAsync(
    TriggerSource source, Func<CancellationToken, Task<OperationResult>> action);

// Interop/WallpaperInterop.cs
public bool SetWallpaper(string path);                       // 写注册表 + SPI
public void ApplyFitMode(WallpaperFitMode mode);             // 5 种适应效果

// Interop/WinRtLockScreen.cs — 无进程调用
public async Task SetImageFileAsync(string path)
{
    var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
    await Windows.System.UserProfile.LockScreen.SetImageFileAsync(file);
}
```

### 3.3 Wallhaven 查询构造规则（关键细节）

| 配置 | 查询参数 | 说明 |
| --- | --- | --- |
| 级别勾选 | `purity` = 3 位掩码 `[SFW][Sketchy][NSFW]` | 全不选 → `100`（仅 SFW，PRD P0-03）；全选 → `111`；沿用脚本 `001` 表示仅 NSFW |
| Tag | `q=id:{tag}`，`tag` 从 `TagIds` 随机取且 `!= ExcludeTag`；仅剩 1 个时不排除 | 实现 G2 |
| 尺寸 | `atleast={AtLeast}`，如 `2560x1440` | 下拉项 1920×1080 / 1920×1680 / 2560×1440 / 2560×1600 / 3840×2160 |
| 横图 | `ratios=16x9,16x10,3x2,4x3,5x4,21x9` | 沿用脚本 |
| 排序/分类 | `sorting=random&categories=111` | 随机取，命中 `ExcludeUrl` 时跳到下一张 |
| 下载校验 | 超时 30s（元数据）/ 60s（图片）；字节数 `< 50KB` 判失败 | 沿用脚本 |
| 重试 | 外层 3 次，间隔 `RetryDelaySeconds`（默认 4s），每次重新随机 Tag | PRD P0-13 |

### 3.4 壁纸适应效果映射表

| 界面项 | `WallpaperStyle` | `TileWallpaper` |
| --- | --- | --- |
| 填充 Fill | `10` | `0` |
| 适应 Fit | `6` | `0` |
| 居中 Center | `0` | `0` |
| 拉伸 Stretch | `2` | `0` |
| 平铺 Tile | `0` | `1` |

写入后立即调用 `SystemParametersInfoW(SPI_SETDESKWALLPAPER, 0, currentPath, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE)`（0x0014 / 0x01 / 0x02）。

---

## 4. 关键流程时序图

### 4.1 换一张（含主题触发、锁屏、清理）

```mermaid
sequenceDiagram
    autonumber
    actor U as 用户
    participant VM as MainViewModel
    participant E as WallpaperEngine
    participant TC as TriggerCoordinator
    participant C as ConfigService
    participant SF as WallpaperSourceFactory
    participant WS as WallhavenSource
    participant IM as ImageFileService
    participant WI as WallpaperInterop
    participant VD as VirtualDesktopRegistry
    participant LS as LockScreenService
    participant ST as WallpaperStateStore

    U->>VM: 点击「换一张」
    VM->>E: ChangeAsync(Manual, force:true)
    E->>TC: TryRunAsync(Manual, action)
    TC->>TC: Manual 绕过同分钟去重，取消在途自动换图
    TC->>E: 执行 ChangeCoreAsync(ct)

    E->>C: LoadAsync() → AppConfig
    C->>C: DPAPI 解密 apiKey（enc: 前缀）
    E->>E: ResolveSourceConfig(): 依据 AppTheme 与 ThemeCustomization 选源
    E->>SF: Get(config.Kind)
    SF-->>E: IWallpaperSource

    loop 最多 RetryCount 次
        E->>WS: FetchAsync(config, FetchContext{excludeUrl, excludeTag}, ct)
        WS->>WS: PickTag() 排除上一张 + purity 掩码 + atleast
        WS->>WS: GET search API（30s）
        WS->>WS: GET path 图片（60s），校验 ≥50KB
        WS-->>E: WallpaperCandidate(localPath, tag, url, size)
    end

    E->>WI: ApplyFitMode(config.FitMode) + SetWallpaper(path)
    WI->>VD: WriteWallpaper(path) → 每个活跃虚拟桌面
    WI->>WI: SPI_SETDESKWALLPAPER 刷新
    WI-->>E: true

    opt config.SyncLockScreen
        E->>LS: SyncAsync(path)
        LS->>LS: WinRT StorageFile + LockScreen.SetImageFileAsync（无进程）
        LS-->>E: OperationResult
    end

    E->>IM: KeepOnlyCurrentAsync(path) 删除其它 jpg/png/webp
    E->>ST: SaveAsync(WallpaperState)
    E-->>TC: OperationResult.Ok
    TC-->>E: OperationResult.Ok
    E-->>VM: event WallpaperChanged(state)
    VM->>VM: IDispatcherService.InvokeAsync 更新大图/信息
    VM-->>U: 界面刷新（失败则 InfoBar 提示且保留原壁纸）
```

### 4.2 主题切换自动换图（与定时触发共存去重）

```mermaid
sequenceDiagram
    autonumber
    participant TM as ThemeMonitor
    participant SR as SystemThemeReader
    participant SM as ScheduleMonitor
    participant TC as TriggerCoordinator
    participant E as WallpaperEngine
    participant C as ConfigService
    participant VM as MainViewModel

    loop 每 ThemePollSeconds（默认 15s）
        TM->>SR: Read() → (SystemUsesLightTheme, AppsUseLightTheme)
        SR-->>TM: AppTheme（Light/Dark）
        alt 主题变化 且 config.FollowTheme
            TM->>TC: TryRunAsync(Theme, action)
        end
    end

    loop 每分钟检查
        SM->>C: LoadAsync().ScheduledTime
        alt 当前 HH:mm == ScheduledTime 且 SunriseMode && ScheduledSwitch
            SM->>TC: TryRunAsync(Schedule, action)
        end
    end

    TC->>TC: 同一自然分钟仅放行一次自动触发；后到者丢弃
    TC->>E: ChangeCoreAsync(ct)
    E-->>VM: WallpaperChanged(state)（主题定制关时仍换图，来源不变）
```

### 4.3 锁屏同步（独立调用路径，无黑窗口）

```mermaid
sequenceDiagram
    autonumber
    participant E as WallpaperEngine
    participant LS as LockScreenService
    participant C as ConfigService
    participant WR as WinRtLockScreen
    participant SF as Windows.Storage.StorageFile
    participant LK as Windows.System.UserProfile.LockScreen

    E->>C: LoadAsync().SyncLockScreen
    alt 关闭
        C-->>E: false → 跳过
    else 开启
        E->>LS: SyncAsync(imagePath)
        LS->>WR: SetImageFileAsync(imagePath)
        WR->>SF: GetFileFromPathAsync(path) → IStorageFile
        SF-->>WR: file
        WR->>LK: SetImageFileAsync(file) （await，进程内 WinRT 投影）
        LK-->>WR: IAsyncAction 完成
        WR-->>LS: Task 完成
        LS-->>E: OperationResult.Ok / Fail(记录日志，不影响桌面换图)
    end
    Note over WR,LK: 全程不启动 powershell.exe / python.exe，OutputType=WinExe 无控制台窗口
```

### 4.4 配置保存 / 恢复（DPAPI + 脱敏）

```mermaid
sequenceDiagram
    autonumber
    actor U as 用户
    participant SV as SettingsViewModel / GeneralViewModel
    participant C as ConfigService
    participant SR as SecretRegistry
    participant DP as ProtectedData(DPAPI)
    participant FS as config.json
    participant LG as Serilog + RedactionEnricher

    rect rgb(235,245,255)
    Note over U,FS: 保存
    U->>SV: 修改开关/密钥/Tag/时间 → 点击保存（或属性变更自动保存）
    SV->>SV: SourceConfigViewModel.ToModel()
    SV->>C: SaveAsync(AppConfig)
    C->>DP: Protect(UTF8(apiKey), entropy, CurrentUser)
    DP-->>C: ciphertext
    C->>SR: Register(apiKey) 供日志脱敏
    C->>FS: 写入 apiKey = "enc:" + Base64(ciphertext)
    C->>LG: Log.Information("配置已保存 {ThemeCustomization} ...") 不含密钥
    end

    rect rgb(240,255,240)
    Note over U,LG: 恢复（下次启动）
    U->>C: LoadAsync()
    C->>FS: 读取 config.json（schemaVersion 校验）
    FS-->>C: JSON（apiKey 为 enc:...）
    C->>DP: Unprotect(Base64(ciphertext), entropy, CurrentUser)
    DP-->>C: plaintext apiKey
    C->>SR: Register(apiKey)
    C-->>SV: AppConfig → 绑定各 ViewModel
    LG->>LG: RedactionEnricher 将已登记密钥替换为 ***REDACTED***
    end
```

> 完整可渲染文件：`docs/sequence-diagram.mermaid`（含以上四段流程）

---

## 5. 待明确事项与假设

| # | 事项 | 当前假设（不阻塞开工） | 影响面 |
| --- | --- | --- | --- |
| A2 | 开机自启是否显示主窗口 | 假设静默后台启动（`App` 收到 `--startup` 不 Show；托盘不做，用户可从开始菜单再打开）。若改为开机即见界面，只需改 `App.xaml.cs` 一行 | `App.xaml.cs` |
| A3 | Bing 来源优先级 | PRD 标 P1，但团队决策要求架构具备；首版实现 `BingSource` 并接入来源下拉，功能可用，UI 保持方案 C | `BingSource.cs` |
| A4 | 主题定制关时手动「换一张」是否换图 | 假设换（从唯一来源随机取），与 Q3 一致 | `ResolveSourceConfig()` |
| A5 | Fluent 控件是否引入第三方库 | 假设自绘样式（无 `WPF-UI` 依赖）。若评审希望更快出效果，可换 `WPF-UI@^3`，但需锁定版本并复测 Mica | `Themes/*`、`Views/*` |
| A6 | 单文件 self-contained 体积 | `SelfContained + PublishSingleFile` 约 80–150MB；若用户介意可改 framework-dependent + 仅 `PublishSingleFile`，需装 .NET 8 运行时 | `WallpaperApp.csproj` |
| A7 | `%LOCALAPPDATA%` 路径 | 固定为 `%LOCALAPPDATA%\win_wallpaper_tool\`，含 `wallpapers/`、`logs/`；不写入安装目录 | `AppPaths.cs` |
| A8 | WinRT 锁屏失败兜底 | 假设只记录日志并跳过锁屏，桌面壁纸仍成功；不再回退 PowerShell（违反"无外部进程"） | `LockScreenService.cs` |

---

# Part B — 任务分解

## 6. 依赖包列表（NuGet）

```xml
<!-- WallpaperApp.csproj -->
<PackageReference Include="CommunityToolkit.Mvvm" Version="8.2.2" />
<PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="8.0.1" />
<PackageReference Include="Microsoft.Extensions.Hosting" Version="8.0.1" />
<PackageReference Include="Serilog" Version="4.0.2" />
<PackageReference Include="Serilog.Extensions.Logging" Version="8.0.0" />
<PackageReference Include="Serilog.Sinks.File" Version="6.0.0" />
<PackageReference Include="System.Security.Cryptography.ProtectedData" Version="8.0.0" />
```

框架内置（无需包）：`System.Text.Json`、`System.Net.Http`、`Microsoft.Win32.Registry`、`System.WindowsRuntimeSystemExtensions`（WinRT `AsTask`/`await` 支持，由 `net8.0-windows10.0.19041.0` TFM 提供 WinRT 投影）。

---

## 7. 任务列表（按依赖顺序，11 项）

> 依据 team-lead 要求按 8–15 项粒度拆分，每项均可独立编译验证。

### T01 — 项目基础设施与启动骨架
- **优先级**：P0 ｜ **依赖**：无
- **文件**：`WallpaperApp.sln`、`Directory.Build.props`、`src/WallpaperApp/WallpaperApp.csproj`、`src/WallpaperApp/App.xaml`、`src/WallpaperApp/App.xaml.cs`（骨架）、`src/WallpaperApp/AssemblyInfo.cs`、`src/WallpaperApp/Resources/app.ico`
- **要点**：TFM `net8.0-windows10.0.19041.0`、`UseWPF=true`、`OutputType=WinExe(self-contained/publishsinglefile/IncludeNativeLibrariesForSelfExtract)`；构建 DI/Host 骨架与全局异常处理；确认 `dotnet build` 通过。

### T02 — 模型层与配置持久化（DPAPI）
- **优先级**：P0 ｜ **依赖**：T01
- **文件**：`Models/*.cs`（Enums、AppConfig、SourceConfig、WallpaperState、WallpaperCandidate、FetchContext、OperationResult）、`Services/IAppPaths.cs`、`Services/AppPaths.cs`、`Services/ConfigService.cs`、`Services/WallpaperStateStore.cs`、`Diagnostics/ISecretRegistry.cs`、`Diagnostics/SecretRegistry.cs`
- **要点**：`config.json`/`state.json` 格式见 §8；DPAPI `enc:` 编解码；SchemaVersion 兼容；路径全部在 `%LOCALAPPDATA%\win_wallpaper_tool\`。

### T03 — 互操作层 A：Win32 / 注册表 / 主题 / 虚拟桌面
- **优先级**：P0 ｜ **依赖**：T01
- **文件**：`Interop/NativeMethods.cs`、`Interop/RegistryKeys.cs`、`Interop/SystemThemeReader.cs`、`Interop/VirtualDesktopRegistry.cs`、`Interop/WallpaperInterop.cs`
- **要点**：`SPI_SETDESKWALLPAPER` + `SPIF_*`；5 种适应效果映射表（§3.4）；`VirtualDesktopIDs` 16 字节切分 + 子键兜底；主题双值读取。

### T04 — 互操作层 B：WinRT 锁屏 / Mica / 单实例 / 自启
- **优先级**：P0 ｜ **依赖**：T01、T02
- **文件**：`Interop/WinRtLockScreen.cs`、`Interop/DwmBackdropService.cs`、`Services/LockScreenService.cs`、`Services/SingleInstanceService.cs`、`Services/AutostartService.cs`
- **要点**：锁屏纯 WinRT 无进程（G6）；Mica 属性 38/值 2 + 属性 20 + `GlassFrameThickness=-1`；命名 Mutex + `WM_SHOWME` 广播；HKCU Run 增删。

### T05 — 图源客户端：Wallhaven / Bing / 工厂 / 图片服务
- **优先级**：P0 ｜ **依赖**：T01、T02
- **文件**：`Services/Sources/IWallpaperSource.cs`、`Services/Sources/WallhavenSource.cs`、`Services/Sources/BingSource.cs`、`Services/Sources/WallpaperSourceFactory.cs`、`Services/ImageFileService.cs`
- **要点**：多 Tag 随机排除上一张（G2）；purity 掩码/atleast/横图 ratios；50KB 下限；下载超时；`KeepOnlyCurrentAsync`（G3）；分辨率用 WPF `BitmapDecoder` 读取。

### T07 — 壁纸引擎（编排、重试、去重、事件）
- **优先级**：P0 ｜ **依赖**：T02、T03、T05
- **文件**：`Services/WallpaperEngine.cs`、`Services/TriggerCoordinator.cs`、`Diagnostics/AppLogger.cs`、`Diagnostics/SecretRedactionEnricher.cs`
- **要点**：完整编排 §4.1；3 次重试；同分钟去重且 Manual 绕过；失败保留原壁纸并触发 `WallpaperChangeFailed`；日志脱敏（G7）。

### T08 — 触发器与外观服务
- **优先级**：P0 ｜ **依赖**：T02、T07
- **文件**：`Services/ThemeMonitor.cs`、`Services/ScheduleMonitor.cs`、`Services/AppThemeService.cs`、`Services/IDispatcherService.cs`、`Services/WpfDispatcherService.cs`
- **要点**：主题 15s 轮询 + `UserPreferenceChanged` 加速；固定时刻定时；两者独立可共存（G1/Q1）；`AppThemeService` 只改软件外观（Q3 相关）。

### T09 — UI 资源与通用控件（Fluent 样式）
- **优先级**：P0 ｜ **依赖**：T01
- **文件**：`Themes/FluentTokens.xaml`、`Themes/Controls.xaml`、`Themes/Converters.xaml`、`Converters/InverseBoolToVisibilityConverter.cs`、`Converters/EnumItemsSourceConverter.cs`、`Converters/BoolToOpacityConverter.cs`、`Views/Controls/SegmentedTabs.xaml(.cs)`
- **要点**：还原原型配色/圆角/药丸开关/分段标签/深浅色资源字典；Mica 背景透明窗口样式（与 T04 联动）。

### T10 — UI 常规页 + 主窗口 + 换一张交互
- **优先级**：P0 ｜ **依赖**：T02、T07、T09
- **文件**：`ViewModels/ViewModelBase.cs`、`ViewModels/MainViewModel.cs`、`ViewModels/GeneralViewModel.cs`、`ViewModels/SourceConfigViewModel.cs`、`Views/MainWindow.xaml(.cs)`、`Views/Controls/HeroPreview.xaml(.cs)`、`Views/Controls/SourceConfigCard.xaml(.cs)`、`Views/Controls/GeneralPage.xaml(.cs)`
- **要点**：顶部大图 + 信息 + 换一张；主题定制单/双来源切换；来源选 Bing 隐藏 Wallhaven 字段；级别全选/半选/默认 SFW；Tag 增删。

### T11 — UI 设置页 + 外观/自启/锁屏/定时联动
- **优先级**：P0 ｜ **依赖**：T08、T10
- **文件**：`ViewModels/SettingsViewModel.cs`、`Views/Controls/SettingsPage.xaml(.cs)`
- **要点**：开机自启、跟随主题、主题模式、日出日落 + 定时 + 时间、同步锁屏；保存走 `ConfigService`；主题模式即时调用 `AppThemeService`；自启即时调用 `AutostartService`。

### T12 — 集成联调、发布配置与验收
- **优先级**：P0 ｜ **依赖**：T04、T08、T11
- **文件**：`src/WallpaperApp/App.xaml.cs`（完整）、`src/WallpaperApp/WallpaperApp.csproj`（发布属性）、`README.md`、`docs/ARCHITECTURE.md`（如需微调）
- **要点**：Host 启动 HostedService、单实例判定、`--startup` 静默；Mica 应用；全量验收 G1–G9（主题跟随、多 Tag 排除、只留一张、全虚拟桌面、5 种适应、锁屏无黑窗口、DPAPI、单实例、双击即用）；产出 `dotnet publish` 单文件 exe。

---

## 8. 共享知识（跨文件约定）

### 8.1 命名与代码约定
- 接口 `I` 前缀；异步方法 `Async` 后缀；事件用 `XxxChanged` / `XxxRequested`；私有字段 `_camelCase`；常量/属性 `PascalCase`。
- 枚举单数 `PascalCase`：`AppTheme { Light, Dark }`、`ThemeMode { FollowSystem, Light, Dark }`、`SourceKind { Wallhaven, Bing }`、`WallpaperFitMode { Fill, Fit, Center, Stretch, Tile }`、`TriggerSource { Manual, Theme, Schedule }`。
- ViewModel 用 `CommunityToolkit.Mvvm` 的 `[ObservableProperty]` / `[RelayCommand]` 源生成器，不手写 `INotifyPropertyChanged`。
- XAML 控件 `x:Name` 用 `PascalCase`；样式键 `XxxStyle`，颜色画刷键 `App.AccentBrush` 形式。

### 8.2 配置文件格式
`%LOCALAPPDATA%\win_wallpaper_tool\config.json`（UTF-8，缩进 2）：
```json
{
  "schemaVersion": 1,
  "themeCustomization": true,
  "lightSource":  { "kind": "Wallhaven", "apiKey": "enc:BASE64...", "purity": ["Safe","Sketchy"], "tagIds": ["145114","23803"], "atLeast": "2560x1440", "ratios": "16x9,16x10,3x2,4x3,5x4,21x9" },
  "darkSource":   { "kind": "Wallhaven", "apiKey": "enc:BASE64...", "purity": [], "tagIds": ["125013","91038"], "atLeast": "2560x1440", "ratios": "16x9,16x10,3x2,4x3,5x4,21x9" },
  "singleSource": { "kind": "Wallhaven", "apiKey": "enc:BASE64...", "purity": ["Safe"], "tagIds": ["145114"], "atLeast": "1920x1080", "ratios": "16x9,16x10,3x2,4x3,5x4,21x9" },
  "fitMode": "Fill",
  "autostart": false,
  "followTheme": true,
  "appThemeMode": "FollowSystem",
  "sunriseMode": false,
  "scheduledSwitch": false,
  "scheduledTime": "06:30",
  "syncLockScreen": true,
  "themePollSeconds": 15,
  "retryCount": 3,
  "retryDelaySeconds": 4
}
```
- `purity: []` 表示「未勾选」→ 查询时按仅 SFW（`100`）处理。
- `apiKey` 永远是 `enc:` 前缀；明文仅存在于内存，且已注册到 `SecretRegistry`。

`state.json`：
```json
{
  "theme": "Light", "sourceKind": "Wallhaven", "tagId": "145114",
  "url": "https://wallhaven.cc/...", "savedPath": "...\\wallpapers\\wp-...jpg",
  "width": 2560, "height": 1440, "fitMode": "Fill",
  "changedAt": "2026-10-31T10:41:39+08:00"
}
```
- 所有时间用 ISO 8601 带时区偏移（`DateTimeOffset`）。

### 8.3 注册表位置
| 用途 | 键 | 值 |
| --- | --- | --- |
| 主题检测 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` | `SystemUsesLightTheme`, `AppsUseLightTheme` (DWORD) |
| 桌面壁纸 | `HKCU\Control Panel\Desktop` | `WallPaper` (SZ), `WallpaperStyle`, `TileWallpaper` (SZ) |
| 背景类型 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers` | `BackgroundType = 0` (DWORD) |
| 虚拟桌面 | `HKCU\...\Explorer\VirtualDesktops` | `VirtualDesktopIDs` (BINARY) |
| 每桌壁纸 | `HKCU\...\Explorer\VirtualDesktops\Desktops\{GUID}` | `Wallpaper` (SZ) |
| 开机自启 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | `WinWallpaperTool` = `"C:\...\WallpaperApp.exe"` |

### 8.4 错误处理策略
- 预期失败（网络、无结果、图片过小、密钥无效）**不抛异常跨服务边界**，统一返回 `OperationResult`；仅编程错误才抛。
- 换图失败：重试 3 次 → 保留原壁纸与 `state.json` 不变 → 触发 `WallpaperChangeFailed(sanitizedMessage)` → UI InfoBar 提示。**任何清理/锁屏子步骤失败都不能回滚已成功的桌面换图**。
- 单实例第二次启动：`TryAcquire()==false` → `NotifyExistingInstance()` → 立即 `Environment.Exit(0)`，不写日志以外的任何文件。
- 日志：`Serilog` 滚动文件 `logs/app-yyyyMMdd.log`，保留 7 天；模板 `[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}`；`SecretRedactionEnricher` 对消息模板与异常中的已登记密钥、含 `apikey=` 的 URL 替换为 `***REDACTED***`；**禁止**记录完整 API 请求 URL 与图片二进制。

### 8.5 线程模型
- UI 更新只在 Dispatcher 线程；后台 HostedService 通过 `IDispatcherService.InvokeAsync()` 回归。
- `WallpaperEngine` 单次换图用 `SemaphoreSlim(1,1)` 串行化；`TriggerCoordinator` 持有取消令牌，新触发可取消在途自动换图，但**不取消用户手动触发**。
- `HttpClient` 单例复用，`CancellationToken` 全链路透传。

### 8.6 无黑窗口保证
- `<OutputType>WinExe</OutputType>`，不创建控制台；运行时**禁止** `Process.Start("powershell.exe"/"python.exe")`；锁屏仅走 WinRT 投影。
- `set-lockscreen.ps1` 仅作为历史参考保留在仓库根目录，不参与构建与发布。

---

## 9. 任务依赖图

```mermaid
graph LR
    T01[T01 项目基础设施] --> T02[T02 模型与配置持久化]
    T01 --> T03[T03 Win32/注册表/主题/虚拟桌面]
    T01 --> T04[T04 WinRT锁屏/Mica/单实例/自启]
    T01 --> T05[T05 图源客户端与图片服务]
    T01 --> T09[T09 Fluent样式与通用控件]
    T02 --> T04
    T02 --> T05
    T02 --> T07[T07 壁纸引擎编排]
    T03 --> T07
    T05 --> T07
    T02 --> T08[T08 触发器与外观服务]
    T07 --> T08
    T09 --> T10[T10 常规页/主窗口/换一张]
    T02 --> T10
    T07 --> T10
    T08 --> T11[T11 设置页与联动]
    T10 --> T11
    T04 --> T12[T12 集成联调与发布]
    T08 --> T12
    T11 --> T12
```

**关键路径**：T01 → T02 → T03/T05 → T07 → T08 → T11 → T12。
T03、T04、T05、T09 在 T01 完成后**可并行**开工。

---

## 附：实施验收清单（供 QA / Engineer 自测）

- [ ] 双击单文件 exe 启动，无控制台黑窗口；重复启动激活已有窗口
- [ ] 主题定制开：浅/深各配一套来源；主题切换自动取对应来源换图
- [ ] 主题定制关：主题切换仍从唯一来源换图（Q3）
- [ ] 多 Tag 随机，连续换图不会重复上一张的 Tag/URL
- [ ] 更换成功后 `wallpapers/` 只保留当前一张
- [ ] 多个虚拟桌面切换后均为同一张壁纸
- [ ] 5 种适应方式切换后立即生效（注册表值正确）
- [ ] 同步锁屏开启后锁屏图片 = 当前壁纸，全程无外部进程
- [ ] `config.json` 中密钥为 `enc:` 开头；日志中搜索不到密钥明文
- [ ] 日出日落固定时刻 + 主题切换同分钟只换一次；手动换一张不受去重影响
- [ ] 断网/错误密钥时 3 次重试后保留原壁纸并给出界面提示
