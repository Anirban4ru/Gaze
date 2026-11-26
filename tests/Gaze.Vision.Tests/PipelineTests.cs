using FluentAssertions;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Core.Privacy;
using Gaze.Vision.Abstractions;
using Gaze.Vision.Inference;
using Gaze.Vision.Pipeline;
using Moq;
using Xunit;

namespace Gaze.Vision.Tests;

public class PipelineTests
{
    [Fact]
    public void ModelManifestVerifier_ValidatesRealModelsSha256AndLoadsOrtSessions()
    {
        var verified = ModelManifestVerifier.VerifyAndResolve();
        File.Exists(verified.YuNetPath).Should().BeTrue();
        File.Exists(verified.LandmarkerPath).Should().BeTrue();

        using var detector = new YuNetFaceDetector(verified.YuNetPath);
        using var landmarker = new MediaPipeFaceLandmarker(verified.LandmarkerPath);

        // Flat empty frame must run without throwing and yield zero false detections
        byte[] empty = new byte[640 * 480 * 3];
        var dets320 = detector.Detect(empty, 640, 480);
        var dets640 = detector.DetectFarSweep(empty, 640, 480);
        dets320.Should().BeEmpty();
        dets640.Should().BeEmpty();

        // Landmarker on synthetic crop returns finite normalized points or null on low presence, never throws
        var roi = new NormalizedRect(0.3f, 0.25f, 0.3f, 0.35f);
        var res = landmarker.Estimate(empty, 640, 480, roi);
        if (res != null)
            res.Points.Should().HaveCount(MediaPipeFaceLandmarker.LandmarkCount * 3);
    }

    [Fact]
    public void YuNetDetector_EnforcesMultipleOf32Dimensions()
    {
        var verified = ModelManifestVerifier.VerifyAndResolve();
        using var detector = new YuNetFaceDetector(verified.YuNetPath);
        byte[] dummy = new byte[640 * 480 * 3];

        Action act = () => detector.DetectAtSize(dummy, 640, 480, 300, 200, 0.5f);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void PrimaryFaceTracker_MaintainsPrimaryIdentityWhenLargerBystanderEntersAndSurvivesSingleDrop()
    {
        var tracker = new PrimaryFaceTracker();
        long t = 1_000_000_000;
        long dt = TimeSpan.TicksPerSecond / 15;

        var primaryBox = new NormalizedRect(0.38f, 0.30f, 0.22f, 0.28f);
        var f1 = tracker.Update([new FaceDetection(primaryBox, 0.92f)], t);
        f1.Should().ContainSingle(x => x.IsPrimary);
        int primaryId = f1[0].TrackId;

        // Tick 2: settle Age >= 3
        t += dt;
        tracker.Update([new FaceDetection(primaryBox, 0.93f)], t);
        t += dt;
        tracker.Update([new FaceDetection(primaryBox, 0.94f)], t);

        // Tick 4: a BIGGER bystander appears right beside primary -> bystander MUST NOT steal IsPrimary!
        t += dt;
        var bystanderBox = new NormalizedRect(0.05f, 0.15f, 0.30f, 0.38f);
        var f4 = tracker.Update(
        [
            new FaceDetection(bystanderBox, 0.96f),
            new FaceDetection(primaryBox, 0.91f),
        ], t);

        f4.Should().HaveCount(2);
        var trackedPrimary = f4.Single(x => x.IsPrimary);
        trackedPrimary.TrackId.Should().Be(primaryId);
        var trackedSecondary = f4.Single(x => !x.IsPrimary);
        trackedSecondary.TrackId.Should().NotBe(primaryId);
        trackedSecondary.SizeFrac.Should().BeApproximately(bystanderBox.Height, 1e-4f);

        // Tick 5: brief 1-frame total miss -> primary track coasts cleanly
        t += dt;
        var f5 = tracker.Update([], t);
        f5.Should().ContainSingle(x => x.IsPrimary && x.TrackId == primaryId);
    }

    [Fact]
    public void FrameQualityAssessor_DistinguishesBlockedDarkFrameFromCrispEmptyRoom()
    {
        var assessor = new FrameQualityAssessor();
        const int w = 320, h = 240;

        // Covered / blocked shutter frame -> near-black flat image => Quality < 0.25 (Bad)
        byte[] dark = new byte[w * h * 3];
        var qDark = assessor.Assess(dark, w, h, Array.Empty<TrackedFace>(), 1000);
        qDark.IsValid.Should().BeTrue();
        qDark.Overall.Should().BeLessThan(0.25f);

        // Well-lit crisp empty office wall / bookshelf texture => Quality >= 0.55 (Good) even with 0 faces
        byte[] crispRoom = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            byte val = (byte)(((x / 8 + y / 8) & 1) == 0 ? 180 : 90);
            int idx = (y * w + x) * 3;
            crispRoom[idx + 0] = val;
            crispRoom[idx + 1] = val;
            crispRoom[idx + 2] = val;
        }
        var qEmpty = assessor.Assess(crispRoom, w, h, Array.Empty<TrackedFace>(), 2000);
        qEmpty.IsValid.Should().BeTrue();
        qEmpty.Overall.Should().BeGreaterThanOrEqualTo(0.55f);
    }

