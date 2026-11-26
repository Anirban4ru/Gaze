using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Logging;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Gaze.Platform.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gaze.Agent;

/// <summary>
/// GAZE Agent entry point and composition root (§3.1, §3.2, §12, §13.5).
/// </summary>
public static class Program
{
    private static readonly Action<ILogger, string, Exception?> s_logFatal =
        LoggerMessage.Define<string>(LogLevel.Critical, new EventId(1, nameof(Main)),
            "Unhandled fatal exception in Agent: {Message}");

    private static readonly Action<ILogger, int, string, Exception?> s_logVisionHello =
        LoggerMessage.Define<int, string>(LogLevel.Information, new EventId(2, nameof(Main)),
            "VisionHost Hello received (pid={Pid}, manifest={Hash})");

    public static async Task<int> Main(string[] args)
    {
        bool smokeIpc = args.Contains("--smoke-ipc", StringComparer.OrdinalIgnoreCase);
        bool show = args.Contains("--show", StringComparer.OrdinalIgnoreCase);
        bool settingsArg = args.Contains("--settings", StringComparer.OrdinalIgnoreCase);
        bool emergencyReveal = args.Contains("--emergency-reveal", StringComparer.OrdinalIgnoreCase);
        bool manualPrivacy = args.Contains("--manual-privacy", StringComparer.OrdinalIgnoreCase);
        bool noCaptureExclude = args.Contains("--test-no-capture-exclude", StringComparer.OrdinalIgnoreCase);
        string? customSuffix = ParseArgValue(args, "--pipe-suffix");
        string? customDataDir = ParseArgValue(args, "--data-dir");
        bool isolatedRun = smokeIpc || !string.IsNullOrWhiteSpace(customSuffix);

        // Single instance guard (skip mutex collision in isolated smoke/integration tests)
        using var singleInstance = isolatedRun ? null : new SingleInstanceGuard();
        if (singleInstance is { IsOwner: false })
        {
            string cmd = emergencyReveal ? "EmergencyReveal" : settingsArg ? "ShowSettings" : "Show";
            try
            {
                await GazePipeClient.RequestOnceAsync(
                    PipeNames.GetUiPipeName(),
                    new UiCommandMessage { Command = cmd },
                    timeoutMs: 1500).ConfigureAwait(false);
            }
            catch { /* Running instance may be starting up */ }
            return 0;
        }

        var services = new ServiceCollection();
        ConfigureServices(services, smokeIpc, customDataDir);
        await using var sp = services.BuildServiceProvider();

        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Gaze.Agent");
        var settingsStore = sp.GetRequiredService<SettingsStore>();
        var loadResult = settingsStore.LoadSettingsWithStatus();
        var clock = sp.GetRequiredService<IClock>();

        // Last-gasp fail-safe hook (§13.5)
        bool isProtected = false;
        AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
        {
            if (ev.ExceptionObject is Exception ex)
                s_logFatal(logger, ex.Message, null);
            if (isProtected && loadResult.Settings.FailSafe.OnAgentFatalWhileProtected == FailSafeAction.LockWorkstation)
                WorkstationLock.TryLockWorkstation();
        };

        string suffix = smokeIpc ? $"smoke_{Environment.ProcessId}" : (customSuffix ?? "");
        string visionPipeName = PipeNames.GetVisionPipeName(string.IsNullOrEmpty(suffix) ? null : suffix);
        string uiPipeName = PipeNames.GetUiPipeName(string.IsNullOrEmpty(suffix) ? null : suffix);

        var helloReceived = new TaskCompletionSource<HelloMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var heartbeatReceived = new TaskCompletionSource<HeartbeatMessage>(TaskCreationOptions.RunContinuationsAsynchronously);

        string exeDir = AppContext.BaseDirectory;
        string visionExe = ResolveSiblingExe(exeDir, "Gaze.VisionHost", "GAZE.VisionHost.exe");
        string appExe = ResolveSiblingExe(exeDir, "Gaze.App", "GAZE.App.exe");
        await using var supervisor = new VisionSupervisor(visionExe, visionPipeName, clock,
            sp.GetRequiredService<ILogger<VisionSupervisor>>(),
            customDataDir);

        EngineHost? host = null;

        await using var visionServer = new GazePipeServer(
            visionPipeName,
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("Gaze.Agent.VisionPipe"),
            onMessage: async msg =>
            {
                switch (msg)
                {
                    case HelloMessage hello:
                        s_logVisionHello(logger, hello.Pid, hello.ModelManifestHash ?? "none", null);
                        helloReceived.TrySetResult(hello);
                        break;
                    case HeartbeatMessage hb:
                        supervisor.RecordHeartbeat();
                        heartbeatReceived.TrySetResult(hb);
                        break;
                }
                if (host != null)
                    await host.HandleVisionMessageAsync(msg).ConfigureAwait(false);
            });

        await using var uiServer = new GazePipeServer(
            uiPipeName,
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("Gaze.Agent.UiPipe"),
            onMessage: msg => host != null ? host.HandleUiMessageAsync(msg) : Task.CompletedTask);

        visionServer.Start();
        uiServer.Start();

        if (smokeIpc)
        {
            // M1 smoke mode: spawn VisionHost under Job Object, verify Hello + Heartbeat, then cleanly shut down
            supervisor.StartWorker();
            using var timeoutCts = new CancellationTokenSource(8000);
            var hello = await helloReceived.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            var hb = await heartbeatReceived.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            await visionServer.TrySendAsync(new ShutdownMessage(), timeoutCts.Token).ConfigureAwait(false);
            await supervisor.StopWorkerAsync().ConfigureAwait(false);
            Console.WriteLine($"SMOKE_IPC_OK pid={hello.Pid} hbSeq={hb.Seq}");
            return 0;
        }

        // Full Agent host: STA Windows shell thread + single-threaded state machine + overlay (§3.2, §3.3, §12)
        using var exitCts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; exitCts.Cancel(); };

