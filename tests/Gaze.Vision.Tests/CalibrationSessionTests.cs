using FluentAssertions;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Core.Privacy;
using Gaze.Testing;
using Gaze.Vision.Pipeline;
using Xunit;

namespace Gaze.Vision.Tests;

public class CalibrationSessionTests
{
    [Fact]
    public void KeyboardStep_WithRelativeNoisyDownwardGlance_CompletesWithinBoundedTime()
    {
        var session = new CalibrationSession { StepTimeout = TimeSpan.FromSeconds(15) };
        long t = TimeSpan.TicksPerSecond;
        long dt = TimeSpan.FromMilliseconds(100).Ticks; // 10 Hz frames

        // 1. Calibrate user's Neutral pose at +8° pitch (e.g. laptop cam positioned slightly low/high)
        session.StartStep("Neutral", t);
        for (int i = 0; i < 12; i++)
        {
            t += dt;
            var fb = session.ProcessObservation(MakeObs(t, i, yaw: 1.5f, pitch: 8.0f, quality: 0.85f));
            if (fb.State == CalibrationStepState.Completed) break;
        }
        session.ProvisionalNeutral.Pitch.Should().BeApproximately(8.0f, 0.5f);

        // 2. Start Keyboard step — notice target pitch is RELATIVE to neutral (+8°), NOT an absolute angle!
        // Looking down to -1° (drop = 9.0° below +8° neutral) OR -12° (drop = 20° below neutral) both enter,
        // even though -1° would fail a fixed "-15°" absolute check!
        session.StartStep("Keyboard", t);
        long stepStart = t;

        // First 4 frames: user still looking straight ahead (drop = 0°) -> progress MUST stay 0
        for (int i = 0; i < 4; i++)
        {
            t += dt;
            var pre = session.ProcessObservation(MakeObs(t, 20 + i, yaw: 1.2f, pitch: 7.8f, quality: 0.85f));
            pre.Progress.Should().Be(0f);
            pre.StatusText.Should().Contain("keyboard");
        }

        // Now simulate realistic noisy keyboard glance trajectory (-1° to -12° pitch relative to +8° neutral,
        // i.e., drop = 9°..20° below neutral) with brief 1-frame landmark jitter spikes back up near 3° (drop 5°, inside exit band)
        // and one single bad-quality frame glitch in the middle!
        (float pitch, float quality)[] timeline =
        [
            (-2.0f, 0.85f), // frame 1: drop 10° (enter)
            (-4.5f, 0.85f), // frame 2: drop 12.5°
            ( 3.2f, 0.82f), // noisy upward jitter frame -> drop 4.8° (still >= 4.5° exit hysteresis!)
            (-6.0f, 0.25f), // single transient dark/blurry glitch frame (tolerated by miss budget without reset!)
            (-5.0f, 0.84f), // frame 4
            (-7.5f, 0.86f), // frame 5
            (-8.0f, 0.85f), // frame 6
            (-6.2f, 0.83f), // frame 7
            (-7.0f, 0.84f), // frame 8 -> completes!
            (-7.2f, 0.85f),
        ];

        CalibrationStepFeedback? last = null;
        for (int i = 0; i < timeline.Length; i++)
        {
            t += dt;
            last = session.ProcessObservation(MakeObs(t, 30 + i, yaw: 1.0f, pitch: timeline[i].pitch, quality: timeline[i].quality));
            if (last.State == CalibrationStepState.Completed) break;
        }

        last.Should().NotBeNull();
        last!.State.Should().Be(CalibrationStepState.Completed);
        last.Progress.Should().Be(1f);
        TimeSpan.FromTicks(t - stepStart).Should().BeLessThan(TimeSpan.FromSeconds(5));

        var profile = session.BuildProfile("cam-test", 640, 480);
        profile.KeyboardCalibrated.Should().BeTrue();
        profile.Envelope.PitchMin.Should().BeLessThan(-12f);
    }

