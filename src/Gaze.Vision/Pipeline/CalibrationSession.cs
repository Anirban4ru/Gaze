using Gaze.Core.Config;
using Gaze.Core.Observations;

namespace Gaze.Vision.Pipeline;

public enum CalibrationStepState
{
    Waiting,
    Detecting,
    Hold,
    Completed,
    Failed,
}

public sealed record CalibrationStepFeedback(
    string StepId,
    CalibrationStepState State,
    float Progress,
    int GoodFrames,
    int TargetFrames,
    bool CanSkip,
    string StatusText,
    float Yaw,
    float Pitch,
    float Quality,
    int FaceCount,
    float FaceX,
    float FaceY,
    float FaceW,
    float FaceH);

/// <summary>
/// Deterministic state machine for guided calibration capture across Neutral, 4 edges,
/// and optional relative-to-neutral Keyboard glance with hysteresis and jitter tolerance (ADR-024).
/// </summary>
public sealed class CalibrationSession
{
    public const float MinGoodQuality = 0.38f;
    public const float EdgeYawEnterDeg = 5.5f;
    public const float EdgeYawExitDeg = 3.5f;
    public const float UpPitchEnterDeg = 4.0f;
    public const float UpPitchExitDeg = 2.0f;
    public const float DownPitchEnterDeg = 4.5f;
    public const float DownPitchExitDeg = 2.5f;
    public const float KeyboardEnterDropDeg = 8.0f;
    public const float KeyboardExitDropDeg = 4.5f;
    public const float MaxNeutralStepDeltaDeg = 3.5f;
    public const float MaxHoldStepDeltaDeg = 7.0f;
    public const int MinNeutralHoldMs = 800;
    public const int MinEdgeHoldMs = 500;
    public const int MaxJitterMisses = 2;

    private readonly List<CalibrationBuilder.PoseSample> _neutral = new();
    private readonly List<CalibrationBuilder.PoseSample> _left = new();
    private readonly List<CalibrationBuilder.PoseSample> _right = new();
    private readonly List<CalibrationBuilder.PoseSample> _up = new();
    private readonly List<CalibrationBuilder.PoseSample> _down = new();
    private readonly List<CalibrationBuilder.PoseSample> _keyboard = new();
    private readonly List<NormalizedRect> _boxes = new();
    private readonly List<QualityMeasures> _qualities = new();

    private NeutralPose _provisionalNeutral = new();
    private string? _activeStep;
    private long _stepStartTicks;
    private long _holdStartTicks;
    private CalibrationBuilder.PoseSample? _lastHoldSample;
    private int _leftYawSign;
    private string? _lastRejectReason;
    private bool _inHold;
    private int _jitterMisses;
    private bool _keyboardSkipped;
    private bool _stepFailed;
    private bool _stepCompleted;

    // Issue counters for honest plain-language failure explanations on timeout
    private int _noFaceFrames;
    private int _tooDarkFrames;
    private int _multiFaceFrames;
    private int _badPoseFrames;

    public TimeSpan StepTimeout { get; set; } = TimeSpan.FromSeconds(15);

    public string? ActiveStep => _activeStep;
    public bool IsActive => !string.IsNullOrEmpty(_activeStep);
    public bool HasNeutralSamples => _neutral.Count > 0;
    public bool KeyboardCalibrated => !_keyboardSkipped;
    public NeutralPose ProvisionalNeutral => _provisionalNeutral;

    public static bool IsSkippableStep(string? stepId) =>
        string.Equals(stepId, "Keyboard", StringComparison.OrdinalIgnoreCase);

    public void Reset()
    {
        _neutral.Clear();
        _left.Clear();
        _right.Clear();
        _up.Clear();
        _down.Clear();
        _keyboard.Clear();
        _boxes.Clear();
        _qualities.Clear();
        _provisionalNeutral = new NeutralPose();
        _activeStep = null;
        _stepStartTicks = 0;
        _holdStartTicks = 0;
        _lastHoldSample = null;
        _leftYawSign = 0;
        _lastRejectReason = null;
        _inHold = false;
        _jitterMisses = 0;
        _keyboardSkipped = false;
        _stepFailed = false;
        _stepCompleted = false;
        ResetIssueCounters();
    }

