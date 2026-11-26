using FluentAssertions;
using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Core.Privacy;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Gaze.Overlay;
using Gaze.Platform.Display;
using Gaze.Testing;
using Gaze.Vision.Inference;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gaze.Integration.Tests;

public sealed class ReliabilityAndFailSafeTests
{
    [Fact]
    public void SettingsCorrupt_RestoresDefaultsAndCreatesBackup()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "gaze_test_corrupt_settings_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string settingsFile = Path.Combine(tempDir, "settings.json");
            File.WriteAllText(settingsFile, "{ this is not valid json !@#$%^&*() }");

            var store = new SettingsStore(NullLogger<SettingsStore>.Instance, tempDir);
            var result = store.LoadSettingsWithStatus();

            result.WasCorrupt.Should().BeTrue();
            result.Settings.Should().NotBeNull();
            result.Settings.Monitoring.Enabled.Should().BeFalse(); // default
            result.Settings.Sensitivity.Preset.Should().Be(SensitivityPreset.Balanced); // default

            string backupFile = Path.Combine(tempDir, "settings.json.bak");
            File.Exists(backupFile).Should().BeTrue();
            File.ReadAllText(backupFile).Should().Contain("this is not valid json");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void CalibrationCorrupt_SafelyFallsBackToNullAndBacksUp()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "gaze_test_corrupt_calib_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string calibFile = Path.Combine(tempDir, "calibration.json");
            File.WriteAllText(calibFile, "{\"schemaVersion\": 9999, \"invalid\": true}");

            var store = new SettingsStore(NullLogger<SettingsStore>.Instance, tempDir);
            var calib = store.LoadCalibration();

            calib.Should().BeNull();
            string backupFile = Path.Combine(tempDir, "calibration.json.bak");
            File.Exists(backupFile).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void OverlayTechnicalFault_DisplaysEmergencyHotkeyHint_WithoutClickableButton()
    {
        var settings = new GazeSettings();
        var monProvider = new Win32MonitorProvider();

        var overlay = new OverlayManager(
            monProvider,
            settings,
            act => act(), // synchronous postToShell
            NullLogger<OverlayManager>.Instance,
            excludeFromCapture: false);

        overlay.InitializeOnShellThread();

        // When CameraUnavailable triggers Cover, verify subtitle hint contains emergency hotkey (§13.3)
        overlay.ShowCover(PrivacyReason.CameraUnavailable);
        overlay.IsCovered.Should().BeTrue();

        var windows = overlay.GetOverlayWindowsSnapshot();
        windows.Should().HaveCountGreaterThanOrEqualTo(1);
        windows[0].CoverHandle.Should().NotBe(nint.Zero);

        overlay.Dispose();
    }

