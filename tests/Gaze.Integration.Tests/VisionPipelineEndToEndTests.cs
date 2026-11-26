using System.Collections.Concurrent;
using System.Numerics;
using FluentAssertions;
using Gaze.Agent;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Core.Privacy;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Preview;
using Gaze.Ipc.Transport;
using Gaze.Testing;
using Gaze.Vision.Abstractions;
using Gaze.Vision.Geometry;
using Gaze.Vision.Pipeline;
using Gaze.VisionHost;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Gaze.Integration.Tests;

public class VisionPipelineEndToEndTests
{
    [Fact]
    public async Task FullPipeline_CameraToCvToIpcToAgentToOverlay_LookAwaySecondPersonBadQualityAndPreview()
    {
        string suffix = $"int_{Environment.ProcessId}_{Guid.NewGuid():N}"[..20];
        string vPipe = PipeNames.GetVisionPipeName(suffix);
        string uPipe = PipeNames.GetUiPipeName(suffix);
        string tempDir = Path.Combine(Path.GetTempPath(), "gaze-int-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        var clock = new FakeClock();
        var store = new SettingsStore(NullLogger<SettingsStore>.Instance, tempDir);
        var settings = new GazeSettings
        {
            Monitoring = { Enabled = false },
            Sensitivity =
            {
                LookAwayDelayMs = 600,
                ReturnConfirmMs = 400,
                MinProtectMs = 200,
                UnreliableGraceMs = 500,
                Secondary = { ConfirmK = 2, ConfirmN = 3, MinScore = 0.6f, ClearMs = 700, DetectionRange = DetectionRange.Medium },
            },
            Overlay = { ActivationAnimation = false, RevealAnimation = false, CaptureTier = CaptureTier.Opaque },
        };
        store.SaveSettings(settings);
        var loadResult = store.LoadSettingsWithStatus();

        bool lookAway = false;
        bool secondPerson = false;

        var frontalLm = BuildSyntheticFaceLandmarks(yawDeg: 0f, pitchDeg: 0f);
        var awayLm = BuildSyntheticFaceLandmarks(yawDeg: 42f, pitchDeg: 0f);

        var detectorMock = new Mock<IFaceDetector>();
        detectorMock.Setup(d => d.Detect(It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((ReadOnlyMemory<byte> rgb, int _, int _) =>
            {
                // Simulate realistic YuNet behavior: completely black frame yields 0 detections
                if (rgb.Span[0] == 0 && rgb.Span[100] == 0)
                    return Array.Empty<FaceDetection>();

                var list = new List<FaceDetection>
                {
                    new(new NormalizedRect(0.38f, 0.28f, 0.22f, 0.28f), 0.94f),
                };
                if (secondPerson)
                    list.Add(new FaceDetection(new NormalizedRect(0.72f, 0.22f, 0.14f, 0.20f), 0.89f));
                return list;
            });

        var landmarkerMock = new Mock<IFaceLandmarker>();
        landmarkerMock.Setup(l => l.Estimate(It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<NormalizedRect>()))
            .Returns(() => lookAway ? awayLm : frontalLm);

        using var fakeCamera = new FakeCameraSource(width: 640, height: 480);
        using var pipeline = new VisionPipeline(detectorMock.Object, landmarkerMock.Object);
        pipeline.Scheduler.FpsLimit = 30;

        await using var supervisor = new VisionSupervisor("nonexistent.exe", vPipe, clock, NullLogger<VisionSupervisor>.Instance, tempDir);
        EngineHost? host = null;

        await using var visionServer = new GazePipeServer(
            vPipe,
            NullLogger.Instance,
            onMessage: msg => host != null ? host.HandleVisionMessageAsync(msg) : Task.CompletedTask);
        await using var uiServer = new GazePipeServer(
            uPipe,
            NullLogger.Instance,
            onMessage: msg => host != null ? host.HandleUiMessageAsync(msg) : Task.CompletedTask);

        visionServer.Start();
        uiServer.Start();

        await using var engine = new EngineHost(
            clock, store, loadResult, supervisor, visionServer, uiServer,
            NullLoggerFactory.Instance, "nonexistent-ui.exe", _ => { }, excludeFromCapture: false);
        host = engine;

        using var engineCts = new CancellationTokenSource();
        engine.Start(engineCts.Token);

        await using var pipeToVision = new GazePipeClient(vPipe, NullLogger.Instance);
        await using var worker = new VisionWorkerHost(
            fakeCamera, pipeline, pipeToVision, store, clock, NullLogger.Instance, "test-hash");
        using var workerCts = new CancellationTokenSource();
        var workerTask = worker.RunAsync(workerCts);

        var uiStatuses = new BlockingCollection<StatusMessage>();
        await using var uiClient = new GazePipeClient(uPipe, NullLogger.Instance);
        await uiClient.ConnectAsync(
            m => { if (m is StatusMessage s) uiStatuses.Add(s); return Task.CompletedTask; },
            timeoutMs: 3000);
        await uiClient.SendAsync(new SubscribeMessage());

        try
        {
            // 1. Wait for pipe connection + Hello, then enable monitoring cleanly via EngineHost
            await WaitUntilAsync(() => pipeToVision.IsConnected, 4000);
            engine.Enqueue(new EnableMonitoringCommand());
            await WaitUntilAsync(() => fakeCamera.IsStreaming, 4000);

            byte[] crispFrame = BuildTexturedFrame(640, 480, phase: 0);
            byte[] crispMotionFrame = BuildTexturedFrame(640, 480, phase: 1);
            byte[] blackFrame = new byte[640 * 480 * 3];

            // Scenario A1: User looking straight -> Initializing settles to UserPresent, Overlay hidden
            for (int i = 0; i < 4; i++)
            {
                clock.AdvanceMs(250);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(40);
            }
            await WaitUntilAsync(() => engine.CurrentState == PrivacyState.UserPresent, 4000);
            engine.Overlay!.IsCovered.Should().BeFalse();

            // Scenario A2: User turns head away (+42 deg) beyond LookAwayDelayMs -> PrivacyActive & Overlay Covered!
            lookAway = true;
            for (int i = 0; i < 10; i++)
            {
                clock.AdvanceMs(200);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(40);
            }
            await WaitUntilAsync(() => engine.CurrentState == PrivacyState.PrivacyActive, 4000);
            engine.Overlay.IsCovered.Should().BeTrue("Look-away past delay MUST synchronously engage Cover");

            // Scenario A3: User looks back toward screen -> ReturningConfirming -> UserPresent & Overlay reveals
            lookAway = false;
            for (int i = 0; i < 6; i++)
            {
                clock.AdvanceMs(180);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(40);
            }
            await WaitUntilAsync(() => engine.CurrentState == PrivacyState.UserPresent, 4000);
            engine.Overlay.IsCovered.Should().BeFalse();

            // Scenario B: Second person enters (with realistic motion delta in room) -> PrivacyActive (SecondaryPerson, Cover active!)
            secondPerson = true;
            for (int i = 0; i < 5; i++)
            {
                clock.AdvanceMs(220);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(40);
            }
            await WaitUntilAsync(() =>
                engine.CurrentState == PrivacyState.PrivacyActive &&
                engine.CurrentReasons.HasFlag(PrivacyReason.SecondaryPerson), 4000);
            engine.Overlay.IsCovered.Should().BeTrue("INV-5: Cover active whenever second person confirmed");

            // Occlusion / dark frames while secondary was confirmed MUST NEVER clear protection!
            secondPerson = false;
            for (int i = 0; i < 5; i++)
            {
                clock.AdvanceMs(300);
                fakeCamera.PushBuffer(clock.MonotonicTicks, blackFrame);
                await Task.Delay(40);
            }
            engine.CurrentState.Should().Be(PrivacyState.PrivacyActive);
            engine.CurrentReasons.HasFlag(PrivacyReason.SecondaryPerson).Should().BeTrue();
            engine.Overlay.IsCovered.Should().BeTrue();

            // Now clear crisp single-user frames past ClearMs (700ms) + ReturnConfirmMs (400ms) -> safely reveals!
            for (int i = 0; i < 10; i++)
            {
                clock.AdvanceMs(200);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(40);
            }
            await WaitUntilAsync(() => engine.CurrentState == PrivacyState.UserPresent, 4000);
            engine.Overlay.IsCovered.Should().BeFalse();

            // Scenario C: Dark blocked shutter -> PrivacyActive (DetectionUnreliable fail-safe covered!)
            for (int i = 0; i < 6; i++)
            {
                clock.AdvanceMs(480);
                fakeCamera.PushBuffer(clock.MonotonicTicks, blackFrame);
                await Task.Delay(40);
            }
            await WaitUntilAsync(() =>
                engine.CurrentState == PrivacyState.PrivacyActive &&
                engine.CurrentReasons.HasFlag(PrivacyReason.DetectionUnreliable), 4000);
            engine.Overlay.IsCovered.Should().BeTrue("INV-1: Bad/dark frame quality must trigger fail-safe Cover");

            // Recover back to crisp frontal frame -> reveals
            for (int i = 0; i < 7; i++)
            {
                clock.AdvanceMs(220);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(40);
            }
            await WaitUntilAsync(() => engine.CurrentState == PrivacyState.UserPresent, 4000);

            // Scenario D: Safe user-ACL PreviewRingBuffer round-trip
            string ringName = $"gaze_test_ring_{Environment.ProcessId}_{Guid.NewGuid():N}"[..24];
            await visionServer.TrySendAsync(new StartPreviewMessage
            {
                RingName = ringName,
                Width = 320,
                Height = 240,
                FpsCap = 10,
                Requester = "Test",
            });
            await Task.Delay(80);
            using (var reader = PreviewRingBuffer.OpenReader(ringName))
            {
                clock.AdvanceMs(200);
                fakeCamera.PushBuffer(clock.MonotonicTicks, crispFrame);
                byte[] dst = new byte[PreviewRingBuffer.MaxFrameBytes];
                reader.TryReadFrame(0, out long seq, out int pw, out int ph, dst, out int nBytes).Should().BeTrue();
                seq.Should().BeGreaterThan(0);
                pw.Should().Be(320);
                ph.Should().Be(240);
                nBytes.Should().Be(320 * 240 * 3);
            }
            await visionServer.TrySendAsync(new StopPreviewMessage());

            // Scenario E: Calibration flow through Agent <-> VisionHost -> numeric calibration.json persisted
            await visionServer.TrySendAsync(new StartCalibrationMessage { StepId = "Neutral" });
            for (int i = 0; i < 12; i++)
            {
                clock.AdvanceMs(120);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(25);
            }
            await visionServer.TrySendAsync(new StartCalibrationMessage { StepId = "Right" });
            lookAway = true;
            for (int i = 0; i < 8; i++)
            {
                clock.AdvanceMs(120);
                fakeCamera.PushBuffer(clock.MonotonicTicks, (i & 1) == 0 ? crispFrame : crispMotionFrame);
                await Task.Delay(25);
            }
            lookAway = false;
            await visionServer.TrySendAsync(new StartCalibrationMessage { StepId = "Complete" });
            await WaitUntilAsync(() => store.LoadCalibration()?.IsValid == true, 4000);
            var savedCal = store.LoadCalibration()!;
            savedCal.Envelope.YawMax.Should().BeGreaterThan(30f);

            // Release on pause/disable
            await visionServer.TrySendAsync(new ReleaseCameraMessage());
            await WaitUntilAsync(() => !fakeCamera.IsStreaming, 3000);
        }
        finally
        {
            workerCts.Cancel();
            try { await workerTask.WaitAsync(TimeSpan.FromSeconds(3)); } catch { }
            engineCts.Cancel();
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static byte[] BuildTexturedFrame(int w, int h, int phase = 0)
    {
        byte[] buf = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            byte v = (byte)((((x + phase * 4) / 8 + y / 8) & 1) == 0 ? 190 : 85);
            int idx = (y * w + x) * 3;
            buf[idx] = v;
            buf[idx + 1] = v;
            buf[idx + 2] = v;
        }
        return buf;
    }

    private static LandmarkResult BuildSyntheticFaceLandmarks(float yawDeg, float pitchDeg)
    {
        const float d2r = MathF.PI / 180f;
        float cy = MathF.Cos(yawDeg * d2r), sy = MathF.Sin(yawDeg * d2r);
        float cp = MathF.Cos(-pitchDeg * d2r), sp = MathF.Sin(-pitchDeg * d2r);

        (int Idx, Vector3 P)[] canon =
        [
            (1,   new( 0.000f,  0.000f,  0.035f)),
            (152, new( 0.000f, -0.072f, -0.010f)),
            (263, new( 0.044f,  0.030f, -0.018f)),
            (33,  new(-0.044f,  0.030f, -0.018f)),
            (287, new( 0.026f, -0.032f, -0.005f)),
            (57,  new(-0.026f, -0.032f, -0.005f)),
            (10,  new( 0.000f,  0.068f, -0.015f)),
        ];

        float[] pts = new float[478 * 3];
        foreach (var (idx, p) in canon)
        {
            float vx = cy * p.X + sy * sp * p.Y + sy * cp * p.Z;
            float vy = cp * p.Y - sp * p.Z;
            float vz = -sy * p.X + cy * sp * p.Y + cy * cp * p.Z;
            int off = idx * 3;
            pts[off + 0] = 0.5f + vx * 1.8f;
            pts[off + 1] = 0.5f - vy * 1.8f;
            pts[off + 2] = -vz * 1.8f;
        }
        return new LandmarkResult { Points = pts, Confidence = 0.99f };
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return;
            await Task.Delay(20);
        }
        throw new TimeoutException($"Condition not satisfied within {timeoutMs} ms.");
    }
}