    public void StartStep(string stepId, long nowTicks)
    {
        if (string.Equals(stepId, "Reset", StringComparison.OrdinalIgnoreCase))
        {
            Reset();
            _activeStep = "Position";
            _stepStartTicks = nowTicks;
            return;
        }

        _activeStep = string.IsNullOrWhiteSpace(stepId) ? "Position" : stepId;
        _stepStartTicks = nowTicks;
        _holdStartTicks = 0;
        _lastHoldSample = null;
        _lastRejectReason = null;
        _inHold = false;
        _jitterMisses = 0;
        _stepFailed = false;
        _stepCompleted = false;
        ResetIssueCounters();

        switch (_activeStep)
        {
            case "Neutral": _neutral.Clear(); break;
            case "Left":
                _left.Clear();
                _leftYawSign = 0;
                break;
            case "Right": _right.Clear(); break;
            case "Up": _up.Clear(); break;
            case "Down": _down.Clear(); break;
            case "Keyboard":
                _keyboard.Clear();
                _keyboardSkipped = false;
                break;
        }
    }

    public void SkipKeyboard()
    {
        _keyboard.Clear();
        _keyboardSkipped = true;
        _inHold = false;
        _holdStartTicks = 0;
        _lastHoldSample = null;
        _jitterMisses = 0;
        _stepFailed = false;
        _stepCompleted = true;
        _activeStep = null;
    }

    public void Stop()
    {
        _activeStep = null;
        _inHold = false;
        _holdStartTicks = 0;
        _lastHoldSample = null;
        _jitterMisses = 0;
    }

