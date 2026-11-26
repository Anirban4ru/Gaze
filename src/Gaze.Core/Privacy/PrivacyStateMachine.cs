using Gaze.Core.Config;
using Gaze.Core.Observations;

namespace Gaze.Core.Privacy;

/// <summary>
/// The Privacy State Machine (screen-privacy state engine §9).
/// Pure function: (State, Event, Config, Clock) → (State', Effects[]).
/// No I/O, no Windows types, no threads. Time injected via IClock.
/// </summary>
public sealed class PrivacyStateMachine
{
    private readonly IClock _clock;
    private readonly SignalEvaluatorPipeline _evaluators = new();

    private GazeSettings _config;
    private CalibrationProfile? _calibration;
    private PrivacyState _state = PrivacyState.Disabled;
    private PrivacyReason _reasons = PrivacyReason.None;
    private PrivacyState _returnTo = PrivacyState.Disabled;
    private long _stateEnteredMs;
    private long _protectedSinceMs;
    private long _returnConfirmStartMs;
    private long _pauseResumeAtMs;
    private long _badQualitySinceMs;
    private bool _timingBadQuality;
    private long _cameraUnavailableSinceMs;
    private bool _timingCameraUnavailable;
    private long _lastFreshObsMs;
    private bool _hasReceivedObsSinceInit;
    private bool _pauseIsIndefinite;
    private bool _initCoverFirst;
    private bool _manualRevealPending;
    private long _nowMs;

    public PrivacyStateMachine(IClock clock, GazeSettings config, CalibrationProfile? calibration = null)
    {
        _clock = clock;
        _config = config;
        _calibration = calibration;
        _nowMs = IClock.TicksToMs(_clock.MonotonicTicks);
        _stateEnteredMs = _nowMs;
    }

    public PrivacyState CurrentState => _state;
    public PrivacyReason CurrentReasons => _reasons;
    public SignalSnapshot CurrentSignals => _evaluators.CurrentSnapshot;

    public void UpdateConfig(GazeSettings config) => _config = config;
    public void UpdateCalibration(CalibrationProfile? calibration) => _calibration = calibration;

    /// <summary>
    /// Process an event and return all effects to apply.
    /// Effects are ordered per §9.4: ShowCover is always emitted FIRST when entering/maintaining protection.
    /// </summary>
    public IReadOnlyList<PrivacyEffect> Process(PrivacyEvent evt)
    {
        _nowMs = IClock.TicksToMs(_clock.MonotonicTicks);
        return evt switch
        {
            ObservationEvent obs => ProcessObservation(obs.Obs),
            VisionHealthChangedEvent vh => ProcessVisionHealth(vh.Health, vh.Reason),
            TickEvent tick => ProcessTick(tick.MonotonicTicks),
            EnableMonitoringCommand => ProcessEnableMonitoring(),
            DisableMonitoringCommand => ProcessDisableMonitoring(),
            PauseCommand p => ProcessPause(p.Duration),
            ResumeCommand => ProcessResume(),
            ManualPrivacyOnCommand => ProcessManualPrivacyOn(),
            ManualPrivacyOffCommand => ProcessManualPrivacyOff(),
            EmergencyRevealCommand => ProcessEmergencyReveal(),
            ConfigChangedEvent => ProcessConfigChanged(),
            CalibrationInvalidatedEvent => ProcessCalibrationInvalidated(),
            SessionLockedEvent => ProcessSuspend(),
            SessionUnlockedEvent => ProcessUnsuspend(),
            SuspendEvent => ProcessSuspend(),
            ResumeFromSuspendEvent => ProcessUnsuspend(),
            DisplayOffEvent => ProcessSuspend(),
            DisplayOnEvent => ProcessUnsuspend(),
            DisplayConfigChangedEvent => ProcessDisplayConfigChanged(),
            PowerSourceChangedEvent psc => ProcessPowerSourceChanged(psc.IsOnBattery),
            CoverShownEvent => [],
            FrostReadyEvent => [],
            RevealCompletedEvent => ProcessRevealCompleted(),
            OverlayFaultEvent fault => ProcessOverlayFault(fault.Kind),
            _ => [],
        };
    }