    [Fact]
    public void KeyboardStep_WithFlatUnchangedPose_NeverCompletes_AndTimesOutWithRetryReason()
    {
        var session = new CalibrationSession { StepTimeout = TimeSpan.FromSeconds(3) };
        long t = TimeSpan.TicksPerSecond;
        long dt = TimeSpan.FromMilliseconds(100).Ticks;

        session.StartStep("Neutral", t);
        for (int i = 0; i < 12; i++)
        {
            t += dt;
            session.ProcessObservation(MakeObs(t, i, yaw: 0f, pitch: 2.0f, quality: 0.88f));
        }

        session.StartStep("Keyboard", t);
        CalibrationStepFeedback? fb = null;
        for (int i = 0; i < 40; i++) // 4.0 seconds of flat unchanged pose (pitch ~ 2.0°)
        {
            t += dt;
            fb = session.ProcessObservation(MakeObs(t, 20 + i, yaw: 0.2f, pitch: 1.8f, quality: 0.88f));
        }

        fb.Should().NotBeNull();
        fb!.Progress.Should().BeLessThan(1f);
        fb.Progress.Should().Be(0f);
        fb.State.Should().Be(CalibrationStepState.Failed);
        fb.CanSkip.Should().BeTrue();
        fb.StatusText.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void RequiredSteps_AreNeverSkippable_WhileSkippingKeyboardRecordsHonestUncalibratedFlag()
    {
        CalibrationSession.IsSkippableStep("Neutral").Should().BeFalse();
        CalibrationSession.IsSkippableStep("Left").Should().BeFalse();
        CalibrationSession.IsSkippableStep("Right").Should().BeFalse();
        CalibrationSession.IsSkippableStep("Up").Should().BeFalse();
        CalibrationSession.IsSkippableStep("Down").Should().BeFalse();
        CalibrationSession.IsSkippableStep("Keyboard").Should().BeTrue();

        var session = new CalibrationSession();
        long t = TimeSpan.TicksPerSecond;
        session.StartStep("Neutral", t);
        for (int i = 0; i < 10; i++)
        {
            t += TimeSpan.FromMilliseconds(100).Ticks;
            session.ProcessObservation(MakeObs(t, i, 0f, 0f, 0.9f));
        }
        session.StartStep("Down", t);
        for (int i = 0; i < 6; i++)
        {
            t += TimeSpan.FromMilliseconds(100).Ticks;
            session.ProcessObservation(MakeObs(t, 20 + i, 0f, -10f, 0.9f));
        }

        session.SkipKeyboard();
        var profile = session.BuildProfile("cam-1", 640, 480);
        profile.KeyboardCalibrated.Should().BeFalse();

        // Confirm FacingEvaluator treats pitch=-25° as Away when KeyboardCalibrated == false (no 25° PitchDownToleranceDeg),
        // whereas with KeyboardCalibrated == true the same pitch remains Facing.
        var eval = new SignalEvaluatorPipeline();
        var settings = new GazeSettings();
        settings.Sensitivity.LookAwayDelayMs = 0;
        var clock = new FakeClock(1_000_000);
        eval.OnObservation(MakeObs(clock.MonotonicTicks, 1, 0f, -25f, 0.9f), clock.MonotonicTicks, settings, profile);
        clock.Advance(TimeSpan.FromMilliseconds(50));
        var snap = eval.OnObservation(MakeObs(clock.MonotonicTicks, 2, 0f, -25f, 0.9f), clock.MonotonicTicks, settings, profile);
        snap.Facing.Should().Be(FacingState.Away);

        profile.KeyboardCalibrated = true;
        var evalCal = new SignalEvaluatorPipeline();
        evalCal.OnObservation(MakeObs(clock.MonotonicTicks, 3, 0f, -25f, 0.9f), clock.MonotonicTicks, settings, profile);
        clock.Advance(TimeSpan.FromMilliseconds(50));
        var snapCal = evalCal.OnObservation(MakeObs(clock.MonotonicTicks, 4, 0f, -25f, 0.9f), clock.MonotonicTicks, settings, profile);
        snapCal.Facing.Should().Be(FacingState.Facing);
    }

    [Fact]
    public void EdgeSteps_WithFlatStraightAheadPose_AreStrictlyRejected_UntilGenuineDirectionalGlances()
    {
        var session = new CalibrationSession { StepTimeout = TimeSpan.FromSeconds(2) };
        long t = TimeSpan.TicksPerSecond;
        long dt = TimeSpan.FromMilliseconds(100).Ticks;

        session.StartStep("Neutral", t);
        for (int i = 0; i < 10; i++)
        {
            t += dt;
            session.ProcessObservation(MakeObs(t, i, yaw: 0f, pitch: 0f, quality: 0.9f));
        }

        // Looking straight ahead during Left MUST NOT advance or auto-complete!
        session.StartStep("Left", t);
        CalibrationStepFeedback? fb = null;
        for (int i = 0; i < 25; i++)
        {
            t += dt;
            fb = session.ProcessObservation(MakeObs(t, 20 + i, yaw: 0.5f, pitch: 0.2f, quality: 0.9f));
        }
        fb!.Progress.Should().Be(0f);
        fb.State.Should().Be(CalibrationStepState.Failed);

        // Retry Left with genuine left turn (-12°), then try Right with same (-12°) -> rejected!
        session.StartStep("Left", t);
        for (int i = 0; i < 6; i++)
        {
            t += dt;
            fb = session.ProcessObservation(MakeObs(t, 60 + i, yaw: -12f, pitch: 0f, quality: 0.9f));
        }
        fb!.State.Should().Be(CalibrationStepState.Completed);

        session.StartStep("Right", t);
        for (int i = 0; i < 5; i++)
        {
            t += dt;
            fb = session.ProcessObservation(MakeObs(t, 70 + i, yaw: -12f, pitch: 0f, quality: 0.9f));
            fb.Progress.Should().Be(0f);
        }

        // Now turn toward opposite (+14°) side -> completes cleanly!
        for (int i = 0; i < 6; i++)
        {
            t += dt;
            fb = session.ProcessObservation(MakeObs(t, 80 + i, yaw: 14f, pitch: 0f, quality: 0.9f));
        }
        fb!.State.Should().Be(CalibrationStepState.Completed);
    }

    private static Observation MakeObs(long ticks, long seq, float yaw, float pitch, float quality, int faceCount = 1)
    {
        var faces = new List<FaceObservation>();
        if (faceCount >= 1)
            faces.Add(new FaceObservation { TrackId = 1, IsPrimary = true, Score = 0.95f, SizeFrac = 0.30f, Box = new NormalizedRect(0.35f, 0.25f, 0.30f, 0.30f) });
        for (int i = 1; i < faceCount; i++)
            faces.Add(new FaceObservation { TrackId = i + 1, IsPrimary = false, Score = 0.85f, SizeFrac = 0.15f, Box = new NormalizedRect(0.7f, 0.2f, 0.15f, 0.2f) });

        return new Observation
        {
            TimestampTicks = ticks,
            FrameSeq = seq,
            Faces = faces,
            CameraState = CameraState.Streaming,
            Quality = new QualityMeasures { Overall = quality, Brightness = quality > 0.3f ? 0.55f : 0.05f, Sharpness = 0.7f, IsValid = true },
            Primary = faceCount > 0 ? new PrimaryObservation
            {
                Pose = new HeadPose { Yaw = yaw, Pitch = pitch, Roll = 0f, Confidence = 0.95f, IsValid = quality >= 0.2f },
            } : null,
        };
    }
}
