# GitHub 壁纸工具开源竞品调研报告

> 调研方：产品经理 许清楚（Xu）
> 调研日期：2026-12-06
> 调研问题：**"GitHub 上现在有类似我们做的这款功能的壁纸工具吗？"**
> 数据来源：GitHub 官方 Search API（仓库元数据 real-time 查询）+ 各仓库 README 原文核对 + Web 搜索交叉验证。所有 star 数与更新时间均为 2026-12-06 当日 API 返回值。

---

## 0. 结论速览（先回答问题）

**有类似的，但没有功能完全重合的。**

- 在 GitHub 上共找到 **9 个真实相关项目**（Wallhaven 自动换壁纸类 5 个、主题联动类 2 个、时间/日出日落类 1 个、安卓 Magisk 壁纸类 1 个）。
- **没有发现任何一个项目同时具备**我们这款工具的全部核心能力：**Wallhaven API 拉取 + 浅色/深色独立 tag 池联动 + 锁屏同步 + 定时/日出日落 + 单文件免安装 + DPAPI 加密 + 安卓 Magisk 配套**。
- **最接近的单个项目是 [ushineko/clockwork-orange](https://github.com/ushineko/clockwork-orange)**：它连 Wallhaven 参数（api_key、atleast=2560x1440、ratios、purity_sfw、sorting）和我们高度一致，还带锁屏同步、定时轮换、自动清理旧文件；但它是 Go 跨平台 CLI 工具、**没有深浅主题 tag 池联动**、没有 DPAPI 加密、没有安卓 Magisk 配套，且只有 2 star。
- **体量最大、功能最强的相邻竞品是 [AutoDarkMode/Windows-Auto-Night-Mode](https://github.com/AutoDarkMode/Windows-Auto-Night-Mode)（9,893 star）**：深浅主题联动 + 日出日落 + 壁纸/光标/主题色整套切换，但它**不是 Wallhaven 图源**，是本地壁纸文件切换，也没有锁屏同步和独立 tag 池。
- **我们的工具位于"功能垂直整合度高 + 自动化程度高"的空白象限**，差异化是真实的、可防御的。

---

## 1. 基准功能（对比锚点）

我们自研工具的功能基线，来自实际项目：

| 维度 | 我们的实现 |
|---|---|
| 平台/技术栈 | Windows 桌面，C#/.NET 8 + WPF，Win11 Fluent 原生风格 |
| 壁纸源 | Wallhaven API（apikey、tag 池、atleast=2560x1440、ratios 横图、purity 可选 NSFW、random 排序） |
| 主题联动 | 浅色/深色**独立 tag 池**，跟随系统主题自动换壁纸（PowerToys Light Switch 式） |
| 多桌面 | 所有虚拟桌面共用同一张壁纸 |
| 锁屏 | 每次换图同步锁屏壁纸 |
| 定时切换 | 固定时段 / 日出日落（NOAA 经纬度）/ 按间隔换图 |
| 生命周期 | 只保留当前 1 张壁纸，换图成功后删旧图 |
| 配置安全 | DPAPI 加密 API 密钥，本地 JSON 配置 |
| 分发 | 自包含单文件 exe 免安装，开机自启、托盘、单实例 |
| 附加 | 配套安卓平板 Magisk 模块（1920x1080、30 分钟轮询） |

> ⚠️ 需诚实说明的一点：**"所有虚拟桌面共用同一张壁纸"是 Windows 系统默认行为**，不构成技术差异化；相反，WinDynamicDesktop 的 README 明确写"多个虚拟桌面之间无法显示各自独立的壁纸"——这是系统限制，不是竞品缺陷。真正稀缺的是"主题联动 + 图源 + 锁屏 + 生命周期"的组合。

---

## 2. 竞品清单（全部经 GitHub API 核实）

| # | 项目（owner/repo） | 语言 | Star 量级 | 最近更新 | 一句话定位 | URL |
|---|---|---|---|---|---|---|
| 1 | AutoDarkMode/Windows-Auto-Night-Mode | C# (WPF/WinUI3) | **~9,900** ⭐ | 2026-12-05 | 工业级深浅主题自动切换器，顺带换壁纸/光标/主题色 | https://github.com/AutoDarkMode/Windows-Auto-Night-Mode |
| 2 | t1m0thyj/WinDynamicDesktop | C# | **~5,100** ⭐ | 2026-12-05 | macOS 动态桌面移植，按日出日落 24 时段换图 | https://github.com/t1m0thyj/WinDynamicDesktop |
| 3 | adrianmteo/Luna | C# | **~274** ⭐ | 2026-10-03（**已归档**） | 早期深色模式自动切换器，可换壁纸 | https://github.com/adrianmteo/Luna |
| 4 | dixieflatline76/Spice | Go + Fyne | **~45** ⭐ | 2026-11-23 | Win11 托盘壁纸管理器，直连 Wallhaven，智能裁剪 | https://github.com/dixieflatline76/Spice |
| 5 | snwjas/RandomDesktopBackground-WEBUI | Python + Vue2 | **~26** ⭐ | 2026-05-22 | B/S 架构随机壁纸工具，默认 Wallhaven 图源 | https://github.com/snwjas/RandomDesktopBackground-WEBUI |
| 6 | reiryuki/Mi-Wallpaper-Carousel-Magisk-Module | Shell | **~6** ⭐ | 2026-10-19 | 小米壁纸轮播 App 移植成 Magisk 模块，含锁屏轮播 | https://github.com/reiryuki/Mi-Wallpaper-Carousel-Magisk-Module |
| 7 | ushineko/clockwork-orange | Go + Fyne | **~2** ⭐ | 2026-11-11 | 跨平台壁纸+锁屏管理器，Wallhaven 插件参数与我们几乎一致 | https://github.com/ushineko/clockwork-orange |
| 8 | JustLikeMax/WallpaperChanger | Python + CustomTkinter | **~1** ⭐ | 2026-01-15 | Wallhaven 关键词轮换，托盘+单实例+多语言 | https://github.com/JustLikeMax/WallpaperChanger |
| 9 | Lyunvy/wallhaven-wallpaper | Python | **0** ⭐ | 2025-06-02 | 极简 Wallhaven 自动换图，定时+自动清理旧图 | https://github.com/Lyunvy/wallhaven-wallpaper |

> 注：Star 数取 GitHub Search API 当日精确值后取量级表述（如 9,893 → ~9,900）。"最近更新"为仓库 `updated_at` 字段，非 release 日期。

---

## 3. 功能对比表

**图例**：✅ 支持 ｜ 🟡 部分支持 ｜ ❌ 不支持 ｜ — 不适用

| 项目 | Wallhaven 自动换图 | 深浅主题独立 tag 池联动 | 多虚拟桌面（共用/独立） | 锁屏同步 | 定时/日出日落 | 单文件 exe 免安装 | 密钥加密 | 安卓 Magisk 模块 |
|---|---|---|---|---|---|---|---|---|
| **我们（自研）** | ✅ | ✅ 独立 tag 池 | ✅ 共用（默认） | ✅ 同步 | ✅ 三模式（含 NOAA） | ✅ | ✅ DPAPI | ✅ 配套模块 |
| AutoDarkMode/Windows-Auto-Night-Mode | ❌ | 🟡 深浅各设壁纸，无 tag 池/无 API 拉图 | 🟡 系统默认共用 | ❌ | ✅ 日出日落+光感 | ❌ 安装包 | ❌ | ❌ |
| t1m0thyj/WinDynamicDesktop | ❌ | ❌ | 🟡 明确不支持独立壁纸 | ✅ 可设锁屏 | ✅ 日出日落+时段 | ✅ Portable exe | ❌ | ❌ |
| adrianmteo/Luna（归档） | ❌ | 🟡 浅/深/指定壁纸 | — | ❌ | ✅ 定时 | ❌ | ❌ | ❌ |
| dixieflatline76/Spice | ✅ 直连 Wallhaven | ❌ | 🟡 默认共用 | ❌ | 🟡 定时/每晚刷新，无日出日落 | ❌ 签名安装包 | ❌ | ❌ |
| snwjas/RandomDesktopBackground-WEBUI | ✅ 默认图源 | ❌ | 🟡 默认共用 | ❌ 锁屏时不切换 | ✅ 定时 | ✅ EXE | ❌ | ❌ |
| reiryuki/Mi-Wallpaper-Carousel-Magisk-Module | ❌ | ❌ | — | ✅ 桌面+锁屏轮播 | 🟡 轮播，无固定间隔配置 | — | ❌ | ✅ 原生 Magisk |
| **ushineko/clockwork-orange（最接近）** | ✅ **参数几乎一致** | ❌ | 🟡 多显示器非虚拟桌面 | ✅ 锁屏/桌面双壁纸 | 🟡 按间隔，无日出日落 | ❌ | ❌ 明文 YAML api_key | ❌ |
| JustLikeMax/WallpaperChanger | ✅ 关键词轮换 | ❌ | 🟡 默认共用 | ❌ | 🟡 仅间隔 | ✅ | ❌ .ini 明文 | ❌ |
| Lyunvy/wallhaven-wallpaper | ✅ | ❌ | 🟡 默认共用 | ❌ | 🟡 仅间隔 | ✅ PyInstaller | ❌ 明文 JSON | ❌ |

### 关键观察

1. **Wallhaven 垂直类工具（#4/#5/#7/#8/#9）普遍 star 极低（0–45）**：这是个人作者长尾生态，没有形成事实标准。它们的共同点是"定时 + 关键词/标签 + 自动清理"，与我们壁纸源部分高度重叠。
2. **主题联动类工具（#1/#2）star 很高（5,100–9,900）但都不接 Wallhaven**：它们切换的是本地壁纸文件/内置主题，用户需求真实且已被验证，但"按深浅主题从网络图库实时拉不同风格图"这块是空白。
3. **锁屏同步是稀缺能力**：只有 WinDynamicDesktop、clockwork-orange、小米 Magisk 模块支持，且都不是 Wallhaven 图源。
4. **`clockwork-orange` 的配置项与我们的实现高度撞车**：它的 YAML 里明确有 `wallhaven: api_key / query(term) / sorting / top_range / category_general / purity_sfw / atleast: 2560x1440 / ratios: 16x9 / max_files`，几乎是我们 API 参数的翻版——说明这个技术路线是被独立验证过的，但也说明它的差异化不在图源，而在它没有主题联动。

---

## 4. Mermaid 定位象限图

```mermaid
quadrantChart
    title GitHub 壁纸工具定位（横轴：功能专注度 通用→垂直；纵轴：自动化程度 手动→全自动主题联动）
    x-axis 通用 --> 垂直
    y-axis 手动 --> 全自动主题联动
    quadrant-1 主题联动垂直区（我们的目标）
    quadrant-2 主题联动通用区
    quadrant-3 手动通用区
    quadrant-4 手动垂直区
    自研工具: [0.88, 0.92]
    AutoDarkMode: [0.62, 0.85]
    WinDynamicDesktop: [0.68, 0.62]
    clockwork-orange: [0.52, 0.56]
    MiWallpaperMagisk: [0.74, 0.42]
    Spice: [0.44, 0.34]
    WallpaperChanger: [0.46, 0.30]
    RandomDesktopBG: [0.36, 0.26]
    LyunvyWallhaven: [0.30, 0.20]
```

**象限解读**：
- **右上（主题联动垂直区）只有我们**：这是空白区，说明"Wallhaven 图源 + 深浅主题独立 tag 池 + 全链路自动化"在开源生态里没有被占满。
- **左上（主题联动通用区）是 AutoDarkMode**：它自动化程度极高（日出日落/光感/脚本/整套联动），但功能面宽（主题/光标/任务栏/灰度），不是壁纸垂直工具。
- **右下（手动垂直区）是 clockwork-orange、Magisk 模块**：垂直但自动化停留在"定时轮换"，没有主题语义。
- **左下（手动通用区）是其余 Python/Go 小工具**：长尾、低 star、功能单一。

---

## 5. 市场定位判断

### 5.1 我们的位置

我们处在 **"垂直深度整合 + 高自动化"** 的交叉点，这个交叉点目前是空的。

- **不是"又一个 Wallhaven 换壁纸工具"**：那一类已经有 5+ 个，且都是低 star 长尾。如果只是 Wallhaven + 定时，我们会直接掉进左下角红海，没有差异化。
- **也不是"又一个主题切换器"**：AutoDarkMode 用 9,900 star 证明这个赛道需求巨大，但它解决的是"深浅主题联动"，不是"壁纸内容源"。
- **真正的独特卖点是把两者焊接起来**：浅色 tag 池 / 深色 tag 池随系统主题切换，等价于"给主题联动装了一个无限图库"。这个组合在调研范围内没有第二家。

### 5.2 差异化清单（按防御性排序）

| 优先级 | 差异化点 | 防御性 | 说明 |
|---|---|---|---|
| 1 | **深浅独立 tag 池 + Wallhaven 实时拉图** | 高 | 竞品要么有主题联动但用本地图，要么有 Wallhaven 但没有主题语义。独家组合。 |
| 2 | **换图同步锁屏** + 只留 1 张 + 删旧图 | 中高 | 锁屏同步在 Wallhaven 类工具中几乎无人做；生命周期管理减少磁盘占用。 |
| 3 | **C#/.NET 8 + WPF + Win11 Fluent 原生** | 中 | 竞品主力是 Python（5 个）和 Go（2 个），原生体验是我们对长尾小工具的体验优势。 |
| 4 | **DPAPI 加密 API Key** | 中 | 竞品全是明文 JSON/YAML/INI 存密钥，这是可讲的安全卖点。 |
| 5 | **桌面端 + 安卓平板 Magisk 模块成套** | 中 | 跨端配套在调研中是孤例，但 Magisk 模块本身已有小米轮播先例，门槛不高。 |
| 6 | 单文件 exe 免安装、开机自启、托盘、单实例 | 低 | 属于"应该有的基线"，多数竞品也具备，不构成差异化。 |

### 5.3 风险与建议

- **风险 1：AutoDarkMode 若加入 Wallhaven/网络图源插件，会直接碾压我们的主题联动卖点。** 它已有"运行自定义脚本"扩展能力，理论上可挂外部拉图脚本。建议我们把"tag 池语义 + 图源生命周期管理"做深，而不是只做 API 调用。
- **风险 2：clockwork-orange 证明 Wallhaven 参数路线门槛很低。** 如果开源，需接受被复制；护城河在原生体验与生态配套，而非 API 参数本身。
- **机会：Wallhaven 类工具 star 低说明这个细分没有被认真做。** 一个有原生 UI、有安全设计、有主题语义的产品在这个细分里很容易成为头部。
- **建议：开源时把 README 的差异化定位直接写成"Wallhaven + 深浅主题联动 + 锁屏同步"，而不是泛泛的"壁纸工具"**，以便被搜索到、与下面红海工具拉开区分度。

---

## 6. 最终结论（可直接回应用户）

> **问：GitHub 上现在有类似我们做的这款功能的壁纸工具吗？**

**答：有类似的，但没有任何一个是功能完全重合的。**

1. **有几个？** 真实找到 9 个相关开源项目。其中 Wallhaven 自动换壁纸类 5 个、深浅主题联动类 2 个、时间/日出日落类 1 个、安卓 Magisk 壁纸类 1 个。
2. **最接近的是哪个？**
   - **功能参数最接近：[ushineko/clockwork-orange](https://github.com/ushineko/clockwork-orange)** —— 它的 Wallhaven 插件连 `atleast=2560x1440`、`ratios=16x9`、`purity_sfw`、`api_key` 都和我们一样，还支持锁屏同步和定时轮换、自动清理旧图；但只有 2 star，没有深浅主题 tag 池，配置是明文 YAML。
   - **用户体验/主题联动最接近：[AutoDarkMode/Windows-Auto-Night-Mode](https://github.com/AutoDarkMode/Windows-Auto-Night-Mode)**（9,893 star）—— 深浅主题随日出日落联动 + 壁纸切换是它的核心能力，但它切的是本地壁纸，不接 Wallhaven，也没有 tag 池和锁屏同步。
   - **时间维度最接近：[t1m0thyj/WinDynamicDesktop](https://github.com/t1m0thyj/WinDynamicDesktop)**（5,070 star）—— 日出日落/时段换图和锁屏能力成熟，但图源是内置主题包，不是 Wallhaven。
3. **我们的差异化是否成立？** 成立。把"按主题切换"和"从 Wallhaven 按 tag 池实时拉图"结合起来、并加上锁屏同步 + 生命周期管理 + DPAPI 加密 + 原生 Fluent UI + 安卓 Magisk 配套，这个组合在 GitHub 上是**独一份**。我们不在红海，而在一个被验证有需求、但供给薄弱的交叉空白区。