    public CalibrationStepFeedback ProcessObservation(Observation obs)
    {
        string step = _activeStep ?? "Position";
        var primaryFace = obs.Faces.FirstOrDefault(f => f.IsPrimary);
        bool validPose = obs.Primary?.Pose.IsValid == true;
        float yaw = validPose ? obs.Primary!.Pose.Yaw : 0f;
        float pitch = validPose ? obs.Primary!.Pose.Pitch : 0f;
        float quality = obs.Quality.IsValid ? obs.Quality.Overall : 0f;

        if (obs.Quality.IsValid)
            _qualities.Add(obs.Quality);
        if (primaryFace != null)
            _boxes.Add(primaryFace.Box);

        if (step == "Position")
        {
            bool posGood = validPose && obs.Faces.Count == 1 && quality >= 0.45f;
            string posHint = DescribeCommonIssue(obs, validPose, quality)
                ?? (posGood ? "Framing looks good" : "Move your face into the oval");
            return new CalibrationStepFeedback(
                "Position",
                posGood ? CalibrationStepState.Completed : CalibrationStepState.Detecting,
                posGood ? 1f : 0.2f,
                posGood ? 1 : 0, 1,
                false, posHint,
                yaw, pitch, quality, obs.Faces.Count,
                primaryFace?.Box.X ?? 0f, primaryFace?.Box.Y ?? 0f,
                primaryFace?.Box.Width ?? 0f, primaryFace?.Box.Height ?? 0f);
        }

        int targetCount = GetTargetCount(step);
        if (_stepCompleted)
        {
            int doneCount = GetBucket(step)?.Count ?? targetCount;
            return MakeFeedback(step, CalibrationStepState.Completed, 1f, doneCount, targetCount, "Done", obs, primaryFace, validPose, yaw, pitch, quality);
        }
        if (_stepFailed)
        {
            int cur = GetBucket(step)?.Count ?? 0;
            return MakeFeedback(step, CalibrationStepState.Failed, Math.Clamp((float)cur / targetCount, 0f, 0.99f), cur, targetCount, BuildTimeoutReason(step), obs, primaryFace, validPose, yaw, pitch, quality);
        }

        if (_stepStartTicks == 0)
            _stepStartTicks = obs.TimestampTicks;

        bool isTooDark = obs.Quality.IsValid && (obs.Quality.Brightness < 0.08f || quality < 0.25f);
        bool singlePrimaryFace = obs.Faces.Count == 1 && validPose;

        if (obs.Faces.Count == 0)
        {
            if (isTooDark) _tooDarkFrames++; else _noFaceFrames++;
            RecordJitterMiss(resetIfExceeded: true);
        }
        else if (obs.Faces.Count > 1)
        {
            _multiFaceFrames++;
            RecordJitterMiss(resetIfExceeded: true);
        }
        else if (isTooDark || quality < MinGoodQuality)
        {
            _tooDarkFrames++;
            RecordJitterMiss(resetIfExceeded: false);
        }
        else if (!singlePrimaryFace)
        {
            _badPoseFrames++;
            RecordJitterMiss(resetIfExceeded: false);
        }
        else
        {
            var p = obs.Primary!.Pose;
            var sample = new CalibrationBuilder.PoseSample(p.Yaw, p.Pitch, p.Roll);
            bool accepted = EvaluateSampleForStep(step, sample, obs.TimestampTicks);
            if (!accepted)
            {
                RecordJitterMiss(resetIfExceeded: true);
            }
        }

        int count = GetBucket(step)?.Count ?? 0;
        long minHoldTicks = TimeSpan.FromMilliseconds(step == "Neutral" ? MinNeutralHoldMs : MinEdgeHoldMs).Ticks;
        long holdElapsedTicks = _holdStartTicks > 0 ? Math.Max(0, obs.TimestampTicks - _holdStartTicks) : 0;
        bool holdTimeMet = holdElapsedTicks >= minHoldTicks;

        if (count >= targetCount && holdTimeMet)
        {
            _stepCompleted = true;
            _inHold = false;
            _holdStartTicks = 0;
            _lastHoldSample = null;
            if (step == "Neutral")
                _provisionalNeutral = CalibrationBuilder.ComputeRobustNeutral(_neutral);
            else if (step == "Left" && _left.Count > 0)
                _leftYawSign = ComputeMedianSign(_left, _provisionalNeutral.Yaw);

            return MakeFeedback(step, CalibrationStepState.Completed, 1f, count, targetCount, "Done", obs, primaryFace, validPose, yaw, pitch, quality);
        }

        if ((obs.TimestampTicks - _stepStartTicks) >= StepTimeout.Ticks)
        {
            _stepFailed = true;
            _inHold = false;
            _holdStartTicks = 0;
            _lastHoldSample = null;
            return MakeFeedback(step, CalibrationStepState.Failed, Math.Clamp((float)count / targetCount, 0f, 0.99f), count, targetCount, BuildTimeoutReason(step), obs, primaryFace, validPose, yaw, pitch, quality);
        }

        string liveHint = DescribeLiveStatus(step, obs, validPose, quality);
        var state = _inHold || count > 0 ? CalibrationStepState.Hold : CalibrationStepState.Detecting;
        float frameFrac = (float)count / targetCount;
        float timeFrac = minHoldTicks > 0 ? Math.Clamp((float)holdElapsedTicks / minHoldTicks, 0f, 1f) : 1f;
        float progress = _inHold && count > 0
            ? Math.Clamp(Math.Min(frameFrac, timeFrac), 0f, 0.99f)
            : Math.Clamp(frameFrac, 0f, 0.99f);
        return MakeFeedback(step, state, progress, count, targetCount, liveHint, obs, primaryFace, validPose, yaw, pitch, quality);
    }

