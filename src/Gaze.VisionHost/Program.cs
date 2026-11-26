using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Logging;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Gaze.Platform.Processes;
using Gaze.Vision.Camera;
using Gaze.Vision.Geometry;
using Gaze.Vision.Inference;
using Gaze.Vision.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gaze.VisionHost;

/// <summary>
/// GAZE VisionHost worker process (§3.2, §11 SEC-10).
/// Owns webcam acquisition and ONNX inference; emits numeric observations and 500 ms heartbeats.
/// </summary>
public static class Program
{
    private static readonly Action<ILogger, int, string, Exception?> s_logStart =
        LoggerMessage.Define<int, string>(LogLevel.Information, new EventId(10, nameof(Main)),
            "VisionHost started (parentPid={ParentPid}, pipe={Pipe})");

    private static readonly Action<ILogger, string, Exception?> s_logFatal =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(11, nameof(Main)),
            "VisionHost initialization failure: {Message}");

    public static async Task<int> Main(string[] args)
    {
        // SEC-10: prevent crash memory dumps that could retain camera frames
        ProcessHardening.DisableCrashDumpsAndErrorDialogs();

        int parentPid = ParseIntArg(args, "--parent-pid", -1);
        string pipeName = ParseStringArg(args, "--pipe") ?? PipeNames.GetVisionPipeName();
        string? customDataDir = ParseStringArg(args, "--data-dir");

        var services = new ServiceCollection();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(sp => new SettingsStore(
            sp.GetRequiredService<ILogger<SettingsStore>>(),
            customDataDir));
        services.AddLogging(b =>
        {
            b.ClearProviders();
            b.SetMinimumLevel(LogLevel.Information);
            b.AddProvider(new RollingFileLoggerProvider(
                prefix: "gaze-vision",
                logDirectory: customDataDir != null ? Path.Combine(customDataDir, "logs") : null));
        });

        await using var sp = services.BuildServiceProvider();
        var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger("Gaze.VisionHost");
        var clock = sp.GetRequiredService<IClock>();
        var settingsStore = sp.GetRequiredService<SettingsStore>();

        using var shutdownCts = new CancellationTokenSource();
        if (parentPid > 0)
            _ = ProcessHardening.WatchParentExitAsync(parentPid, shutdownCts);

        s_logStart(logger, parentPid, pipeName, null);

        await using var client = new GazePipeClient(pipeName, logger);

        VerifiedModels verified;
        try
        {
            verified = ModelManifestVerifier.VerifyAndResolve(AppContext.BaseDirectory);
        }
        catch (Exception ex)
        {
            s_logFatal(logger, ex.Message, ex);
            try
            {
                await client.ConnectAsync(_ => Task.CompletedTask, timeoutMs: 2500, ct: CancellationToken.None).ConfigureAwait(false);
                await client.SendAsync(new FaultMessage
                {
                    Component = "ModelManifestVerifier",
                    ErrorClass = ex.GetType().Name,
                    Recoverable = false,
                    Detail = ex.Message,
                }, CancellationToken.None).ConfigureAwait(false);
            }
            catch { /* pipe unavailable */ }
            return 2;
        }

        var settings = settingsStore.LoadSettings();
        using var detector = new YuNetFaceDetector(verified.YuNetPath, settings.Performance.InferenceDevice);
        using var landmarker = new MediaPipeFaceLandmarker(verified.LandmarkerPath, settings.Performance.InferenceDevice);
        using var pipeline = new VisionPipeline(detector, landmarker, new SvdHeadPoseEstimator(), new EyeCueEstimator());
        using var camera = new MediaFrameCameraSource(clock, settings, loggerFactory.CreateLogger<MediaFrameCameraSource>());

        await using var worker = new VisionWorkerHost(
            camera,
            pipeline,
            client,
            settingsStore,
            clock,
            logger,
            verified.ManifestHash);

        await worker.RunAsync(shutdownCts).ConfigureAwait(false);
        return 0;
    }

    private static int ParseIntArg(string[] args, string flag, int fallback)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase) && int.TryParse(args[i + 1], out int v))
                return v;
        return fallback;
    }

    private static string? ParseStringArg(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }
}
