using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using Gaze.Agent;
using Gaze.App.DesignSystem;
using Gaze.App.Services;
using Gaze.App.Views;
using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Logging;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Gaze.Platform.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaze.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Justification = "WPF Application cleans up resources in OnExit")]
public partial class App : Application
{
    static App()
    {
        // Request hardware GPU rendering and 120 Hz animation cadence across all WPF transitions
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.Default;
        Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(Timeline),
            new FrameworkPropertyMetadata(120));
    }

    private SingleInstanceGuard? _singleInstance;
    private EngineHost? _engine;
    private AppController? _controller;
    private MainWindow? _mainWindow;
    private OnboardingWizardWindow? _wizardWindow;
    private CancellationTokenSource? _exitCts;
    private GazePipeServer? _visionServer;
    private GazePipeServer? _uiServer;
    private bool _isolatedRun;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? existingDotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (string.IsNullOrWhiteSpace(existingDotnet))
        {
            string localDotnet10 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dotnet10");
            if (Directory.Exists(localDotnet10))
            {
                Environment.SetEnvironmentVariable("DOTNET_ROOT", localDotnet10);
            }
        }

        string? dataDir = GetArgValue(e.Args, "--data-dir");
        string? pipeSuffix = GetArgValue(e.Args, "--pipe-suffix");
        bool openSettings = e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase));
        bool show = e.Args.Any(a => a.Equals("--show", StringComparison.OrdinalIgnoreCase));
        bool galleryMode = e.Args.Any(a => a.Equals("--gallery", StringComparison.OrdinalIgnoreCase));
        bool forceOnboarding = e.Args.Any(a => a.Equals("--onboarding", StringComparison.OrdinalIgnoreCase));
        bool skipOnboarding = e.Args.Any(a => a.Equals("--skip-onboarding", StringComparison.OrdinalIgnoreCase));
        bool smokeIpc = e.Args.Any(a => a.Equals("--smoke-ipc", StringComparison.OrdinalIgnoreCase));
        bool emergencyReveal = e.Args.Any(a => a.Equals("--emergency-reveal", StringComparison.OrdinalIgnoreCase));
        bool manualPrivacy = e.Args.Any(a => a.Equals("--manual-privacy", StringComparison.OrdinalIgnoreCase));
        bool showCameraBlocked = e.Args.Any(a => a.Equals("--show-camera-blocked", StringComparison.OrdinalIgnoreCase));
        string? exportGalleryDir = GetArgValue(e.Args, "--export-gallery");
        string? exportOnboardingDir = GetArgValue(e.Args, "--export-onboarding");
        string? exportPagesDir = GetArgValue(e.Args, "--export-pages");

        _isolatedRun = smokeIpc || !string.IsNullOrWhiteSpace(pipeSuffix)
            || galleryMode || showCameraBlocked || !string.IsNullOrWhiteSpace(exportOnboardingDir)
            || !string.IsNullOrWhiteSpace(exportPagesDir);

        // 1. Single instance guard (§1, §3.1)
        if (!_isolatedRun)
        {
            _singleInstance = new SingleInstanceGuard();
            if (!_singleInstance.IsOwner)
            {
                string cmd = emergencyReveal ? "EmergencyReveal"
                    : manualPrivacy ? "ToggleManualPrivacy"
                    : openSettings ? "ShowSettings" : "Show";
                try
                {
                    await GazePipeClient.RequestOnceAsync(
                        PipeNames.GetUiPipeName(pipeSuffix),
                        new UiCommandMessage { Command = cmd },
                        timeoutMs: 1500);
                }
                catch { /* Running instance may be starting up */ }
                Dispatcher.Invoke(() => Shutdown(0));
                return;
            }
        }

        // 2. Design system gallery mode
        if (galleryMode)
        {
            var gTheme = e.Args.Any(a => a.Equals("--light", StringComparison.OrdinalIgnoreCase))
                ? AppTheme.Light : AppTheme.Dark;
            ThemeManager.ApplyTheme(this, gTheme);

            var gWin = new DesignGalleryWindow();
            MainWindow = gWin;
            ThemeManager.ApplyTitleBarTheme(gWin, ThemeManager.CurrentIsDark);
            gWin.Closed += (_, _) => Dispatcher.Invoke(() => Shutdown(0));
            gWin.Show();

            if (!string.IsNullOrWhiteSpace(exportGalleryDir))
            {
                await gWin.Dispatcher.InvokeAsync(async () =>
                {
                    ThemeManager.ApplyTheme(this, AppTheme.Dark);
                    await Task.Delay(60);
                    gWin.ExportSnapshot(Path.Combine(exportGalleryDir, "gallery-dark-100.png"), 96);
                    gWin.ExportSnapshot(Path.Combine(exportGalleryDir, "gallery-dark-150.png"), 144);
                    ThemeManager.ApplyTheme(this, AppTheme.Light);
                    await Task.Delay(60);
                    gWin.ExportSnapshot(Path.Combine(exportGalleryDir, "gallery-light-200.png"), 192);
                    Shutdown(0);
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
            return;
        }

        if (showCameraBlocked)
        {
            ThemeManager.ApplyTheme(this, AppTheme.Dark);
            var blockedWin = new CameraAccessBlockedWindow();
            MainWindow = blockedWin;
            ThemeManager.ApplyTitleBarTheme(blockedWin, ThemeManager.CurrentIsDark);
            blockedWin.Closed += (_, _) => Dispatcher.Invoke(() => Shutdown(0));
            blockedWin.Show();
            return;
        }

        // 3. Smoke IPC mode (§3.6)
        if (smokeIpc)
        {
            await RunSmokeIpcAsync(pipeSuffix, dataDir);
            Dispatcher.Invoke(() => Shutdown(0));
            return;
        }

        // 4. Camera permission check on every launch (§3a)
        if (!_isolatedRun && !skipOnboarding && !CameraAccessBlockedWindow.IsCameraAccessAllowed())
        {
            var blockedWin = new CameraAccessBlockedWindow();
            bool? allowed = blockedWin.ShowDialog();
            if (allowed != true)
            {
                Dispatcher.Invoke(() => Shutdown(0));
                return;
            }
        }

        // 5. Initialize background EngineHost in-process if not already running on pipe
        _exitCts = new CancellationTokenSource();
        bool engineAlreadyRunning = false;
        try
        {
            using var probe = new System.IO.Pipes.NamedPipeClientStream(".", PipeNames.GetUiPipeName(pipeSuffix), System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
            await probe.ConnectAsync(100, _exitCts.Token);
            engineAlreadyRunning = probe.IsConnected;
        }
        catch { }

        if (!engineAlreadyRunning)
        {
            await StartEngineHostAsync(pipeSuffix, dataDir, _exitCts.Token);
        }

        // 6. Connect AppController to local UI pipe
        _controller = new AppController(dataDir, pipeSuffix);
        ThemeManager.ApplyTheme(this, _controller.Settings.System.Theme);
        _controller.StartPipeLoop();

        // 7. Headless export options
        if (!string.IsNullOrWhiteSpace(exportOnboardingDir))
        {
            await ExportOnboardingAsync(exportOnboardingDir);
            return;
        }

        if (!string.IsNullOrWhiteSpace(exportPagesDir))
        {
            await ExportPagesAsync(exportPagesDir);
            return;
        }

        // 8. Handle first-run flow (§3)
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool shouldShowOnboarding = !skipOnboarding &&
            (forceOnboarding || (!openSettings && !_controller.Settings.System.OnboardingCompleted));

        if (shouldShowOnboarding)
        {
            ShowOnboardingWizard(forceOnboarding ? 0 : (int?)null);
            return;
        }

        if (openSettings || show || _isolatedRun)
        {
            ShowMainWindow(openSettings);
        }
    }

    public void ShowMainWindow(bool openSettings = false)
    {
        Dispatcher.Invoke(() =>
        {
            if (_mainWindow != null)
            {
                if (openSettings)
                    _mainWindow.NavigateTo("Settings");
                _mainWindow.WindowState = WindowState.Normal;
                _mainWindow.Activate();
                return;
            }

            if (_controller == null) return;
            _mainWindow = new MainWindow(_controller, openSettings);
            MainWindow = _mainWindow;
            ThemeManager.ApplyTitleBarTheme(_mainWindow, ThemeManager.CurrentIsDark);
            _mainWindow.Closed += (_, _) =>
            {
                _mainWindow = null;
                if (_isolatedRun)
                {
                    Dispatcher.Invoke(() => Shutdown(0));
                }
            };
            _mainWindow.Show();
        });
    }

    public void ShowOnboardingWizard(int? startStep = null)
    {
        Dispatcher.Invoke(() =>
        {
            if (_wizardWindow != null)
            {
                _wizardWindow.WindowState = WindowState.Normal;
                _wizardWindow.Activate();
                return;
            }

            if (_controller == null) return;
            _wizardWindow = new OnboardingWizardWindow(_controller, startStep);
            MainWindow = _wizardWindow;
            ThemeManager.ApplyTitleBarTheme(_wizardWindow, ThemeManager.CurrentIsDark);
            _wizardWindow.Closed += (_, _) =>
            {
                bool completed = _wizardWindow?.CompletedNormally ?? false;
                _wizardWindow = null;
                if (completed)
                {
                    ShowMainWindow(openSettings: false);
                }
                else if (_isolatedRun)
                {
                    Dispatcher.Invoke(() => Shutdown(0));
                }
            };
            _wizardWindow.Show();
        });
    }

    private async Task StartEngineHostAsync(string? pipeSuffix, string? dataDir, CancellationToken ct)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(sp => new SettingsStore(
            sp.GetRequiredService<ILogger<SettingsStore>>(),
            dataDir));
        services.AddLogging(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddProvider(new RollingFileLoggerProvider(prefix: "gaze-app", logDirectory: dataDir != null ? Path.Combine(dataDir, "logs") : null));
        });

        var sp = services.BuildServiceProvider();
        var clock = sp.GetRequiredService<IClock>();
        var settingsStore = sp.GetRequiredService<SettingsStore>();
        var loadResult = settingsStore.LoadSettingsWithStatus();

        string visionPipeName = PipeNames.GetVisionPipeName(pipeSuffix);
        string uiPipeName = PipeNames.GetUiPipeName(pipeSuffix);
        string visionExe = VisionSupervisor.ResolveVisionExe(AppContext.BaseDirectory);

        var supervisor = new VisionSupervisor(
            visionExe,
            visionPipeName,
            clock,
            sp.GetRequiredService<ILogger<VisionSupervisor>>(),
            dataDir);

        _visionServer = new GazePipeServer(
            visionPipeName,
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("Gaze.App.VisionPipe"),
            onMessage: async msg =>
            {
                if (msg is HeartbeatMessage)
                    supervisor.RecordHeartbeat();
                if (_engine != null)
                    await _engine.HandleVisionMessageAsync(msg).ConfigureAwait(false);
            });

        _uiServer = new GazePipeServer(
            uiPipeName,
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("Gaze.App.UiPipe"),
            onMessage: msg => _engine != null ? _engine.HandleUiMessageAsync(msg) : Task.CompletedTask);

        _visionServer.Start();
        _uiServer.Start();

        _engine = new EngineHost(
            clock,
            settingsStore,
            loadResult,
            supervisor,
            _visionServer,
            _uiServer,
            sp.GetRequiredService<ILoggerFactory>(),
            appExePath: "",
            setProtectedFlag: _ => { },
            onShutdownRequested: () => Dispatcher.Invoke(() => Shutdown(0)),
            excludeFromCapture: true);

        _engine.OnShowUiRequested = openSettings => ShowMainWindow(openSettings);
        _engine.OnReopenWizardRequested = () => ShowOnboardingWizard();

        _engine.Start(ct);
    }

    private static async Task RunSmokeIpcAsync(string? pipeSuffix, string? dataDir)
    {
        var helloReceived = new TaskCompletionSource<HelloMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var heartbeatReceived = new TaskCompletionSource<HeartbeatMessage>(TaskCreationOptions.RunContinuationsAsynchronously);

        string suffix = string.IsNullOrWhiteSpace(pipeSuffix) ? $"smoke_{Environment.ProcessId}" : pipeSuffix;
        string visionPipeName = PipeNames.GetVisionPipeName(suffix);
        string visionExe = VisionSupervisor.ResolveVisionExe(AppContext.BaseDirectory);

        var supervisor = new VisionSupervisor(
            visionExe,
            visionPipeName,
            new SystemClock(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<VisionSupervisor>.Instance,
            dataDir);

        await using var visionServer = new GazePipeServer(
            visionPipeName,
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            onMessage: msg =>
            {
                if (msg is HelloMessage h) helloReceived.TrySetResult(h);
                if (msg is HeartbeatMessage hb) heartbeatReceived.TrySetResult(hb);
                return Task.CompletedTask;
            });

        visionServer.Start();
        supervisor.StartWorker();

        using var timeoutCts = new CancellationTokenSource(8000);
        var hello = await helloReceived.Task.WaitAsync(timeoutCts.Token);
        var hb = await heartbeatReceived.Task.WaitAsync(timeoutCts.Token);
        await visionServer.TrySendAsync(new ShutdownMessage(), timeoutCts.Token);
        await supervisor.StopWorkerAsync();
        Console.WriteLine($"SMOKE_IPC_OK pid={hello.Pid} hbSeq={hb.Seq}");
    }

    private async Task ExportOnboardingAsync(string exportOnboardingDir)
    {
        if (_controller == null) return;
        var wizExp = new OnboardingWizardWindow(_controller, startStep: 0);
        MainWindow = wizExp;
        ThemeManager.ApplyTitleBarTheme(wizExp, ThemeManager.CurrentIsDark);
        wizExp.Show();
        await wizExp.Dispatcher.InvokeAsync(async () =>
        {
            ThemeManager.ApplyTheme(this, AppTheme.Dark);
            await Task.Delay(60);
            wizExp.JumpToStepForExport(0);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-welcome-dark-100.png"), 96);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-welcome-dark.png"), 144);
            wizExp.JumpToStepForExport(2);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-camera-dark.png"), 144);
            wizExp.JumpToStepForExport(4);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-calibrate-dark.png"), 144);
            wizExp.JumpToStepForExport(5);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-safety-dark.png"), 144);
            wizExp.JumpToStepForExport(7);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-finish-dark.png"), 144);

            ThemeManager.ApplyTheme(this, AppTheme.Light);
            await Task.Delay(60);
            wizExp.JumpToStepForExport(0);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-welcome-light-100.png"), 96);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-welcome-light.png"), 144);
            wizExp.JumpToStepForExport(4);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-calibrate-light-100.png"), 96);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-calibrate-light.png"), 144);
            wizExp.JumpToStepForExport(7);
            wizExp.ExportSnapshot(Path.Combine(exportOnboardingDir, "onboard-finish-light.png"), 144);
            Shutdown(0);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private async Task ExportPagesAsync(string exportPagesDir)
    {
        if (_controller == null) return;
        var main = new MainWindow(_controller, startInSettings: false);
        MainWindow = main;
        ThemeManager.ApplyTitleBarTheme(main, ThemeManager.CurrentIsDark);
        main.Show();

        await main.Dispatcher.InvokeAsync(async () =>
        {
            ThemeManager.ApplyTheme(this, AppTheme.Dark);
            await Task.Delay(60);
            main.NavigateTo("Home");
            main.ExportPageSnapshot(Path.Combine(exportPagesDir, "ui-home-dark.png"), 144);
            main.NavigateTo("Settings", "Overlay");
            main.ExportPageSnapshot(Path.Combine(exportPagesDir, "ui-settings-overlay-dark.png"), 144);
            main.NavigateTo("Privacy");
            main.ExportPageSnapshot(Path.Combine(exportPagesDir, "ui-privacy-dark.png"), 144);
            main.NavigateTo("About");
            main.ExportPageSnapshot(Path.Combine(exportPagesDir, "ui-about-dark.png"), 144);

            ThemeManager.ApplyTheme(this, AppTheme.Light);
            await Task.Delay(60);
            main.NavigateTo("Home");
            main.ExportPageSnapshot(Path.Combine(exportPagesDir, "ui-home-light.png"), 144);
            Shutdown(0);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        base.OnExit(e);
        _exitCts?.Cancel();
        try { _controller?.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
        try { _engine?.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
        try { _visionServer?.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
        try { _uiServer?.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
        _singleInstance?.Dispose();
    }

    private static string? GetArgValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }
}
