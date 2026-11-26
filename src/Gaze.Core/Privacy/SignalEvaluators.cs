using Gaze.Core.Config;
using Gaze.Core.Observations;

namespace Gaze.Core.Privacy;

/// <summary>
/// Aggregates stateful signal evaluators with hysteresis and dwell timers (§9.1).
/// Pure and deterministic — all time comes from passed monotonic millisecond timestamps.
/// </summary>
public sealed class SignalEvaluatorPipeline
{
    private readonly PrimaryPresenceEvaluator _presence = new();
    private readonly FacingEvaluator _facing = new();
    private readonly SecondaryPersonEvaluator _secondary = new();
    private readonly QualityEvaluator _quality = new();

    private VisionHealth _visionHealth = VisionHealth.Unknown;
    private CameraUnavailableReason _cameraReason = CameraUnavailableReason.Unknown;
    private long _lastObsTicks;
    private long _lastEvaluatedTicks;

    public SignalSnapshot CurrentSnapshot => new(
        _presence.State,
        _facing.State,
        _secondary.State,
        _quality.State,
        _visionHealth,
        _cameraReason,
        _lastObsTicks,
        _lastEvaluatedTicks);

    /// <summary>Reset all evaluators (e.g., on Disable, Pause, or Suspend).</summary>
    public void Reset()
    {
        _presence.Reset();
        _facing.Reset();
        _secondary.Reset();
        _quality.Reset();
        _visionHealth = VisionHealth.Unknown;
        _cameraReason = CameraUnavailableReason.Unknown;
        _lastObsTicks = 0;
        _lastEvaluatedTicks = 0;
    }

    public SignalSnapshot OnVisionHealth(VisionHealth health, CameraUnavailableReason reason, long nowTicks)
    {
        _visionHealth = health;
        _cameraReason = reason;
        _lastEvaluatedTicks = nowTicks;
        return CurrentSnapshot;
    }

    public SignalSnapshot OnObservation(
        Observation obs,
        long nowTicks,
        GazeSettings settings,
        CalibrationProfile? calibration)
    {
        long obsMs = IClock.TicksToMs(obs.TimestampTicks);
        long nowMs = IClock.TicksToMs(nowTicks);

        // Freshness check: stale observations must not move evaluators toward clear/good (§9.5, I9)
        if (nowMs - obsMs > settings.Sensitivity.MaxObservationAgeMs)
        {
            _lastEvaluatedTicks = nowTicks;
            return CurrentSnapshot;
        }

        _lastObsTicks = obs.TimestampTicks;
        _lastEvaluatedTicks = nowTicks;

        // Camera state reported inside observation maps to VisionHealth if unhealthy
        if (obs.CameraState is CameraState.Lost or CameraState.Denied or CameraState.Busy)
        {
            _visionHealth = VisionHealth.Unavailable;
            _cameraReason = obs.CameraState switch
            {
                CameraState.Denied => CameraUnavailableReason.Denied,
                CameraState.Busy => CameraUnavailableReason.Busy,
                _ => CameraUnavailableReason.Lost,
            };
        }
        else if (obs.CameraState == CameraState.Streaming || obs.CameraState == CameraState.Degraded)
        {
            _visionHealth = VisionHealth.Ok;
            _cameraReason = CameraUnavailableReason.Unknown;
        }

        _quality.Evaluate(obs.Quality, nowMs);
        _presence.Evaluate(obs, _quality.State, nowMs, settings);
        _facing.Evaluate(obs, _presence.State, _quality.State, nowMs, settings, calibration);
        _secondary.Evaluate(obs, _quality.State, nowMs, settings);

        return CurrentSnapshot;
    }

    public SignalSnapshot OnTick(long nowTicks, GazeSettings settings)
    {
        long nowMs = IClock.TicksToMs(nowTicks);
        _lastEvaluatedTicks = nowTicks;
        _presence.OnTick(nowMs, settings);
        _facing.OnTick(nowMs, settings);
        SecondaryPersonEvaluator.OnTick(nowMs, settings);
        return CurrentSnapshot;
    }
}

internal sealed class QualityEvaluator
{
    private const float GoodToDegradedThreshold = 0.45f;
    private const float DegradedToGoodThreshold = 0.55f;
    private const float ToBadThreshold = 0.25f;
    private const float FromBadThreshold = 0.35f;

    public QualityLevel State { get; private set; } = QualityLevel.Unknown;

    public void Reset() => State = QualityLevel.Unknown;