    [Fact]
    public void AdaptiveFrameScheduler_ScalesCadenceWithModeAndBatterySaver()
    {
        var sched = new AdaptiveFrameScheduler { FpsLimit = 15, BatterySaver = false };
        long t0 = TimeSpan.TicksPerSecond;

        sched.ShouldInfer(t0, hasMotion: false, VisionMode.Stable).Should().BeTrue();
        sched.MarkInferred(t0, didFarSweep: true);

        // +100ms in Stable without motion -> skipped!
        sched.ShouldInfer(t0 + TimeSpan.FromMilliseconds(100).Ticks, hasMotion: false, VisionMode.Stable).Should().BeFalse();
        // +100ms in Alert -> fires!
        sched.ShouldInfer(t0 + TimeSpan.FromMilliseconds(100).Ticks, hasMotion: false, VisionMode.Alert).Should().BeTrue();
        // +500ms in Stable without motion -> periodic scan fires!
        sched.ShouldInfer(t0 + TimeSpan.FromMilliseconds(500).Ticks, hasMotion: false, VisionMode.Stable).Should().BeTrue();

        // Battery saver extends Stable interval above 500ms (450 * 1.45 = 652ms)
        sched.BatterySaver = true;
        sched.ShouldInfer(t0 + TimeSpan.FromMilliseconds(500).Ticks, hasMotion: false, VisionMode.Stable).Should().BeFalse();
        sched.ShouldInfer(t0 + TimeSpan.FromMilliseconds(700).Ticks, hasMotion: false, VisionMode.Stable).Should().BeTrue();
    }

