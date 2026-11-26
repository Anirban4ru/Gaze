using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Core.Privacy;
using Gaze.Testing;

namespace Gaze.Core.Tests;

/// <summary>
/// Property-based tests verifying invariants I1..I10 (§9.6) over random event/time sequences.
/// 1000 runs x 110 random steps = 110,000+ randomized transitions (>= 10^5 per §15 M7).
/// </summary>
public class PrivacyPropertyTests
{
    public enum FuzzAction
    {
        Advance50Ms, Advance400Ms, Advance1600Ms,
        ObsPresentFacing, ObsLookAway, ObsAbsent, ObsSecondary, ObsBadQuality, ObsStale,
        VisionOk, VisionLost, VisionStalled,
        Enable, Disable, Pause5Min, Resume,
        ManualOn, ManualOff, EmergencyReveal,
        Lock, Unlock, DisplayChange, RevealCompleted,
    }

    [Property(MaxTest = 1000)]
    public void AllTenInvariantsHold_OverRandomEventSequences(uint seed)
    {
        var rng = new Random((int)seed);
        var clock = new FakeClock(1_000_000);
        var cloneClock = new FakeClock(1_000_000);
        var cfg = new GazeSettings();
        var cal = new CalibrationProfile
        {
            IsValid = true,
            Envelope = new ViewingEnvelope { YawMin = -20, YawMax = 20, PitchMin = -15, PitchMax = 15 },
        };
        var sm = new PrivacyStateMachine(clock, cfg, cal);
        var smClone = new PrivacyStateMachine(cloneClock, cfg, cal);

        bool overlayShown = false;
        long seq = 0;

        for (int step = 0; step < 110; step++)
        {
            var action = (FuzzAction)rng.Next(0, Enum.GetValues<FuzzAction>().Length);
            PrivacyEvent evt = BuildEvent(action, clock, ref seq);

            // Sync clone clock BEFORE building clone event so timestamps match identically (I7)
            long delta = clock.MonotonicTicks - cloneClock.MonotonicTicks;
            if (delta > 0) cloneClock.AdvanceMs(IClock.TicksToMs(delta));
            PrivacyEvent cloneEvt = BuildEventFromTicks(action, cloneClock, seq);

            var prevState = sm.CurrentState;
            var fx = sm.Process(evt);
            var fxClone = smClone.Process(cloneEvt);

            // I7: Determinism
            sm.CurrentState.Should().Be(smClone.CurrentState, $"I7 determinism state at step {step} action {action}");
            fx.Count.Should().Be(fxClone.Count, $"I7 determinism effects at step {step} action {action}");

            // I8: ShowCoverEffect index < all UI/log effects in the same transition
            int coverIdx = -1;
            int firstUiOrLogIdx = int.MaxValue;
            for (int i = 0; i < fx.Count; i++)
            {
                if (fx[i] is ShowCoverEffect && coverIdx < 0) coverIdx = i;
                if (fx[i] is UpdateTrayEffect or UpdateUiEffect or LogEffect && i < firstUiOrLogIdx)
                    firstUiOrLogIdx = i;
            }
            if (coverIdx >= 0)
                coverIdx.Should().BeLessThan(firstUiOrLogIdx, $"I8 cover-before-UI at step {step} action {action}");

            // I10: No transition emits HideOverlay while Manual is still a reason
            bool hasHide = fx.Any(e => e is HideOverlayEffect);
            if (hasHide)
                sm.CurrentReasons.HasFlag(PrivacyReason.Manual).Should().BeFalse($"I10 hide while Manual at step {step}");

            // Track overlay visibility from effects
            bool wasOverlayShown = overlayShown;
            foreach (var e in fx)
            {
                if (e is ShowCoverEffect or AbortRevealEffect) overlayShown = true;
                else if (e is HideOverlayEffect) overlayShown = false;
            }

            // I2: Overlay leaves covered only via ReturningRevealing->HideOverlay, Pause, Disable, EmergencyReveal, Suspend, CalibrationInvalidated, or ManualOff->BeginReveal
            if (wasOverlayShown && !overlayShown)
            {
                bool allowedExit =
                    evt is PauseCommand or DisableMonitoringCommand or EmergencyRevealCommand or
                        SessionLockedEvent or SuspendEvent or DisplayOffEvent or CalibrationInvalidatedEvent ||
                    (prevState == PrivacyState.ReturningRevealing && evt is RevealCompletedEvent) ||
                    (prevState is PrivacyState.Disabled or PrivacyState.Paused && evt is RevealCompletedEvent) ||
                    (prevState == PrivacyState.ManualPrivacy && evt is ManualPrivacyOffCommand &&
                        sm.CurrentState is PrivacyState.Disabled or PrivacyState.Paused or PrivacyState.Suspended);
                allowedExit.Should().BeTrue($"I2 illegal overlay hide at step {step} prev={prevState} action={action}");
            }

            // I6: EmergencyReveal from ANY state hides the overlay and ends in Paused
            if (evt is EmergencyRevealCommand)
            {
                overlayShown.Should().BeFalse($"I6 EmergencyReveal must hide overlay at step {step}");
                sm.CurrentState.Should().Be(PrivacyState.Paused, $"I6 EmergencyReveal state at step {step}");
            }

            // I4: ManualPrivacy exits only on explicit ManualOff, EmergencyReveal, or DisableMonitoring
            if (prevState == PrivacyState.ManualPrivacy && sm.CurrentState != PrivacyState.ManualPrivacy)
            {
                (evt is ManualPrivacyOffCommand or EmergencyRevealCommand or DisableMonitoringCommand)
                    .Should().BeTrue($"I4 ManualPrivacy exited via {action} at step {step}");
            }

            // I5: Never enter/remain in ReturningConfirming or ReturningRevealing while Secondary != None
            if (sm.CurrentState is PrivacyState.ReturningConfirming or PrivacyState.ReturningRevealing)
            {
                sm.CurrentSignals.Secondary.Should().Be(SecondaryState.None, $"I5 reveal while Secondary!=None at step {step}");
            }

            // I9: Stale observations must never trigger BeginReveal or HideOverlay
            if (action == FuzzAction.ObsStale)
            {
                fx.Should().NotContain(e => e is BeginRevealEffect || e is HideOverlayEffect,
                    $"I9 stale obs moved toward reveal at step {step}");
            }

            // I1: In PrivacyActive or ManualPrivacy, overlay MUST be shown
            if (sm.CurrentState is PrivacyState.PrivacyActive or PrivacyState.ManualPrivacy)
            {
                overlayShown.Should().BeTrue($"I1 covered state {sm.CurrentState} with overlay hidden at step {step}");
            }

            // I3: ReturningConfirming/Revealing -> PrivacyActive must show cover immediately
            if (prevState is PrivacyState.ReturningConfirming or PrivacyState.ReturningRevealing &&
                sm.CurrentState == PrivacyState.PrivacyActive)
            {
                overlayShown.Should().BeTrue($"I3 re-cover on reveal abort at step {step}");
                fx.Should().Contain(e => e is ShowCoverEffect, $"I3 ShowCover emitted on abort at step {step}");
            }
        }
    }