    public void Evaluate(QualityMeasures q, long nowMs)
    {
        if (!q.IsValid)
        {
            State = QualityLevel.Bad;
            return;
        }

        float s = q.Overall;
        State = State switch
        {
            QualityLevel.Unknown => s >= DegradedToGoodThreshold ? QualityLevel.Good
                : s < ToBadThreshold ? QualityLevel.Bad
                : QualityLevel.Degraded,

            QualityLevel.Good => s < ToBadThreshold ? QualityLevel.Bad
                : s < GoodToDegradedThreshold ? QualityLevel.Degraded
                : QualityLevel.Good,

            QualityLevel.Degraded => s < ToBadThreshold ? QualityLevel.Bad
                : s >= DegradedToGoodThreshold ? QualityLevel.Good
                : QualityLevel.Degraded,

            QualityLevel.Bad => s >= DegradedToGoodThreshold ? QualityLevel.Good
                : s >= FromBadThreshold ? QualityLevel.Degraded
                : QualityLevel.Bad,

            _ => QualityLevel.Bad,
        };
    }
}

internal sealed class PrimaryPresenceEvaluator
{
    private long _absentCandidateSinceMs;
    private bool _timingAbsent;

    public PrimaryPresence State { get; private set; } = PrimaryPresence.Unknown;

    public void Reset()
    {
        State = PrimaryPresence.Unknown;
        _timingAbsent = false;
        _absentCandidateSinceMs = 0;
    }

    public void Evaluate(Observation obs, QualityLevel quality, long nowMs, GazeSettings settings)
    {
        bool hasPrimary = obs.Primary != null || obs.Faces.Any(f => f.IsPrimary);

        if (hasPrimary)
        {
            _timingAbsent = false;
            State = PrimaryPresence.Present;
            return;
        }

        // If frame quality itself is Bad (e.g., shutter closed, total darkness), do NOT claim Absent;
        // QualityEvaluator will raise DetectionUnreliable instead (§7.8).
        if (quality == QualityLevel.Bad)
        {
            _timingAbsent = false;
            return;
        }

        if (!_timingAbsent)
        {
            _timingAbsent = true;
            _absentCandidateSinceMs = nowMs;
        }

        UpdateTimer(nowMs, settings);
    }

    public void OnTick(long nowMs, GazeSettings settings)
    {
        if (_timingAbsent)
            UpdateTimer(nowMs, settings);
    }

    private void UpdateTimer(long nowMs, GazeSettings settings)
    {
        if (!settings.Protection.Absence)
        {
            // Even if absence protection is disabled, track presence status accurately as AbsentCandidate/Present?
            // Keeping Unknown/AbsentCandidate without confirming Absent prevents false protection,
            // while ComputeReasons also checks Protection.Absence.
        }

        long elapsed = nowMs - _absentCandidateSinceMs;
        State = elapsed >= settings.Sensitivity.AbsentDelayMs
            ? PrimaryPresence.Absent
            : PrimaryPresence.AbsentCandidate;
    }
}

internal sealed class FacingEvaluator
{
    private long _awayCandidateSinceMs;
    private bool _timingAway;
    private long _eyesClosedSinceMs;
    private bool _eyesClosed;
    private long _gazeAwaySinceMs;
    private bool _gazeAway;

    public FacingState State { get; private set; } = FacingState.Unknown;

    public void Reset()
    {
        State = FacingState.Unknown;
        _timingAway = false;
        _eyesClosed = false;
        _gazeAway = false;
    }