    private bool EvaluateSampleForStep(string step, CalibrationBuilder.PoseSample sample, long timestampTicks)
    {
        float baseYaw = _neutral.Count > 0 ? _provisionalNeutral.Yaw : 0f;
        float basePitch = _neutral.Count > 0 ? _provisionalNeutral.Pitch : 0f;
        float relYaw = sample.Yaw - baseYaw;
        float relPitch = sample.Pitch - basePitch;

        switch (step)
        {
            case "Neutral":
            {
                if (MathF.Abs(sample.Yaw) > 35f || MathF.Abs(sample.Pitch) > 40f)
                {
                    _lastRejectReason = "Face the screen directly at a comfortable center posture";
                    return false;
                }
                if (_neutral.Count > 0 && _lastHoldSample is { } prev)
                {
                    if (MathF.Abs(sample.Yaw - prev.Yaw) > MaxNeutralStepDeltaDeg ||
                        MathF.Abs(sample.Pitch - prev.Pitch) > MaxNeutralStepDeltaDeg)
                    {
                        _lastRejectReason = "Hold still — keep looking steadily at the center of your screen";
                        return false;
                    }
                }
                break;
            }
            case "Left":
            {
                float thresh = _inHold ? EdgeYawExitDeg : EdgeYawEnterDeg;
                if (MathF.Abs(relYaw) < thresh)
                {
                    _lastRejectReason = "Glance or turn slightly toward the left edge of your screen";
                    return false;
                }
                if (_left.Count > 0 && _lastHoldSample is { } prevLeft)
                {
                    float prevRel = prevLeft.Yaw - baseYaw;
                    if (MathF.Abs(prevRel) >= 1f && Math.Sign(relYaw) != Math.Sign(prevRel))
                    {
                        _lastRejectReason = "Keep holding toward the left edge";
                        return false;
                    }
                }
                break;
            }
            case "Right":
            {
                float thresh = _inHold ? EdgeYawExitDeg : EdgeYawEnterDeg;
                if (MathF.Abs(relYaw) < thresh)
                {
                    _lastRejectReason = "Glance or turn slightly toward the right edge of your screen";
                    return false;
                }
                if (_leftYawSign != 0 && Math.Sign(relYaw) == _leftYawSign)
                {
                    _lastRejectReason = "Look toward the opposite (right) edge of your screen";
                    return false;
                }
                break;
            }
            case "Up":
            {
                float thresh = _inHold ? UpPitchExitDeg : UpPitchEnterDeg;
                if (relPitch < thresh)
                {
                    _lastRejectReason = "Tilt or glance slightly up toward the top edge of your screen";
                    return false;
                }
                break;
            }
            case "Down":
            {
                float thresh = _inHold ? DownPitchExitDeg : DownPitchEnterDeg;
                if (-relPitch < thresh)
                {
                    _lastRejectReason = "Glance slightly down toward the bottom edge of your screen";
                    return false;
                }
                break;
            }
            case "Keyboard":
            {
                float pitchDrop = -relPitch; // positive when looking downward below neutral
                float thresh = _inHold ? KeyboardExitDropDeg : KeyboardEnterDropDeg;
                if (pitchDrop < thresh)
                {
                    _lastRejectReason = "Look down toward your keyboard";
                    return false;
                }
                break;
            }
        }

        if (!_inHold)
        {
            _inHold = true;
            _holdStartTicks = timestampTicks;
        }
        _jitterMisses = 0;
        _lastHoldSample = sample;
        _lastRejectReason = null;
        GetBucket(step)?.Add(sample);
        return true;
    }

    private void RecordJitterMiss(bool resetIfExceeded)
    {
        if (!_inHold) return;
        _jitterMisses++;
        if (resetIfExceeded && _jitterMisses > MaxJitterMisses)
        {
            _inHold = false;
            _jitterMisses = 0;
            _holdStartTicks = 0;
            _lastHoldSample = null;
            GetBucket(_activeStep ?? string.Empty)?.Clear();
        }
    }

    private static int ComputeMedianSign(List<CalibrationBuilder.PoseSample> samples, float neutralYaw)
    {
        if (samples.Count == 0) return 0;
        var vals = new List<float>(samples.Count);
        foreach (var s in samples)
            vals.Add(s.Yaw - neutralYaw);
        vals.Sort();
        float med = vals[vals.Count / 2];
        return MathF.Abs(med) >= 1f ? Math.Sign(med) : 0;
    }