    private static PrivacyEvent BuildEvent(FuzzAction action, FakeClock clock, ref long seq)
    {
        switch (action)
        {
            case FuzzAction.Advance50Ms: clock.AdvanceMs(50); return new TickEvent(clock.MonotonicTicks);
            case FuzzAction.Advance400Ms: clock.AdvanceMs(400); return new TickEvent(clock.MonotonicTicks);
            case FuzzAction.Advance1600Ms: clock.AdvanceMs(1600); return new TickEvent(clock.MonotonicTicks);
            default:
                seq++;
                return BuildEventFromTicks(action, clock, seq);
        }
    }

    private static PrivacyEvent BuildEventFromTicks(FuzzAction action, FakeClock clock, long seq) => action switch
    {
        FuzzAction.Advance50Ms or FuzzAction.Advance400Ms or FuzzAction.Advance1600Ms => new TickEvent(clock.MonotonicTicks),
        FuzzAction.ObsPresentFacing => new ObservationEvent(ReplayObservationSource.MakePresentFacing(clock.MonotonicTicks, seq)),
        FuzzAction.ObsLookAway => new ObservationEvent(ReplayObservationSource.MakePresentFacing(clock.MonotonicTicks, seq, yaw: 45f)),
        FuzzAction.ObsAbsent => new ObservationEvent(new Observation
        {
            TimestampTicks = clock.MonotonicTicks, FrameSeq = seq, CameraState = CameraState.Streaming,
            Quality = new QualityMeasures { IsValid = true, Overall = 0.9f }, Faces = [],
        }),
        FuzzAction.ObsSecondary => new ObservationEvent(new Observation
        {
            TimestampTicks = clock.MonotonicTicks, FrameSeq = seq, CameraState = CameraState.Streaming,
            Quality = new QualityMeasures { IsValid = true, Overall = 0.9f },
            Faces = [
                new FaceObservation { TrackId = 1, IsPrimary = true, Score = 0.96f, SizeFrac = 0.3f },
                new FaceObservation { TrackId = 2, IsPrimary = false, Score = 0.85f, SizeFrac = 0.15f, Box = new NormalizedRect(0.8f, 0.2f, 0.1f, 0.15f) },
            ],
            Primary = new PrimaryObservation { Pose = new HeadPose { IsValid = true, Confidence = 0.9f } },
        }),
        FuzzAction.ObsBadQuality => new ObservationEvent(new Observation
        {
            TimestampTicks = clock.MonotonicTicks, FrameSeq = seq, CameraState = CameraState.Streaming,
            Quality = new QualityMeasures { IsValid = true, Overall = 0.05f }, Faces = [],
        }),
        FuzzAction.ObsStale => new ObservationEvent(
            ReplayObservationSource.MakePresentFacing(clock.MonotonicTicks - IClock.MsToTicks(5000), seq)),
        FuzzAction.VisionOk => new VisionHealthChangedEvent(VisionHealth.Ok),
        FuzzAction.VisionLost => new VisionHealthChangedEvent(VisionHealth.Unavailable, CameraUnavailableReason.Lost),
        FuzzAction.VisionStalled => new VisionHealthChangedEvent(VisionHealth.Stalled),
        FuzzAction.Enable => new EnableMonitoringCommand(),
        FuzzAction.Disable => new DisableMonitoringCommand(),
        FuzzAction.Pause5Min => new PauseCommand(TimeSpan.FromMinutes(5)),
        FuzzAction.Resume => new ResumeCommand(),
        FuzzAction.ManualOn => new ManualPrivacyOnCommand(),
        FuzzAction.ManualOff => new ManualPrivacyOffCommand(),
        FuzzAction.EmergencyReveal => new EmergencyRevealCommand(),
        FuzzAction.Lock => new SessionLockedEvent(),
        FuzzAction.Unlock => new SessionUnlockedEvent(),
        FuzzAction.DisplayChange => new DisplayConfigChangedEvent(),
        FuzzAction.RevealCompleted => new RevealCompletedEvent(),
        _ => new TickEvent(clock.MonotonicTicks),
    };
}