    public void Evaluate(
        Observation obs,
        PrimaryPresence presence,
        QualityLevel quality,
        long nowMs,
        GazeSettings settings,
        CalibrationProfile? calibration)
    {
        if (presence != PrimaryPresence.Present || obs.Primary is null)
        {
            _eyesClosed = false;
            _gazeAway = false;
            if (presence == PrimaryPresence.Absent)
            {
                _timingAway = false;
                State = FacingState.Unknown;
                return;
            }

            if (presence == PrimaryPresence.AbsentCandidate)
            {
                // Keep ongoing away countdown running across brief YuNet profile dropouts in decent lighting;
                // only clear to Unknown when the user wasn't already turning away.
                if (quality != QualityLevel.Bad && _timingAway)
                {
                    UpdateTimer(nowMs, settings);
                    return;
                }

                _timingAway = false;
                State = FacingState.Unknown;
                return;
            }

            // Primary head track is present (YuNet sees a turned/profile head or tracker coasts),
            // but landmarks could not resolve (obs.Primary is null). In acceptable lighting,
            // advance away countdown from Facing/AwayCandidate instead of wiping _timingAway to false.
            if (quality != QualityLevel.Bad && (_timingAway || State == FacingState.Facing))
            {
                if (!_timingAway)
                {
                    _timingAway = true;
                    _awayCandidateSinceMs = nowMs;
                }
                UpdateTimer(nowMs, settings);
            }
            return;
        }

        if (quality == QualityLevel.Bad)
        {
            // Bad frame quality is handled by PrivacyStateMachine via DetectionUnreliable fail-safe (§7.6).
            return;
        }

        if (!obs.Primary.Pose.IsValid || obs.Primary.Pose.Confidence < 0.3f)
        {
            // Weak landmark confidence in decent lighting (e.g. steep profile turn or rapid turn blur):
            // never reset an ongoing away countdown, and begin countdown if previously Facing.
            if (_timingAway || State == FacingState.Facing)
            {
                if (!_timingAway)
                {
                    _timingAway = true;
                    _awayCandidateSinceMs = nowMs;
                }
                UpdateTimer(nowMs, settings);
            }
            return;
        }

        // Blink / short eye-closure ignore (§2.3 FR-AWY-04, §7.6)
        var eyes = obs.Primary.Eyes;
        if (eyes.IsValid && eyes.Confidence >= 0.4f)
        {
            bool closedNow = eyes.EarLeft < 0.18f && eyes.EarRight < 0.18f;
            if (closedNow)
            {
                if (!_eyesClosed)
                {
                    _eyesClosed = true;
                    _eyesClosedSinceMs = nowMs;
                }
                if (nowMs - _eyesClosedSinceMs < settings.Sensitivity.BlinkIgnoreMs)
                {
                    // During a blink, preserve Facing is currently Facing and do not advance away timer
                    return;
                }
            }
            else
            {
                _eyesClosed = false;
            }
        }

        // Head pose check with calibrated envelope + hysteresis (§7.6)
        bool isHeadTurnAway = EvaluateHeadPose(obs.Primary.Pose, settings, calibration);

        // Optional Gaze assist/strict (§7.6)
        bool isGazeAway = false;
        if (settings.Protection.GazeMode != GazeMode.Off && eyes.IsValid && eyes.Confidence >= 0.5f && !_eyesClosed)
        {
            float gazeThreshold = settings.Protection.GazeMode == GazeMode.Strict ? 0.42f : 0.58f;
            bool gazeOff = MathF.Abs(eyes.IrisOffsetX) > gazeThreshold || eyes.IrisOffsetY > gazeThreshold;
            if (gazeOff)
            {
                if (!_gazeAway) { _gazeAway = true; _gazeAwaySinceMs = nowMs; }
                isGazeAway = (nowMs - _gazeAwaySinceMs) >= 500;
            }
            else
            {
                _gazeAway = false;
            }
        }

        bool awayNow =
            (settings.Protection.HeadTurn && isHeadTurnAway) ||
            (settings.Protection.LookAway && isGazeAway);

        if (!awayNow)
        {
            _timingAway = false;
            State = FacingState.Facing;
            return;
        }

        if (!_timingAway)
        {
            _timingAway = true;
            _awayCandidateSinceMs = nowMs;
        }

        UpdateTimer(nowMs, settings);
    }

    public void OnTick(long nowMs, GazeSettings settings)
    {
        if (_timingAway)
            UpdateTimer(nowMs, settings);
    }

    private void UpdateTimer(long nowMs, GazeSettings settings)
    {
        long elapsed = nowMs - _awayCandidateSinceMs;
        State = elapsed >= settings.Sensitivity.LookAwayDelayMs
            ? FacingState.Away
            : FacingState.AwayCandidate;
    }

    private bool EvaluateHeadPose(HeadPose pose, GazeSettings settings, CalibrationProfile? cal)
    {
        // Default uncalibrated envelope centered at 0°
        float yawMin = cal is { IsValid: true } ? cal.Envelope.YawMin : -20f;
        float yawMax = cal is { IsValid: true } ? cal.Envelope.YawMax : 20f;
        float pitchMin = cal is { IsValid: true } ? cal.Envelope.PitchMin : -15f; // negative = looking down
        float pitchMax = cal is { IsValid: true } ? cal.Envelope.PitchMax : 15f;  // positive = looking up

        // Hysteresis: enter uses larger margin; exit uses tighter margin (§7.6, §9.7)
        bool currentlyAway = State is FacingState.Away or FacingState.AwayCandidate;
        float margin = currentlyAway
            ? settings.Sensitivity.HeadTurnExitMarginDeg
            : settings.Sensitivity.HeadTurnEnterMarginDeg;

        float downTol = cal is { IsValid: true, KeyboardCalibrated: false }
            ? 0f
            : settings.Sensitivity.PitchDownToleranceDeg;

        bool outYaw = pose.Yaw < (yawMin - margin) || pose.Yaw > (yawMax + margin);
        bool outPitch = pose.Pitch < (pitchMin - downTol - margin) || pose.Pitch > (pitchMax + margin);

        return outYaw || outPitch;
    }
}