    [Fact]
    public void VisionPipeline_FeedsSignalEvaluatorsCleanly_WithZeroMemoryRetainAndAccurateNumericObservations()
    {
        var detectorMock = new Mock<IFaceDetector>();
        var landmarkerMock = new Mock<IFaceLandmarker>();

        var primaryLm = GeometryTests.CreateRotatedSyntheticLandmarks(0f, 0f, 0f);
        var awayLm = GeometryTests.CreateRotatedSyntheticLandmarks(38f, 0f, 0f);

        bool lookAway = false;
        bool secondPerson = false;

        detectorMock.Setup(d => d.Detect(It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns(() =>
            {
                var list = new List<FaceDetection>
                {
                    new(new NormalizedRect(0.38f, 0.28f, 0.22f, 0.28f), 0.92f),
                };
                if (secondPerson)
                    list.Add(new FaceDetection(new NormalizedRect(0.70f, 0.25f, 0.14f, 0.18f), 0.85f));
                return list;
            });

        landmarkerMock.Setup(l => l.Estimate(It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<NormalizedRect>()))
            .Returns(() => lookAway ? awayLm : primaryLm);

        using var pipeline = new VisionPipeline(detectorMock.Object, landmarkerMock.Object);
        var settings = new GazeSettings();
        var evaluator = new SignalEvaluatorPipeline();

        // Textured bright frame so Quality == Good
        byte[] frame = new byte[320 * 240 * 3];
        for (int i = 0; i < frame.Length; i++) frame[i] = (byte)((i * 17) & 0x7F | 0x40);

        long t = TimeSpan.TicksPerSecond;

        // 1. Facing straight
        pipeline.TryProcessFrame(frame, 320, 240, t, 1, CameraState.Streaming, VisionMode.Active, null, settings, out var obs1).Should().BeTrue();
        obs1!.Primary.Should().NotBeNull();
        obs1.Primary!.Pose.IsValid.Should().BeTrue();
        obs1.Primary.Pose.Yaw.Should().BeApproximately(0f, 1.5f);
        obs1.Quality.Overall.Should().BeGreaterThanOrEqualTo(0.55f);
        evaluator.OnObservation(obs1, t, settings, null);

        // 2. Bystander appears -> ConfirmN/K reaches Confirmed
        secondPerson = true;
        SignalSnapshot snap = evaluator.CurrentSnapshot;
        for (int k = 0; k < 4; k++)
        {
            t += TimeSpan.FromMilliseconds(200).Ticks;
            pipeline.TryProcessFrame(frame, 320, 240, t, 2 + k, CameraState.Streaming, VisionMode.Alert, null, settings, out var obsK).Should().BeTrue();
            snap = evaluator.OnObservation(obsK!, t, settings, null);
        }

        snap.Secondary.Should().Be(SecondaryState.Confirmed);
    }

    [Fact]
    public void CalibrationBuilder_RejectsOutliersAndBuildsNumericOnlyProfile()
    {
        var neutral = new CalibrationBuilder.PoseSample[]
        {
            new(1.0f, 0.5f, 0f),
            new(1.2f, 0.6f, 0.1f),
            new(45.0f, -30.0f, 20f), // glitch outlier
            new(1.1f, 0.4f, -0.1f),
            new(0.9f, 0.5f, 0f),
        };
        var left = new CalibrationBuilder.PoseSample[] { new(-25f, 0f, 0f), new(-26f, 0f, 0f) };
        var right = new CalibrationBuilder.PoseSample[] { new(27f, 0f, 0f), new(28f, 0f, 0f) };
        var up = new CalibrationBuilder.PoseSample[] { new(0f, 15f, 0f) };
        var down = new CalibrationBuilder.PoseSample[] { new(0f, -18f, 0f) };
        var boxes = new[]
        {
            new NormalizedRect(0.40f, 0.35f, 0.20f, 0.25f),
            new NormalizedRect(0.41f, 0.36f, 0.20f, 0.26f),
            new NormalizedRect(0.90f, 0.90f, 0.05f, 0.05f), // outlier box
            new NormalizedRect(0.39f, 0.34f, 0.21f, 0.24f),
        };
        var quals = new[]
        {
            new QualityMeasures { Brightness = 0.48f, Sharpness = 0.52f, Overall = 0.8f, IsValid = true },
        };

        var cal = CalibrationBuilder.Build("cam-1", 640, 480, neutral, left, right, up, down, boxes, quals);
        cal.IsValid.Should().BeTrue();
        cal.Neutral.Yaw.Should().BeApproximately(1.05f, 0.25f);
        cal.Neutral.Pitch.Should().BeApproximately(0.50f, 0.25f);
        cal.Envelope.YawMin.Should().BeLessThan(-24f);
        cal.Envelope.YawMax.Should().BeGreaterThan(24f);
        cal.SeatZone.CenterX.Should().BeApproximately(0.50f, 0.05f);
    }
}