    private string DescribeLiveStatus(string step, Observation obs, bool validPose, float quality)
    {
        string? common = DescribeCommonIssue(obs, validPose, quality);
        if (common != null) return common;

        if (!_inHold && !string.IsNullOrEmpty(_lastRejectReason))
            return _lastRejectReason;

        if (step == "Keyboard")
        {
            return _inHold
                ? "Looking down detected — hold steady briefly"
                : "Look down toward your keyboard";
        }

        if (step == "Neutral")
        {
            return _inHold
                ? "Hold steady at the center of your screen"
                : "Look naturally at the center of your screen";
        }

        return _inHold
            ? "Edge detected — keep holding briefly"
            : step switch
            {
                "Left" => "Glance or turn slightly toward the left edge of your screen",
                "Right" => "Glance or turn slightly toward the right edge of your screen",
                "Up" => "Tilt or glance slightly toward the top edge of your screen",
                "Down" => "Glance slightly down toward the bottom edge of your screen",
                _ => "Hold your gaze steady",
            };
    }

    private static string? DescribeCommonIssue(Observation obs, bool validPose, float quality)
    {
        if (obs.Faces.Count == 0)
            return obs.Quality.IsValid && obs.Quality.Brightness < 0.08f
                ? "Too dark — turn on a light or open your camera shutter"
                : "Face not visible, move into frame";

        if (obs.Faces.Count > 1)
            return "More than one face in frame — please ensure you are alone";

        if (obs.Quality.IsValid && quality < MinGoodQuality)
            return obs.Quality.Brightness < 0.14f
                ? "Too dark — increase room light"
                : "Image blurry — sit slightly steadier";

        if (!validPose)
            return "Face not clearly visible, look toward the screen";

        return null;
    }

    private string BuildTimeoutReason(string step)
    {
        if (_tooDarkFrames >= _noFaceFrames && _tooDarkFrames >= _multiFaceFrames && _tooDarkFrames > 2)
            return "Too dark";
        if (_multiFaceFrames > _noFaceFrames && _multiFaceFrames > 1)
            return "More than one face";
        if (_noFaceFrames > 2)
            return "Face not visible";
        if (!string.IsNullOrEmpty(_lastRejectReason))
            return _lastRejectReason;
        if (step == "Keyboard")
            return "Looking down toward your keyboard wasn't held long enough";
        return "Not enough steady frames were captured";
    }

    public CalibrationProfile BuildProfile(string? cameraId, int width, int height) =>
        CalibrationBuilder.Build(
            cameraId,
            width,
            height,
            _neutral,
            _left,
            _right,
            _up,
            _down,
            _keyboard,
            !_keyboardSkipped,
            _boxes,
            _qualities);

    private List<CalibrationBuilder.PoseSample>? GetBucket(string step) => step switch
    {
        "Neutral" => _neutral,
        "Left" => _left,
        "Right" => _right,
        "Up" => _up,
        "Down" => _down,
        "Keyboard" => _keyboard,
        _ => null,
    };

    private static int GetTargetCount(string step) => step switch
    {
        "Neutral" => 10,
        "Left" or "Right" or "Up" or "Down" => 6,
        "Keyboard" => 8,
        _ => 1,
    };

    private void ResetIssueCounters()
    {
        _noFaceFrames = 0;
        _tooDarkFrames = 0;
        _multiFaceFrames = 0;
        _badPoseFrames = 0;
    }

    private static CalibrationStepFeedback MakeFeedback(
        string step, CalibrationStepState state, float progress, int goodFrames, int targetFrames,
        string statusText, Observation obs, FaceObservation? primaryFace,
        bool validPose, float yaw, float pitch, float quality) =>
        new(
            step, state, progress, goodFrames, targetFrames,
            IsSkippableStep(step), statusText,
            yaw, pitch, validPose ? quality : obs.Quality.Overall, obs.Faces.Count,
            primaryFace?.Box.X ?? 0f, primaryFace?.Box.Y ?? 0f,
            primaryFace?.Box.Width ?? 0f, primaryFace?.Box.Height ?? 0f);
}