    private IReadOnlyList<PrivacyEffect> ProcessObservation(Observation obs)
    {
        long obsMs = IClock.TicksToMs(obs.TimestampTicks);
        long ageMs = _nowMs - obsMs;

        // Ignore stale or future-corrupted observations beyond max age (§9.5, I9)
        if (ageMs > _config.Sensitivity.MaxObservationAgeMs)
            return [];

        if (_state is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended)
            return [];

        _evaluators.OnObservation(obs, _clock.MonotonicTicks, _config, _calibration);
        _lastFreshObsMs = _nowMs;
        _hasReceivedObsSinceInit = true;

        if (_state == PrivacyState.ManualPrivacy)
            return [];

        return EvaluateSignals();
    }

    private IReadOnlyList<PrivacyEffect> ProcessVisionHealth(VisionHealth health, CameraUnavailableReason reason)
    {
        _evaluators.OnVisionHealth(health, reason, _clock.MonotonicTicks);

        if (_state is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended)
            return [];

        if (_state == PrivacyState.ManualPrivacy)
            return [];

        if (health is VisionHealth.Unavailable or VisionHealth.Stalled)
        {
            // T15: if currently revealing, abort immediately and re-cover
            if (_state == PrivacyState.ReturningRevealing)
            {
                _reasons |= PrivacyReason.CameraUnavailable;
                _protectedSinceMs = _nowMs;
                return Transition(PrivacyState.PrivacyActive, [
                    new AbortRevealEffect(),
                    new ShowCoverEffect(_reasons.TopReason()),
                    new RetryCameraEffect(),
                    new UpdateTrayEffect(PrivacyState.PrivacyActive, _reasons.TopReason()),
                    new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons),
                    new LogEffect($"Vision {health} during reveal; re-covered", LogSeverity.Warning),
                ]);
            }

            if (_state == PrivacyState.ReturningConfirming)
            {
                _reasons |= PrivacyReason.CameraUnavailable;
                return Transition(PrivacyState.PrivacyActive, [
                    new ShowCoverEffect(_reasons.TopReason()),
                    new RetryCameraEffect(),
                    new UpdateTrayEffect(PrivacyState.PrivacyActive, _reasons.TopReason()),
                    new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons),
                ]);
            }

            if (_state == PrivacyState.PrivacyActive)
            {
                _reasons |= PrivacyReason.CameraUnavailable;
                return [
                    new UpdateOverlayMessageEffect(_reasons.TopReason()),
                    new RetryCameraEffect(),
                    new UpdateTrayEffect(_state, _reasons.TopReason()),
                    new UpdateUiEffect(_state, _reasons),
                ];
            }

            // Start camera-unavailable grace timer unless ignore policy selected
            if (_config.FailSafe.CameraUnavailableAction == CameraUnavailableAction.Ignore)
                return [new UpdateUiEffect(_state, _reasons)];

            if (!_timingCameraUnavailable)
            {
                _timingCameraUnavailable = true;
                _cameraUnavailableSinceMs = _nowMs;
            }

