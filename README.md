# Wallpaper（win_wallpaper_tool）

跟随 Windows 深浅色主题自动换壁纸的桌面工具，Win11 Fluent Design 风格，界面方案 C（顶部壁纸大图预览 +「换一张」按钮 + 常规/设置分段标签）。

技术栈：**C# / .NET 8 + WPF**，目标框架 `net8.0-windows10.0.19041.0`，MVVM + 依赖注入，单文件自包含发布（无控制台黑窗口）。

## 项目定位

一句话概括：**Wallhaven + 深浅主题联动 + 锁屏同步 + 单文件免安装**。

跟随 Windows 深浅主题，从两套独立的 Wallhaven Tag 池自动换壁纸，可选同步锁屏，发布为自包含单文件 exe、双击即用。调研发现 GitHub 上尚无功能完全重合的同类项目，详见 [竞品调研报告](docs/github-wallpaper-research.md)。

## 功能

### 常规
- **主题定制**：开启后浅色/深色主题各自配置一套壁纸来源；关闭则共用单一来源。
- **壁纸来源**：Wallhaven（API 密钥、级别勾选、Tag ID 池、尺寸）或 Bing 每日推荐。
  - 级别：安全(SFW) / 可疑(Sketchy) / 危险(NSFW)，可多选、可全选、支持半选态；全部不勾选时按仅 SFW 处理。
  - Tag ID：默认已填入一组推荐 Tag（浅色 145114/23803、深色 125013/91038），可自由增删；每次随机选取并排除上一张。若清空全部 Tag 将导致换图失败，请至少保留一个。
  - 尺寸：1920×1080 / 1920×1680 / 2560×1440 / 2560×1600 / 3840×2160。
- **壁纸适应效果**：填充 / 适应 / 居中 / 拉伸 / 平铺。
- **换一张**：从当前来源随机切换，同步更新预览、桌面与（可选）锁屏。

### 设置
- 开机自启（HKCU Run，静默后台启动，托盘常驻）
- 跟随主题切换壁纸（15s 轮询注册表，主题变化 30s 内换图）
- 主题模式（软件外观：跟随系统 / 浅色 / 深色）
- 定时切换：固定时段 / 日出日落（NOAA 经纬度计算，可设偏移分钟）/ 按间隔
- 同步锁屏（进程内 WinRT，无外部进程、无黑窗口）

### 可靠性
- 换图失败重试 3 次（间隔可配），失败保留原壁纸并界面提示
- 只保留当前一张壁纸（自动清理历史图片）
- 所有活跃虚拟桌面同步同一张壁纸
- API 密钥 DPAPI 加密存盘 + 日志脱敏
- 单实例运行，重复启动激活已有窗口

## 目录与数据

所有运行数据位于 `%LOCALAPPDATA%\win_wallpaper_tool\`：

```
win_wallpaper_tool/
├─ config.json          # 配置（API 密钥为 enc: 前缀密文）
├─ state.json           # 当前壁纸状态
├─ wallpapers/          # 壁纸图片（恒为当前一张）
└─ logs/app-yyyyMMdd.log # 日志（保留 7 天，密钥已脱敏）
```

## 构建与发布

需要 **.NET 8 SDK**（含 Windows Desktop 工作负载）。

```powershell
# 还原并编译
dotnet restore WallpaperApp.sln
dotnet build WallpaperApp.sln -c Release

# 发布单文件自包含 exe（约 70 MB）
dotnet publish src/WallpaperApp/WallpaperApp.csproj -c Release -r win-x64 `
  --self-contained true /p:PublishSingleFile=true -o publish
```

发布产物：`publish/Wallpaper.exe`，双击即可运行，无需安装 .NET 运行时或 Python/PowerShell。

## 首次使用

1. 打开软件 →「常规」页，在「浅色主题壁纸」/「深色主题壁纸」填入 Wallhaven API 密钥。
2. 按需勾选级别、增删 Tag ID（默认已有推荐 Tag）、选择尺寸；主题定制关闭时只需配置「单一来源」。
3. 选择壁纸适应效果，点击「🔄 换一张」验证拉图。
4. 到「设置」页按需开启开机自启、跟随主题、同步锁屏、定时切换。

## 已知限制

- 主题跟随采用注册表轮询（非事件订阅），以兼容 PowerToys Light Switch 等改注册表的工具。
- 日出日落模式基于 NOAA 近似公式按经纬度计算当地日出/日落，可设置日出、日落各自的偏移分钟；极昼/极夜地区退化为 06:00 / 18:00。
- 开机自启为静默后台启动（不弹主窗口），但**常驻系统托盘**：左键单击/双击或右键菜单「打开主界面」可唤出窗口，右键「退出」结束程序，可从开始菜单再次打开。
- Mica 背景需 Windows 11 22621+；Windows 10 上自动回退为纯色背景。
- Bing 每日推荐当日仅一张，若与上一张相同会触发重试（可能最终失败并保留原图）。

## 隐私与内容声明

- **API 密钥由用户自行申请**：本项目不内置、不预置任何 API 密钥。
- 密钥使用 Windows DPAPI（`DataProtectionScope.CurrentUser`）加密后存于本机 `config.json`，密文绑定当前用户账户，换用户或换机器无法解密；日志中的密钥一律脱敏。
- **不上传任何用户数据**：配置、状态、壁纸与日志均保存在用户本机；程序仅按用户配置向 Wallhaven / Bing 请求壁纸。
- 软件支持 Wallhaven 的 NSFW 级别选项，但**默认不内置任何 NSFW 内容，也不预置任何密钥**；是否启用该级别由用户自行决定，并由用户独自承担相应责任。
- **仓库内不含任何壁纸图片或截图。**

## 开源许可

本项目采用 [MIT License](LICENSE)，可自由使用、修改与分发，详见仓库根目录 `LICENSE` 文件。