        await using var engine = new EngineHost(
            clock,
            settingsStore,
            loadResult,
            supervisor,
            visionServer,
            uiServer,
            sp.GetRequiredService<ILoggerFactory>(),
            appExe,
            protectedNow => isProtected = protectedNow,
            onShutdownRequested: () => exitCts.Cancel(),
            excludeFromCapture: !noCaptureExclude);

        host = engine;
        engine.Start(exitCts.Token);

        if (manualPrivacy)
            engine.Enqueue(new Gaze.Core.Privacy.ManualPrivacyOnCommand());
        if (emergencyReveal)
            engine.Enqueue(new Gaze.Core.Privacy.EmergencyRevealCommand());
        if (show || settingsArg)
            engine.LaunchUi(settingsArg);

        try { await Task.Delay(Timeout.Infinite, exitCts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }

        isProtected = false;
        await engine.DisposeAsync().ConfigureAwait(false);
        await visionServer.TrySendAsync(new ShutdownMessage()).ConfigureAwait(false);
        return 0;
    }

    private static string ResolveSiblingExe(string baseDir, string projectFolder, string exeName)
    {
        string direct = Path.Combine(baseDir, exeName);
        if (File.Exists(direct)) return direct;

        // Dev build fallback: walk up from Gaze.Agent/bin/{Config}/{TFM}/ to src/{projectFolder}/bin/{Config}/{TFM}/
        var dir = new DirectoryInfo(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string tfm = dir.Name;
        string cfg = dir.Parent?.Name ?? "Debug";
        string? srcRoot = dir.Parent?.Parent?.Parent?.Parent?.FullName;
        if (srcRoot != null)
        {
            string sibling = Path.Combine(srcRoot, projectFolder, "bin", cfg, tfm, exeName);
            if (File.Exists(sibling)) return sibling;
        }
        return direct;
    }

    private static string? ParseArgValue(string[] args, string key)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static void ConfigureServices(IServiceCollection services, bool consoleToo, string? customDataDir)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(sp => new SettingsStore(
            sp.GetRequiredService<ILogger<SettingsStore>>(),
            customDataDir));
        services.AddLogging(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddProvider(new RollingFileLoggerProvider(prefix: "gaze-agent", logDirectory: customDataDir != null ? Path.Combine(customDataDir, "logs") : null));
            if (consoleToo)
                b.AddConsole();
        });
    }
}