internal sealed class SecondaryPersonEvaluator
{
    private readonly Queue<bool> _window = new();
    private long _clearStartMs;
    private bool _clearing;

    public SecondaryState State { get; private set; } = SecondaryState.None;

    public void Reset()
    {
        _window.Clear();
        _clearing = false;
        _clearStartMs = 0;
        State = SecondaryState.None;
    }

    public void Evaluate(Observation obs, QualityLevel quality, long nowMs, GazeSettings settings)
    {
        var secCfg = settings.Sensitivity.Secondary;
        float minSizeFrac = secCfg.DetectionRange switch
        {
            DetectionRange.Near => 0.14f,
            DetectionRange.Far => 0.04f,
            _ => 0.08f,
        };

        bool secondaryDetected = false;
        foreach (var f in obs.Faces)
        {
            if (f.IsPrimary) continue;
            if (f.Score < secCfg.MinScore) continue;
            if (f.SizeFrac < minSizeFrac) continue;
            if (IsInIgnoreZone(f.Box, settings.IgnoreZones)) continue;

            secondaryDetected = true;
            break;
        }

        // Sliding window of ConfirmN inferences
        int maxN = Math.Max(1, secCfg.ConfirmN);
        _window.Enqueue(secondaryDetected);
        while (_window.Count > maxN)
            _window.Dequeue();

        int hits = 0;
        foreach (bool h in _window)
            if (h) hits++;

        switch (State)
        {
            case SecondaryState.None:
                if (secondaryDetected)
                {
                    State = hits >= secCfg.ConfirmK ? SecondaryState.Confirmed : SecondaryState.Suspected;
                    _clearing = false;
                }
                break;

            case SecondaryState.Suspected:
                if (hits >= secCfg.ConfirmK)
                {
                    State = SecondaryState.Confirmed;
                    _clearing = false;
                }
                else if (hits == 0)
                {
                    // Phantom single-frame detection expired without confirming (S-06)
                    State = SecondaryState.None;
                }
                break;

            case SecondaryState.Confirmed:
                // Cannot move toward clearing unless fresh frame has GOOD quality and zero secondary faces (§7.5)
                if (!secondaryDetected && quality == QualityLevel.Good)
                {
                    State = SecondaryState.ClearingCandidate;
                    _clearing = true;
                    _clearStartMs = nowMs;
                    if (secCfg.ClearMs <= 0)
                    {
                        State = SecondaryState.None;
                        _clearing = false;
                    }
                }
                break;

            case SecondaryState.ClearingCandidate:
                if (secondaryDetected)
                {
                    // Re-appeared while clearing → immediately back to Confirmed
                    State = SecondaryState.Confirmed;
                    _clearing = false;
                }
                else if (quality != QualityLevel.Good)
                {
                    // Occlusion/degraded quality during clear → pause/hold protection (§7.5)
                    State = SecondaryState.Confirmed;
                    _clearing = false;
                }
                else if (_clearing && (nowMs - _clearStartMs) >= secCfg.ClearMs)
                {
                    State = SecondaryState.None;
                    _clearing = false;
                }
                break;
        }
    }

    public static void OnTick(long nowMs, GazeSettings settings)
    {
        // Note: per §7.5, clearing requires fresh good-quality frames, NOT passive wall-clock ticks alone!
        // However if observations arrive at 3-4 Hz, Evaluate() checks elapsed time on fresh good-quality frames.
        // We intentionally do NOT clear on ticks without fresh observations (I9).
        _ = nowMs;
        _ = settings;
    }

    private static bool IsInIgnoreZone(NormalizedRect box, List<IgnoreZone> zones)
    {
        float cx = box.CenterX;
        float cy = box.CenterY;
        for (int i = 0; i < zones.Count; i++)
        {
            var z = zones[i];
            if (cx >= z.X && cx <= z.X + z.Width && cy >= z.Y && cy <= z.Y + z.Height)
                return true;
        }
        return false;
    }
}