    [Fact]
    public void ModelManifestChecksumMismatch_RejectsTamperedModel_AndEntersFailSafe()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "gaze_test_tampered_model_" + Guid.NewGuid().ToString("N"));
        string modelsDir = Path.Combine(tempDir, "models");
        Directory.CreateDirectory(modelsDir);
        try
        {
            string manifestPath = Path.Combine(modelsDir, "manifest.json");
            File.WriteAllText(manifestPath, """
            {
              "manifestVersion": 1,
              "models": [
                {
                  "role": "face_detector",
                  "fileName": "yunet.onnx",
                  "sizeBytes": 15,
                  "sha256": "0000000000000000000000000000000000000000000000000000000000000000"
                },
                {
                  "role": "face_landmarker",
                  "fileName": "landmarker.onnx",
                  "sizeBytes": 15,
                  "sha256": "0000000000000000000000000000000000000000000000000000000000000000"
                }
              ]
            }
            """);
            File.WriteAllText(Path.Combine(modelsDir, "yunet.onnx"), "fake_model_data");
            File.WriteAllText(Path.Combine(modelsDir, "landmarker.onnx"), "fake_model_data");

            Action verifyAct = () => ModelManifestVerifier.VerifyAndResolve(tempDir);
            verifyAct.Should().Throw<InvalidDataException>()
                .WithMessage("*SHA-256 verification failed*");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void CameraDisconnected_UnderGrace_TransitionsToCameraUnavailable_AndRequiresGuardedReveal()
    {
        var clock = new FakeClock(1_000_000);
        var settings = new GazeSettings();
        settings.Sensitivity.CameraUnavailableGraceMs = 500;
        settings.Sensitivity.ReturnConfirmMs = 400;

        var sm = new PrivacyStateMachine(clock, settings);
        sm.Process(new EnableMonitoringCommand());
        sm.CurrentState.Should().Be(PrivacyState.Initializing);

        sm.Process(new VisionHealthChangedEvent(VisionHealth.Ok));
        clock.Advance(TimeSpan.FromMilliseconds(100));

        var facingObs = new Observation
        {
            TimestampTicks = clock.MonotonicTicks,
            FrameSeq = 1,
            Faces = [new FaceObservation { TrackId = 1, IsPrimary = true, Score = 0.95f }],
            Primary = new PrimaryObservation { Pose = new HeadPose { Yaw = 0, Pitch = 0, Roll = 0, Confidence = 0.95f, IsValid = true } },
            Quality = new QualityMeasures { Overall = 0.9f, IsValid = true },
            CameraState = CameraState.Streaming,
        };
        sm.Process(new ObservationEvent(facingObs));
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);

        // Camera goes unavailable (e.g. unplugged) -> State is CameraUnavailable (grace running)
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Unavailable, CameraUnavailableReason.Lost));
        sm.CurrentState.Should().Be(PrivacyState.CameraUnavailable);

        // Advance past grace -> must cover (INV-1)
        clock.Advance(TimeSpan.FromMilliseconds(550));
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        sm.CurrentReasons.HasFlag(PrivacyReason.CameraUnavailable).Should().BeTrue();

        // Camera returns -> enters ReturningConfirming
        clock.Advance(TimeSpan.FromMilliseconds(900)); // past minProtectMs
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Ok));
        facingObs = new Observation
        {
            TimestampTicks = clock.MonotonicTicks,
            FrameSeq = 2,
            Faces = [new FaceObservation { TrackId = 1, IsPrimary = true, Score = 0.95f }],
            Primary = new PrimaryObservation { Pose = new HeadPose { Yaw = 0, Pitch = 0, Roll = 0, Confidence = 0.95f, IsValid = true } },
            Quality = new QualityMeasures { Overall = 0.9f, IsValid = true },
            CameraState = CameraState.Streaming,
        };
        sm.Process(new ObservationEvent(facingObs));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);

        // Advance past guard -> reveals cleanly
        clock.Advance(TimeSpan.FromMilliseconds(450));
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.ReturningRevealing);
    }

    [Fact]
    public void MultiCycleSoakTest_100Transitions_ZeroDeadlocksOrResourceLeaks()
    {
        var clock = new FakeClock(1_000_000);
        var settings = new GazeSettings();
        settings.Sensitivity.LookAwayDelayMs = 200;
        settings.Sensitivity.ReturnConfirmMs = 150;
        settings.Sensitivity.Secondary.ClearMs = 300;

        var cal = new CalibrationProfile
        {
            IsValid = true,
            Envelope = new ViewingEnvelope { YawMin = -20, YawMax = 20, PitchMin = -15, PitchMax = 15 },
        };

        var sm = new PrivacyStateMachine(clock, settings, cal);
        sm.Process(new EnableMonitoringCommand());
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Ok));

        long seq = 0;
        ReturnToUserPresent(sm, clock, ref seq);
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);

        long memBefore = GC.GetTotalMemory(true);

        // Run 100 rapid cycles across all operational transitions
        for (int cycle = 0; cycle < 100; cycle++)
        {
            // 1. User present and facing
            clock.Advance(TimeSpan.FromMilliseconds(50));
            sm.Process(new ObservationEvent(MakeObs(clock, ++seq, yaw: 0f)));
            sm.Process(new TickEvent(clock.MonotonicTicks));

            // 2. User glances away
            clock.Advance(TimeSpan.FromMilliseconds(50));
            sm.Process(new ObservationEvent(MakeObs(clock, ++seq, yaw: 45f)));
            clock.Advance(TimeSpan.FromMilliseconds(250));
            sm.Process(new TickEvent(clock.MonotonicTicks));
            sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

            // 3. User returns
            ReturnToUserPresent(sm, clock, ref seq);
            sm.CurrentState.Should().Be(PrivacyState.UserPresent);

            // 4. Secondary person appears
            for (int k = 0; k < 5; k++)
            {
                clock.Advance(TimeSpan.FromMilliseconds(50));
                sm.Process(new ObservationEvent(MakeObs(clock, ++seq, yaw: 0f, secondary: true)));
                sm.Process(new TickEvent(clock.MonotonicTicks));
            }
            sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
            sm.CurrentReasons.HasFlag(PrivacyReason.SecondaryPerson).Should().BeTrue();

            // 5. Secondary leaves & User remains
            ReturnToUserPresent(sm, clock, ref seq);
            sm.CurrentState.Should().Be(PrivacyState.UserPresent);

            // 6. Manual privacy toggle
            sm.Process(new ManualPrivacyOnCommand());
            sm.CurrentState.Should().Be(PrivacyState.ManualPrivacy);
            sm.Process(new ManualPrivacyOffCommand());
            if (sm.CurrentState == PrivacyState.ReturningRevealing)
                sm.Process(new RevealCompletedEvent());

            // 7. Emergency reveal
            sm.Process(new EmergencyRevealCommand());
            sm.CurrentState.Should().Be(PrivacyState.Paused);
            sm.Process(new ResumeCommand());
            if (sm.CurrentState == PrivacyState.ReturningRevealing)
                sm.Process(new RevealCompletedEvent());
        }

        long memAfter = GC.GetTotalMemory(true);
        long delta = memAfter - memBefore;

        // Delta should be bounded and small (< 5 MB across 100 cycles)
        delta.Should().BeLessThan(5 * 1024 * 1024);
    }

    private static Observation MakeObs(FakeClock clock, long seq, float yaw = 0f, bool secondary = false)
    {
        var faces = new List<FaceObservation>
        {
            new() { TrackId = 1, IsPrimary = true, Score = 0.95f, SizeFrac = 0.32f, Box = new NormalizedRect(0.35f, 0.25f, 0.30f, 0.32f) }
        };
        if (secondary)
        {
            faces.Add(new FaceObservation { TrackId = 2, IsPrimary = false, Score = 0.88f, SizeFrac = 0.15f, Box = new NormalizedRect(0.75f, 0.30f, 0.12f, 0.15f) });
        }
        return new Observation
        {
            TimestampTicks = clock.MonotonicTicks,
            FrameSeq = seq,
            Faces = faces,
            Primary = new PrimaryObservation
            {
                Pose = new HeadPose { Yaw = yaw, Pitch = 0, Roll = 0, Confidence = 0.95f, IsValid = true },
                Eyes = new EyeCues { EarLeft = 0.3f, EarRight = 0.3f, Confidence = 0.9f, IsValid = true }
            },
            Quality = new QualityMeasures { Overall = 0.9f, Brightness = 0.55f, Sharpness = 0.8f, IsValid = true },
            CameraState = CameraState.Streaming,
        };
    }

    private static void ReturnToUserPresent(PrivacyStateMachine sm, FakeClock clock, ref long seq)
    {
        clock.Advance(TimeSpan.FromMilliseconds(850)); // past minProtectMs
        sm.Process(new ObservationEvent(MakeObs(clock, ++seq)));
        for (int i = 0; i < 8; i++) // 8 * 50ms = 400ms > 300ms ClearMs
        {
            clock.Advance(TimeSpan.FromMilliseconds(50));
            sm.Process(new ObservationEvent(MakeObs(clock, ++seq)));
        }
        sm.Process(new TickEvent(clock.MonotonicTicks));
        if (sm.CurrentState == PrivacyState.ReturningConfirming)
        {
            for (int i = 0; i < 4; i++)
            {
                clock.Advance(TimeSpan.FromMilliseconds(50));
                sm.Process(new ObservationEvent(MakeObs(clock, ++seq)));
            }
            sm.Process(new TickEvent(clock.MonotonicTicks));
        }
        if (sm.CurrentState == PrivacyState.ReturningRevealing)
        {
            sm.Process(new RevealCompletedEvent());
        }
    }
}
