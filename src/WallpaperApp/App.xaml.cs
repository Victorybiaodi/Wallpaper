using System.Windows;
using System.Windows.Interop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using WallpaperApp.Diagnostics;
using WallpaperApp.Interop;
using WallpaperApp.Services;
using WallpaperApp.Services.Sources;
using WallpaperApp.ViewModels;
using WallpaperApp.Views;

namespace WallpaperApp;

/// <summary>
/// 应用入口：初始化日志/路径 → 单实例判定 → 构建 DI 容器与 Host →
/// 启动后台 HostedService（主题/定时监视）→ 创建托盘 → 按 --startup 决定窗口显隐。
/// </summary>
public partial class App : Application
{
    private IHost? _host;
    private ServiceProvider? _services;
    private TrayService? _tray;
    private MainWindow? _mainWindow;
    private bool _startupSilent;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _startupSilent = e.Args.Any(a => string.Equals(a, "--startup", StringComparison.OrdinalIgnoreCase));

        // 1) 路径与日志（最早）
        var paths = new AppPaths();
        var secrets = new SecretRegistry();
        var log = AppLogger.Initialize(paths, secrets);
        log.Information("Wallpaper 启动，参数: {Args}", string.Join(" ", e.Args));

        // 2) 单实例判定
        var singleInstance = new SingleInstanceService();
        if (!singleInstance.TryAcquire())
        {
            log.Information("已有实例在运行，激活其窗口后退出");
            singleInstance.NotifyExistingInstance();
            Shutdown(0);
            return;
        }

        try
        {
            // 3) DI 容器
            var services = new ServiceCollection();
            ConfigureServices(services, paths, secrets, log, singleInstance);
            _services = services.BuildServiceProvider();

            // 程序集改名后迁移旧的自启路径，避免开机自启失效
            _services.GetRequiredService<AutostartService>()
                .MigrateLegacyExecutable(Environment.ProcessPath ?? string.Empty);

            // 4) Host（后台监视服务）
            _host = Host.CreateDefaultBuilder()
                .ConfigureServices((_, hostServices) =>
                {
                    // 必须以 IHostedService 注册，Host 才会调用其 StartAsync
                    hostServices.AddSingleton<IHostedService>(_services.GetRequiredService<ThemeMonitor>());
                    hostServices.AddSingleton<IHostedService>(_services.GetRequiredService<ScheduleMonitor>());
                })
                .ConfigureLogging(builder =>
                {
                    builder.ClearProviders();
                    builder.AddSerilog(log);
                })
                .Build();
            _host.Start();

            // 5) 主窗口
            _mainWindow = _services.GetRequiredService<MainWindow>();
            MainWindow = _mainWindow;

            // Bug2 关键修复：即使是 --startup 静默实例也必须创建 native handle。
            // WPF 窗口只有 Show()/EnsureHandle() 之后才会触发 SourceInitialized 并挂上
            // WndProc hook；原实现静默实例从不 Show，永远收不到第二实例广播的 WM_SHOWME，
            // 导致重启后双击 exe 毫无反应。EnsureHandle 只创建句柄、不显示窗口。
            new WindowInteropHelper(_mainWindow).EnsureHandle();

            if (!_startupSilent)
            {
                _mainWindow.Show();
            }

            // 6) 托盘图标：静默启动时同样创建，作为后台运行的可感知入口。
            _tray = new TrayService(
                openMainWindow: () => _mainWindow.ShowAndActivate(),
                exitApplication: ExitApplication);
            log.Information("托盘图标已创建，静默启动={Silent}", _startupSilent);
        }
        catch (Exception ex)
        {
            log.Fatal(ex, "启动失败: {Message}", ex.Message);
            MessageBox.Show($"应用启动失败：{ex.Message}", "Wallpaper", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>托盘「退出」：允许窗口真正关闭后显式结束应用。</summary>
    private void ExitApplication()
    {
        if (_mainWindow is not null)
        {
            _mainWindow.IsExitRequested = true;
        }
        Shutdown(0);
    }

    private static void ConfigureServices(
        IServiceCollection services,
        IAppPaths paths,
        ISecretRegistry secrets,
        Serilog.ILogger log,
        SingleInstanceService singleInstance)
    {
        // 基础设施
        services.AddSingleton(paths);
        services.AddSingleton(secrets);
        services.AddSingleton(log);
        services.AddSingleton<IDispatcherService, WpfDispatcherService>();
        services.AddSingleton(singleInstance);

        // 互操作
        services.AddSingleton<SystemThemeReader>();
        services.AddSingleton<VirtualDesktopRegistry>();
        services.AddSingleton<WallpaperInterop>();
        services.AddSingleton<WinRtLockScreen>();
        services.AddSingleton<DwmBackdropService>();
        services.AddSingleton<AutostartService>();
        services.AddSingleton<AppThemeService>();

        // 配置与状态
        services.AddSingleton<ConfigService>();
        services.AddSingleton<WallpaperStateStore>();

        // 图源（HttpClient 单例复用）
        services.AddSingleton<HttpClient>();
        services.AddSingleton<WallhavenSource>();
        services.AddSingleton<BingSource>();
        services.AddSingleton<WallpaperSourceFactory>();
        services.AddSingleton<ImageFileService>();

        // 引擎与触发
        services.AddSingleton<TriggerCoordinator>();
        services.AddSingleton<LockScreenService>();
        services.AddSingleton<WallpaperEngine>();
        services.AddSingleton<ThemeMonitor>();
        services.AddSingleton<ScheduleMonitor>();

        // ViewModel 与窗口
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<GeneralViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainWindow>();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        try
        {
            // 托盘必须最先移除，避免进程退出后图标残留
            _tray?.Dispose();
            _tray = null;

            if (_host is not null)
            {
                await _host.StopAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
                _host.Dispose();
            }
            (_services as IDisposable)?.Dispose();
        }
        finally
        {
            AppLogger.Close();
            base.OnExit(e);
        }
    }
}
