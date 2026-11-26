using System.Diagnostics;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;
using Gaze.Vision.Geometry;
using Gaze.Vision.Inference;

namespace Gaze.Vision.Pipeline;

/// <summary>
/// Full on-device CV inference cascade (§7.1–§7.9):
/// motion gate -> adaptive scheduler -> YuNet primary (+ periodic 640x480 far-sweep) ->
/// PrimaryFaceTracker -> MediaPipe 478 Landmarker (primary ROI only) -> SvdHeadPoseEstimator + 1€ filter + EyeCueEstimator ->
/// FrameQualityAssessor -> numeric-only Observation.
/// </summary>
public sealed class VisionPipeline : IDisposable
{
    private readonly IFaceDetector _detector;
    private readonly IFaceLandmarker _landmarker;
    private readonly IHeadPoseEstimator _poseEstimator;
    private readonly IEyeCueEstimator _eyeEstimator;
    private readonly IFaceTracker _tracker;
    private readonly IQualityAssessor _qualityAssessor;
    private readonly AdaptiveFrameScheduler _scheduler;
    private readonly OneEuroPoseFilter _poseFilter = new();

    private int _droppedFramesSinceLastObservation;

    public AdaptiveFrameScheduler Scheduler => _scheduler;

    public VisionPipeline(
        IFaceDetector detector,
        IFaceLandmarker landmarker,
        IHeadPoseEstimator? poseEstimator = null,
        IEyeCueEstimator? eyeEstimator = null,
        IFaceTracker? tracker = null,
        IQualityAssessor? qualityAssessor = null,
        AdaptiveFrameScheduler? scheduler = null)
    {
        _detector = detector;
        _landmarker = landmarker;
        _poseEstimator = poseEstimator ?? new SvdHeadPoseEstimator();
        _eyeEstimator = eyeEstimator ?? new EyeCueEstimator();
        _tracker = tracker ?? new PrimaryFaceTracker();
        _qualityAssessor = qualityAssessor ?? new FrameQualityAssessor();
        _scheduler = scheduler ?? new AdaptiveFrameScheduler();
    }

    public static VisionPipeline CreateDefault(InferenceDevice device = InferenceDevice.Cpu, string? baseDirectory = null)
    {
        var verified = ModelManifestVerifier.VerifyAndResolve(baseDirectory);
        var detector = new YuNetFaceDetector(verified.YuNetPath, device);
        var landmarker = new MediaPipeFaceLandmarker(verified.LandmarkerPath, device);
        return new VisionPipeline(detector, landmarker);
    }

    public void ResetTracking()
    {
        _tracker.Reset();
        _poseFilter.Reset();
        _scheduler.Reset();
        _droppedFramesSinceLastObservation = 0;
    }

    /// <summary>
    /// Evaluates one RGB24 frame. Returns true + populated numeric Observation if scheduled to infer,
    /// or false if dropped by the motion/cadence scheduler. Never retains references to <paramref name="rgb"/>.
    /// </summary>
    public bool TryProcessFrame(
        ReadOnlyMemory<byte> rgb,
        int width,
        int height,
        long timestampTicks,
        long frameSeq,
        CameraState cameraState,
        VisionMode mode,
        CalibrationProfile? calibration,
        GazeSettings settings,
        out Observation? observation)
    {
        _scheduler.FpsLimit = settings.Performance.DetectionFrequency switch
        {
            DetectionFrequency.Low => 6,
            DetectionFrequency.Medium => 12,
            DetectionFrequency.High => 20,
            _ => 15,
        };
        _scheduler.BatterySaver = settings.Performance.BatterySaver == BatterySaverMode.Always;
        if (_tracker is PrimaryFaceTracker pft)
            pft.SetCalibration(calibration);

        bool hasMotion = _scheduler.DetectMotion(rgb.Span, width, height, out _);
        if (!_scheduler.ShouldInfer(timestampTicks, hasMotion, mode))
        {
            _droppedFramesSinceLastObservation++;
            observation = null;
            return false;
        }

        long t0 = Stopwatch.GetTimestamp();
        bool doFarSweep = _scheduler.ShouldFarSweep(timestampTicks, mode);
        _scheduler.MarkInferred(timestampTicks, doFarSweep);

        IReadOnlyList<FaceDetection> detections = doFarSweep && _detector is YuNetFaceDetector yunet
            ? yunet.DetectFarSweep(rgb, width, height, MathF.Min(0.45f, settings.Sensitivity.Secondary.MinScore))
            : _detector.Detect(rgb, width, height);

        var tracked = _tracker.Update(detections, timestampTicks);

        TrackedFace? primaryTrack = null;
        for (int i = 0; i < tracked.Count; i++)
        {
            if (tracked[i].IsPrimary)
            {
                primaryTrack = tracked[i];
                break;
            }
        }

        PrimaryObservation? primaryObs = null;
        if (primaryTrack != null && primaryTrack.MissedFrames == 0)
        {
            var landmarks = _landmarker.Estimate(rgb, width, height, primaryTrack.Box);
            if (landmarks != null && landmarks.Confidence >= 0.25f)
            {
                var rawPose = _poseEstimator.Estimate(landmarks, calibration);
                HeadPose smoothPose;
                if (rawPose.IsValid)
                {
                    var (fy, fp, fr) = _poseFilter.Filter(rawPose.Yaw, rawPose.Pitch, rawPose.Roll, timestampTicks);
                    smoothPose = new HeadPose
                    {
                        Yaw = fy,
                        Pitch = fp,
                        Roll = fr,
                        Confidence = rawPose.Confidence,
                        IsValid = true,
                    };
                }
                else
                {
                    smoothPose = HeadPose.Unknown;
                }

                var eyes = _eyeEstimator.Estimate(landmarks);
                primaryObs = new PrimaryObservation
                {
                    Pose = smoothPose,
                    Eyes = eyes,
                };
            }
        }
        else if (primaryTrack == null)
        {
            _poseFilter.Reset();
        }

        var quality = _qualityAssessor.Assess(rgb, width, height, tracked, timestampTicks);

        var faceObs = new FaceObservation[tracked.Count];
        for (int i = 0; i < tracked.Count; i++)
        {
            var t = tracked[i];
            faceObs[i] = new FaceObservation
            {
                TrackId = t.TrackId,
                Box = t.Box,
                Score = t.Score,
                IsPrimary = t.IsPrimary,
                SizeFrac = t.SizeFrac,
            };
        }

        float inferMs = (float)Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        int dropped = _droppedFramesSinceLastObservation;
        _droppedFramesSinceLastObservation = 0;

        observation = new Observation
        {
            TimestampTicks = timestampTicks,
            FrameSeq = frameSeq,
            CameraState = cameraState,
            Quality = quality,
            Faces = faceObs,
            Primary = primaryObs,
            InferenceMs = inferMs,
            Mode = mode,
            DroppedFrames = dropped,
        };
        return true;
    }

    public void Dispose()
    {
        _detector.Dispose();
        _landmarker.Dispose();
    }
}