            if (_initCoverFirst && _state == PrivacyState.Initializing)
            {
                _reasons |= PrivacyReason.CameraUnavailable;
                _protectedSinceMs = _nowMs;
                return Transition(PrivacyState.PrivacyActive, [
                    new ShowCoverEffect(_reasons.TopReason()),
                    new RetryCameraEffect(),
                    new UpdateTrayEffect(PrivacyState.PrivacyActive, _reasons.TopReason()),
                    new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons),
                ]);
            }

            if ((_nowMs - _cameraUnavailableSinceMs) >= _config.Sensitivity.CameraUnavailableGraceMs)
            {
                return ActivateProtection(PrivacyReason.CameraUnavailable);
            }

            return Transition(PrivacyState.CameraUnavailable, [
                new RetryCameraEffect(),
                new UpdateTrayEffect(PrivacyState.CameraUnavailable, PrivacyReason.CameraUnavailable),
                new UpdateUiEffect(PrivacyState.CameraUnavailable, PrivacyReason.None),
                new LogEffect($"Vision health={health} ({reason}); grace started", LogSeverity.Warning),
            ]);
        }

        if (health == VisionHealth.Ok)
        {
            _timingCameraUnavailable = false;
        }

        return EvaluateSignals();
    }

    private IReadOnlyList<PrivacyEffect> ProcessTick(long ticksNow)
    {
        _nowMs = IClock.TicksToMs(ticksNow);

        // T22: Auto-resume from timed pause
        if (_state == PrivacyState.Paused && !_pauseIsIndefinite && _nowMs >= _pauseResumeAtMs)
            return TransitionToInitializing(coverFirst: _config.System.ProtectOnResume);

        if (_state is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended or PrivacyState.ManualPrivacy)
            return [];

        // T03: Initialization timeout
        if (_state == PrivacyState.Initializing && (_nowMs - _stateEnteredMs) >= _config.Sensitivity.InitTimeoutMs)
        {
            if (_initCoverFirst)
                return ActivateProtection(PrivacyReason.CameraUnavailable);

            _timingCameraUnavailable = true;
            _cameraUnavailableSinceMs = _nowMs;
            return Transition(PrivacyState.CameraUnavailable, [
                new RetryCameraEffect(),
                new UpdateTrayEffect(PrivacyState.CameraUnavailable, PrivacyReason.CameraUnavailable),
                new UpdateUiEffect(PrivacyState.CameraUnavailable, PrivacyReason.None),
                new LogEffect("Initialization timed out", LogSeverity.Warning),
            ]);
        }

        // Advance evaluator dwell timers on tick
        _evaluators.OnTick(ticksNow, _config);

        // Staleness check (I9 / S-15): if no fresh observation for > MaxObservationAgeMs, treat quality as Bad
        if (_hasReceivedObsSinceInit && (_nowMs - _lastFreshObsMs) > _config.Sensitivity.MaxObservationAgeMs)
        {
            if (!_timingBadQuality)
            {
                _timingBadQuality = true;
                _badQualitySinceMs = _nowMs;
            }
        }

        // Return confirmation timer (T14)
        if (_state == PrivacyState.ReturningConfirming)
        {
            if (!CanReveal())
            {
                // T13: lost CanReveal during confirming — stay covered in PrivacyActive
                var currentReasons = ComputeConfirmedReasons();
                if (currentReasons != PrivacyReason.None)
                    _reasons = currentReasons;
                return Transition(PrivacyState.PrivacyActive, [
                    new ShowCoverEffect(_reasons.TopReason()),
                    new SetVisionModeEffect(VisionMode.Away),
                    new UpdateTrayEffect(PrivacyState.PrivacyActive, _reasons.TopReason()),
                    new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons),
                ]);
            }

            if ((_nowMs - _returnConfirmStartMs) >= _config.Sensitivity.ReturnConfirmMs)
            {
                // T14: continuously clear for returnConfirmMs → begin reveal
                return Transition(PrivacyState.ReturningRevealing, [
                    new BeginRevealEffect(),
                    new UpdateTrayEffect(PrivacyState.ReturningRevealing, PrivacyReason.None),
                    new UpdateUiEffect(PrivacyState.ReturningRevealing, PrivacyReason.None),
                ]);
            }
        }

        return EvaluateSignals();
    }

    private IReadOnlyList<PrivacyEffect> EvaluateSignals()
    {
        if (_state is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended or PrivacyState.ManualPrivacy)
            return [];

        var signals = _evaluators.CurrentSnapshot;

        // Track Bad quality dwell timer
        bool isStale = _hasReceivedObsSinceInit && (_nowMs - _lastFreshObsMs) > _config.Sensitivity.MaxObservationAgeMs;
        if (signals.Quality == QualityLevel.Bad || isStale)
        {
            if (!_timingBadQuality)
            {
                _timingBadQuality = true;
                _badQualitySinceMs = _nowMs;
            }
        }
        else
        {
            _timingBadQuality = false;
        }

        // Track CameraUnavailable grace timer
        if (signals.Vision is VisionHealth.Unavailable or VisionHealth.Stalled &&
            _config.FailSafe.CameraUnavailableAction != CameraUnavailableAction.Ignore)
        {
            if (!_timingCameraUnavailable)
            {
                _timingCameraUnavailable = true;
                _cameraUnavailableSinceMs = _nowMs;
            }
        }
        else if (signals.Vision == VisionHealth.Ok)
        {
            _timingCameraUnavailable = false;
        }

        var confirmedReasons = ComputeConfirmedReasons();

        // T15: Any adverse signal or lost CanReveal during reveal animation → immediate re-cover
        if (_state == PrivacyState.ReturningRevealing)
        {
            if (confirmedReasons != PrivacyReason.None || !CanReveal())
            {
                _reasons = confirmedReasons != PrivacyReason.None ? confirmedReasons : PrivacyReason.DetectionUnreliable;
                _protectedSinceMs = _nowMs;
                return Transition(PrivacyState.PrivacyActive, [
                    new AbortRevealEffect(),
                    new ShowCoverEffect(_reasons.TopReason()),
                    new SetVisionModeEffect(VisionMode.Away),
                    new UpdateTrayEffect(PrivacyState.PrivacyActive, _reasons.TopReason()),
                    new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons),
                    new LogEffect($"Reveal aborted: {_reasons}", LogSeverity.Information),
                ]);
            }
            return [];
        }

        // T10: Move to PrivacyActive if any adverse reason is confirmed
        if (confirmedReasons != PrivacyReason.None && _state != PrivacyState.PrivacyActive && _state != PrivacyState.ReturningConfirming)
        {
            return ActivateProtection(confirmedReasons);
        }

        // T11: Already covered in PrivacyActive — update reason set & message if non-empty
        if (_state == PrivacyState.PrivacyActive && confirmedReasons != PrivacyReason.None)
        {
            if (confirmedReasons != _reasons)
            {
                var prevTop = _reasons.TopReason();
                _reasons = confirmedReasons;
                var newTop = _reasons.TopReason();
                var fx = new List<PrivacyEffect>();
                if (newTop != prevTop)
                    fx.Add(new UpdateOverlayMessageEffect(newTop));
                fx.Add(new UpdateTrayEffect(PrivacyState.PrivacyActive, newTop));
                fx.Add(new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons));
                return fx;
            }
            return [];
        }

        // T12: PrivacyActive (or cover-first Initializing) → ReturningConfirming when CanReveal holds & MinProtect elapsed
        if ((_state == PrivacyState.PrivacyActive || (_state == PrivacyState.Initializing && _initCoverFirst)) &&
            confirmedReasons == PrivacyReason.None &&
            CanReveal() &&
            (_nowMs - _protectedSinceMs) >= _config.Sensitivity.MinProtectMs)
        {
            _returnConfirmStartMs = _nowMs;
            return Transition(PrivacyState.ReturningConfirming, [
                new SetVisionModeEffect(VisionMode.Alert),
                new UpdateTrayEffect(PrivacyState.ReturningConfirming, PrivacyReason.None),
                new UpdateUiEffect(PrivacyState.ReturningConfirming, PrivacyReason.None),
            ]);
        }

        // T13 inside ReturningConfirming if adverse reason appeared or CanReveal dropped
        if (_state == PrivacyState.ReturningConfirming && (confirmedReasons != PrivacyReason.None || !CanReveal()))
        {
            if (confirmedReasons != PrivacyReason.None)
                _reasons = confirmedReasons;
            return Transition(PrivacyState.PrivacyActive, [
                new ShowCoverEffect(_reasons.TopReason()),
                new SetVisionModeEffect(VisionMode.Away),
                new UpdateTrayEffect(PrivacyState.PrivacyActive, _reasons.TopReason()),
                new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons),
            ]);
        }

        // T02 (when !coverFirst) and T04-T09 pending state transitions
        if (_state is PrivacyState.Initializing or PrivacyState.UserPresent or PrivacyState.UserLookingAway or
            PrivacyState.UserAbsent or PrivacyState.SecondaryPersonDetected or
            PrivacyState.DetectionUnreliable or PrivacyState.CameraUnavailable)
        {
            if (_state == PrivacyState.Initializing && _initCoverFirst)
                return []; // cover-first must go through T12→T14→T16 reveal path

            var target = ComputePendingState(signals);
            if (target != _state)
            {
                var mode = target switch
                {
                    PrivacyState.SecondaryPersonDetected => VisionMode.Alert,
                    PrivacyState.UserLookingAway or PrivacyState.UserAbsent or PrivacyState.DetectionUnreliable => VisionMode.Active,
                    PrivacyState.UserPresent => VisionMode.Stable,
                    _ => VisionMode.Active,
                };
                return Transition(target, [
                    new SetVisionModeEffect(mode),
                    new UpdateTrayEffect(target, PrivacyReason.None),
                    new UpdateUiEffect(target, PrivacyReason.None),
                ]);
            }
        }

        return [];
    }

    private PrivacyReason ComputeConfirmedReasons()
    {
        var signals = _evaluators.CurrentSnapshot;
        var r = PrivacyReason.None;

        if (_config.Protection.SecondaryPerson && signals.Secondary == SecondaryState.Confirmed)
            r |= PrivacyReason.SecondaryPerson;

        if ((_config.Protection.LookAway || _config.Protection.HeadTurn) && signals.Facing == FacingState.Away)
            r |= PrivacyReason.LookAway;

        if (_config.Protection.Absence && signals.Presence == PrimaryPresence.Absent)
            r |= PrivacyReason.Absent;

        if (_timingBadQuality && (_nowMs - _badQualitySinceMs) >= _config.Sensitivity.UnreliableGraceMs)
            r |= PrivacyReason.DetectionUnreliable;

        if (_timingCameraUnavailable && (_nowMs - _cameraUnavailableSinceMs) >= _config.Sensitivity.CameraUnavailableGraceMs)
        {
            r |= PrivacyReason.CameraUnavailable;
            r &= ~PrivacyReason.DetectionUnreliable;
        }

        return r;
    }

    private bool CanReveal()
    {
        var signals = _evaluators.CurrentSnapshot;
        if (signals.Presence != PrimaryPresence.Present) return false;
        if (signals.Facing != FacingState.Facing) return false;
        if (signals.Secondary != SecondaryState.None) return false; // INV-5
        if (signals.Quality != QualityLevel.Good) return false;
        if (signals.Vision != VisionHealth.Ok) return false;
        if (_reasons.HasFlag(PrivacyReason.Manual)) return false; // I10
        if (_state is PrivacyState.Paused or PrivacyState.Disabled or PrivacyState.Suspended) return false;

        long obsAgeMs = _nowMs - IClock.TicksToMs(signals.ObservationTimestampTicks);
        if (signals.ObservationTimestampTicks <= 0 || obsAgeMs > _config.Sensitivity.MaxObservationAgeMs)
            return false;

        return true;
    }

    private PrivacyState ComputePendingState(SignalSnapshot signals)
    {
        if (signals.Secondary is SecondaryState.Suspected or SecondaryState.Confirmed)
            return PrivacyState.SecondaryPersonDetected;
        if (signals.Vision is VisionHealth.Unavailable or VisionHealth.Stalled &&
            _config.FailSafe.CameraUnavailableAction != CameraUnavailableAction.Ignore)
            return PrivacyState.CameraUnavailable;
        if (signals.Quality == QualityLevel.Bad)
            return PrivacyState.DetectionUnreliable;
        if (signals.Facing is FacingState.AwayCandidate or FacingState.Away &&
            (_config.Protection.LookAway || _config.Protection.HeadTurn))
            return PrivacyState.UserLookingAway;
        if (signals.Presence is PrimaryPresence.AbsentCandidate or PrimaryPresence.Absent &&
            _config.Protection.Absence)
            return PrivacyState.UserAbsent;
        if (signals.Vision == VisionHealth.Ok && signals.Presence == PrimaryPresence.Present &&
            signals.Facing == FacingState.Facing && signals.Secondary == SecondaryState.None)
            return PrivacyState.UserPresent;
        return _state;
    }

    private PrivacyEffect[] ActivateProtection(PrivacyReason reasons)
    {
        _reasons = reasons;
        _protectedSinceMs = _nowMs;
        var top = reasons.TopReason();

        // INV-4 / I8: ShowCoverEffect MUST be first effect (index 0)
        return Transition(PrivacyState.PrivacyActive, [
            new ShowCoverEffect(top),
            new SetVisionModeEffect(VisionMode.Away),
            new UpdateTrayEffect(PrivacyState.PrivacyActive, top),
            new UpdateUiEffect(PrivacyState.PrivacyActive, reasons),
            new LogEffect($"Privacy activated: {reasons}", LogSeverity.Information),
        ]);
    }

    private PrivacyEffect[] ProcessEnableMonitoring()
    {
        if (_state != PrivacyState.Disabled) return [];
        return TransitionToInitializing(coverFirst: false);
    }

    private PrivacyEffect[] TransitionToInitializing(bool coverFirst)
    {
        _initCoverFirst = coverFirst;
        _hasReceivedObsSinceInit = false;
        _timingBadQuality = false;
        _timingCameraUnavailable = false;
        _evaluators.Reset();

        var effects = new List<PrivacyEffect>();
        if (coverFirst)
        {
            _reasons = PrivacyReason.CameraUnavailable;
            _protectedSinceMs = _nowMs;
            effects.Add(new ShowCoverEffect(PrivacyReason.CameraUnavailable)); // cover-first INV-4
        }
        else
        {
            _reasons = PrivacyReason.None;
        }

        effects.AddRange([
            new StartVisionEffect(coverFirst),
            new SetVisionModeEffect(VisionMode.Init),
            new UpdateTrayEffect(PrivacyState.Initializing, coverFirst ? PrivacyReason.CameraUnavailable : PrivacyReason.None),
            new UpdateUiEffect(PrivacyState.Initializing, _reasons),
        ]);
        return TransitionList(PrivacyState.Initializing, effects);
    }

    private PrivacyEffect[] ProcessDisableMonitoring()
    {
        bool wasCovered = IsOverlayVisible() || (_state == PrivacyState.Initializing && _initCoverFirst);
        _reasons = PrivacyReason.None;
        _manualRevealPending = false;
        _evaluators.Reset();

        var effects = new List<PrivacyEffect> { new StopVisionEffect() };
        if (wasCovered)
            effects.Add(new HideOverlayEffect(Animated: true));
        effects.AddRange([
            new UpdateTrayEffect(PrivacyState.Disabled, PrivacyReason.None),
            new UpdateUiEffect(PrivacyState.Disabled, PrivacyReason.None),
        ]);
        return TransitionList(PrivacyState.Disabled, effects);
    }

    private PrivacyEffect[] ProcessPause(TimeSpan? duration)
    {
        // I4 / I10: Pause must not override ManualPrivacy
        if (_state == PrivacyState.ManualPrivacy) return [];

        if (_pauseIsIndefinite = duration == null)
            _pauseResumeAtMs = long.MaxValue;
        else
            _pauseResumeAtMs = _nowMs + (long)duration!.Value.TotalMilliseconds;

        bool wasCovered = IsOverlayVisible() || (_state == PrivacyState.Initializing && _initCoverFirst);
        _reasons = PrivacyReason.None;
        _evaluators.Reset();

        var effects = new List<PrivacyEffect> { new StopVisionEffect() };
        if (wasCovered)
            effects.Add(new HideOverlayEffect(Animated: true));
        effects.AddRange([
            new UpdateTrayEffect(PrivacyState.Paused, PrivacyReason.None),
            new UpdateUiEffect(PrivacyState.Paused, PrivacyReason.None),
        ]);
        return TransitionList(PrivacyState.Paused, effects);
    }

    private PrivacyEffect[] ProcessResume()
    {
        if (_state != PrivacyState.Paused) return [];
        return TransitionToInitializing(coverFirst: _config.System.ProtectOnResume);
    }

    private PrivacyEffect[] ProcessManualPrivacyOn()
    {
        if (_state == PrivacyState.ManualPrivacy) return [];
        _returnTo = _state;
        _reasons |= PrivacyReason.Manual;
        _manualRevealPending = false;
        _protectedSinceMs = _nowMs;

        // INV-4 / I8: ShowCover first
        return Transition(PrivacyState.ManualPrivacy, [
            new ShowCoverEffect(PrivacyReason.Manual),
            new UpdateTrayEffect(PrivacyState.ManualPrivacy, PrivacyReason.Manual),
            new UpdateUiEffect(PrivacyState.ManualPrivacy, _reasons),
        ]);
    }

    private PrivacyEffect[] ProcessManualPrivacyOff()
    {
        if (_state != PrivacyState.ManualPrivacy) return [];
        _reasons &= ~PrivacyReason.Manual;

        // T18: returning to Disabled/Paused — smooth reveal, no monitoring guard
        if (_returnTo is PrivacyState.Disabled or PrivacyState.Paused)
        {
            _manualRevealPending = true;
            return Transition(_returnTo, [
                new BeginRevealEffect(),
                new UpdateTrayEffect(_returnTo, PrivacyReason.None),
                new UpdateUiEffect(_returnTo, PrivacyReason.None),
            ]);
        }

        if (_returnTo == PrivacyState.Suspended)
        {
            return Transition(PrivacyState.Suspended, [
                new HideOverlayEffect(Animated: false),
                new UpdateTrayEffect(PrivacyState.Suspended, PrivacyReason.None),
                new UpdateUiEffect(PrivacyState.Suspended, PrivacyReason.None),
            ]);
        }

        // T19: monitoring active — obey reveal guard
        if (CanReveal())
        {
            _returnConfirmStartMs = _nowMs;
            return Transition(PrivacyState.ReturningConfirming, [
                new UpdateOverlayMessageEffect(PrivacyReason.None),
                new UpdateTrayEffect(PrivacyState.ReturningConfirming, PrivacyReason.None),
                new UpdateUiEffect(PrivacyState.ReturningConfirming, PrivacyReason.None),
            ]);
        }

        var remaining = ComputeConfirmedReasons();
        _reasons = remaining != PrivacyReason.None ? remaining : PrivacyReason.DetectionUnreliable;
        return Transition(PrivacyState.PrivacyActive, [
            new ShowCoverEffect(_reasons.TopReason()),
            new UpdateOverlayMessageEffect(_reasons.TopReason()),
            new UpdateTrayEffect(PrivacyState.PrivacyActive, _reasons.TopReason()),
            new UpdateUiEffect(PrivacyState.PrivacyActive, _reasons),
        ]);
    }

    private PrivacyEffect[] ProcessEmergencyReveal()
    {
        // T20 / I6: from ANY state → Paused + fast HideOverlay
        _pauseResumeAtMs = _nowMs + (long)TimeSpan.FromMinutes(_config.System.EmergencyPauseMinutes).TotalMilliseconds;
        _pauseIsIndefinite = false;
        _reasons = PrivacyReason.None;
        _manualRevealPending = false;
        _evaluators.Reset();

        return Transition(PrivacyState.Paused, [
            new HideOverlayEffect(Animated: false),
            new StopVisionEffect(),
            new UpdateTrayEffect(PrivacyState.Paused, PrivacyReason.None),
            new UpdateUiEffect(PrivacyState.Paused, PrivacyReason.None),
            new LogEffect("Emergency reveal executed", LogSeverity.Warning),
        ]);
    }

    private PrivacyEffect[] ProcessConfigChanged()
    {
        if (_state == PrivacyState.PrivacyActive)
        {
            var r = ComputeConfirmedReasons();
            if (r != PrivacyReason.None) _reasons = r;
        }
        return [
            new UpdateTrayEffect(_state, _reasons.TopReason()),
            new UpdateUiEffect(_state, _reasons),
        ];
    }

    private PrivacyEffect[] ProcessCalibrationInvalidated()
    {
        bool wasCovered = IsOverlayVisible() || (_state == PrivacyState.Initializing && _initCoverFirst);
        _reasons = PrivacyReason.None;
        _manualRevealPending = false;
        _evaluators.Reset();

        var effects = new List<PrivacyEffect> { new StopVisionEffect() };
        if (wasCovered && !_reasons.HasFlag(PrivacyReason.Manual))
            effects.Add(new HideOverlayEffect(Animated: false));
        effects.AddRange([
            new UpdateTrayEffect(PrivacyState.Disabled, PrivacyReason.None),
            new UpdateUiEffect(PrivacyState.Disabled, PrivacyReason.None),
            new LogEffect("Calibration invalidated; monitoring disabled", LogSeverity.Warning),
        ]);
        return TransitionList(PrivacyState.Disabled, effects);
    }

    private PrivacyEffect[] ProcessSuspend()
    {
        // T24: only from enabled states (not Disabled / Paused / ManualPrivacy)
        if (_state is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended or PrivacyState.ManualPrivacy)
            return [];

        _reasons = PrivacyReason.None;
        _evaluators.Reset();
        return Transition(PrivacyState.Suspended, [
            new HideOverlayEffect(Animated: false),
            new StopVisionEffect(),
            new UpdateTrayEffect(PrivacyState.Suspended, PrivacyReason.None),
            new UpdateUiEffect(PrivacyState.Suspended, PrivacyReason.None),
        ]);
    }

    private PrivacyEffect[] ProcessUnsuspend()
    {
        if (_state != PrivacyState.Suspended) return [];
        // T25: ALWAYS cover-first on resume/unlock
        return TransitionToInitializing(coverFirst: true);
    }

    private PrivacyEffect[] ProcessDisplayConfigChanged()
    {
        if (IsOverlayVisible() || (_state == PrivacyState.Initializing && _initCoverFirst))
            return [new ShowCoverEffect(_reasons.TopReason())];
        return [];
    }

    private PrivacyEffect[] ProcessPowerSourceChanged(bool isOnBattery)
    {
        if (_state is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended)
            return [];
        var mode = isOnBattery && _config.Performance.BatterySaver != BatterySaverMode.Off
            ? VisionMode.BatterySaver
            : VisionMode.Stable;
        return [new SetVisionModeEffect(mode)];
    }

    private PrivacyEffect[] ProcessRevealCompleted()
    {
        if (_manualRevealPending && _state is PrivacyState.Disabled or PrivacyState.Paused)
        {
            _manualRevealPending = false;
            return [new HideOverlayEffect(Animated: false)];
        }

        if (_state != PrivacyState.ReturningRevealing)
            return [];

        _reasons = PrivacyReason.None;
        _initCoverFirst = false;
        return Transition(PrivacyState.UserPresent, [
            new HideOverlayEffect(Animated: false),
            new SetVisionModeEffect(VisionMode.Stable),
            new UpdateTrayEffect(PrivacyState.UserPresent, PrivacyReason.None),
            new UpdateUiEffect(PrivacyState.UserPresent, PrivacyReason.None),
        ]);
    }

    private PrivacyEffect[] ProcessOverlayFault(OverlayFaultKind kind)
    {
        if (_state is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended)
            return [new LogEffect($"Overlay fault while inactive: {kind}", LogSeverity.Warning)];

        var top = _reasons != PrivacyReason.None ? _reasons.TopReason() : PrivacyReason.CameraUnavailable;
        if (kind == OverlayFaultKind.CoverWindowFailed &&
            _config.FailSafe.OnOverlayCannotCover == FailSafeAction.LockWorkstation)
        {
            return [
                new ShowCoverEffect(top),
                new LockWorkstationEffect("Overlay cover window creation failed"),
                new LogEffect($"Overlay fault escalated to lock: {kind}", LogSeverity.Error),
            ];
        }

        return [
            new ShowCoverEffect(top),
            new LogEffect($"Overlay fault fallback engaged: {kind}", LogSeverity.Error),
        ];
    }

    private bool IsOverlayVisible() =>
        _state is PrivacyState.PrivacyActive or PrivacyState.ManualPrivacy or
        PrivacyState.ReturningConfirming or PrivacyState.ReturningRevealing;

    private PrivacyEffect[] Transition(PrivacyState newState, params PrivacyEffect[] effects)
    {
        _state = newState;
        _stateEnteredMs = _nowMs;
        return effects;
    }

    private PrivacyEffect[] TransitionList(PrivacyState newState, List<PrivacyEffect> effects) =>
        Transition(newState, effects.ToArray());
}

