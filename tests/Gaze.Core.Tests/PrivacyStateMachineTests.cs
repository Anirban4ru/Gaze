using FluentAssertions;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Core.Privacy;
using Gaze.Testing;

namespace Gaze.Core.Tests;

public class PrivacyStateMachineTests
{
    private static (PrivacyStateMachine sm, FakeClock clock, GazeSettings cfg) CreateMachine(
        Action<GazeSettings>? customize = null)
    {
        var clock = new FakeClock(1_000_000);
        var cfg = new GazeSettings();
        customize?.Invoke(cfg);
        var cal = new CalibrationProfile
        {
            IsValid = true,
            Envelope = new ViewingEnvelope { YawMin = -20, YawMax = 20, PitchMin = -15, PitchMax = 15 },
        };
        return (new PrivacyStateMachine(clock, cfg, cal), clock, cfg);
    }

    private static Observation Obs(FakeClock clock,
        bool primary = true,
        float yaw = 0f,
        float pitch = 0f,
        float ear = 0.30f,
        float quality = 0.90f,
        bool secondary = false,
        float secondaryScore = 0.85f,
        float secondarySize = 0.15f,
        CameraState cam = CameraState.Streaming)
    {
        var faces = new List<FaceObservation>();
        if (primary)
        {
            faces.Add(new FaceObservation
            {
                TrackId = 1, IsPrimary = true, Score = 0.96f, SizeFrac = 0.32f,
                Box = new NormalizedRect(0.35f, 0.25f, 0.30f, 0.32f),
            });
        }
        if (secondary)
        {
            faces.Add(new FaceObservation
            {
                TrackId = 2, IsPrimary = false, Score = secondaryScore, SizeFrac = secondarySize,
                Box = new NormalizedRect(0.75f, 0.30f, 0.12f, secondarySize),
            });
        }
        return new Observation
        {
            TimestampTicks = clock.MonotonicTicks,
            FrameSeq = 1,
            CameraState = cam,
            Quality = new QualityMeasures { IsValid = true, Overall = quality, Brightness = 0.55f, Sharpness = 0.8f },
            Faces = faces,
            Primary = primary ? new PrimaryObservation
            {
                Pose = new HeadPose { IsValid = true, Yaw = yaw, Pitch = pitch, Roll = 0f, Confidence = 0.95f },
                Eyes = new EyeCues { IsValid = true, EarLeft = ear, EarRight = ear, Confidence = 0.9f },
            } : null,
            InferenceMs = 7.5f,
            Mode = VisionMode.Stable,
        };
    }

    private static void BringToUserPresent(PrivacyStateMachine sm, FakeClock clock)
    {
        sm.Process(new EnableMonitoringCommand());
        sm.CurrentState.Should().Be(PrivacyState.Initializing);
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Ok));
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock)));
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);
    }

    // ─── Required Scenarios S-01 .. S-16 (§9.8) ──────────────────────────────

    [Fact]
    public void S01_BriefGlanceAway_DoesNotActivateOverlay()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Turn head 45° away for 800ms (< 1500ms default lookAwayDelayMs)
        clock.AdvanceMs(100);
        var fx1 = sm.Process(new ObservationEvent(Obs(clock, yaw: 45f)));
        sm.CurrentState.Should().Be(PrivacyState.UserLookingAway);
        fx1.Should().NotContain(e => e is ShowCoverEffect);

        clock.AdvanceMs(800);
        sm.Process(new TickEvent(clock.MonotonicTicks)).Should().NotContain(e => e is ShowCoverEffect);

        // Look back before delay expires → returns to UserPresent
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);
    }

    [Fact]
    public void S02_SustainedLookAway_CoversAtDelay_AndRevealsAfterReturnConfirm()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 45f)));
        sm.CurrentState.Should().Be(PrivacyState.UserLookingAway);

        clock.AdvanceMs(1500);
        var fxCover = sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        sm.CurrentReasons.Should().HaveFlag(PrivacyReason.LookAway);
        fxCover[0].Should().BeOfType<ShowCoverEffect>().Which.Reason.Should().Be(PrivacyReason.LookAway);

        // Wait minProtectMs (800ms) and return facing screen
        clock.AdvanceMs(850);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);

        // Hold steady for returnConfirmMs (1000ms) across fresh observations
        for (int i = 0; i < 4; i++)
        {
            clock.AdvanceMs(250);
            sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        }
        var fxReveal = sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.ReturningRevealing);
        fxReveal.Should().Contain(e => e is BeginRevealEffect);

        var fxDone = sm.Process(new RevealCompletedEvent());
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);
        fxDone.Should().Contain(e => e is HideOverlayEffect);
    }

    [Fact]
    public void S03_JitteryHeadNearThreshold_HysteresisPreventsFlicker()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Envelope yawMax=20, enterMargin=10 (enters at >30), exitMargin=5 (exits at <=25).
        // Oscillating between 27° and 29° while Facing stays Facing (never triggers AwayCandidate)
        for (int i = 0; i < 10; i++)
        {
            clock.AdvanceMs(300);
            sm.Process(new ObservationEvent(Obs(clock, yaw: i % 2 == 0 ? 27f : 29f)));
            sm.CurrentState.Should().Be(PrivacyState.UserPresent);
        }

        // Cross > 30° and sustain 1500ms → PrivacyActive
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 32f)));
        clock.AdvanceMs(1550);
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        // Jitter at 27° (inside enter=30 but outside exit=25) → stays covered, does NOT enter ReturningConfirming!
        clock.AdvanceMs(900);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 27f)));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        // Return cleanly inside exit margin (<= 25°, e.g., 15°) → begins reveal confirmation
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 15f)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);
    }

    [Fact]
    public void S04_WalkAway_CoversAfterAbsentDelay_AndRevealsOnReturn()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, primary: false)));
        sm.CurrentState.Should().Be(PrivacyState.UserAbsent);

        clock.AdvanceMs(2500);
        var fx = sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        sm.CurrentReasons.Should().HaveFlag(PrivacyReason.Absent);
        fx[0].Should().BeOfType<ShowCoverEffect>().Which.Reason.Should().Be(PrivacyReason.Absent);

        // Return to seat after minProtectMs
        clock.AdvanceMs(900);
        sm.Process(new ObservationEvent(Obs(clock, primary: true)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);

        clock.AdvanceMs(500);
        sm.Process(new ObservationEvent(Obs(clock, primary: true)));
        clock.AdvanceMs(550);
        sm.Process(new ObservationEvent(Obs(clock, primary: true)));
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.ReturningRevealing);
    }

    [Fact]
    public void S05_SecondPerson_SuspectedToConfirmed_ThenClearIntervalBeforeReveal()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Sighting 1 → Suspected (not covered yet, VisionMode -> Alert)
        clock.AdvanceMs(100);
        var fx1 = sm.Process(new ObservationEvent(Obs(clock, secondary: true)));
        sm.CurrentState.Should().Be(PrivacyState.SecondaryPersonDetected);
        fx1.Should().Contain(e => e is SetVisionModeEffect && ((SetVisionModeEffect)e).Mode == VisionMode.Alert);

        // Sighting 2 → still Suspected (K=3 of 5)
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, secondary: true)));
        sm.CurrentState.Should().Be(PrivacyState.SecondaryPersonDetected);

        // Sighting 3 → Confirmed → ShowCover first!
        clock.AdvanceMs(100);
        var fx3 = sm.Process(new ObservationEvent(Obs(clock, secondary: true)));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        fx3[0].Should().BeOfType<ShowCoverEffect>().Which.Reason.Should().Be(PrivacyReason.SecondaryPerson);

        // Second person leaves → must hold good quality clear frames for 3000ms (secondaryClearMs)
        clock.AdvanceMs(900);
        sm.Process(new ObservationEvent(Obs(clock, secondary: false)));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        clock.AdvanceMs(2000); // only 2000ms (< 3000ms)
        sm.Process(new ObservationEvent(Obs(clock, secondary: false)));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        clock.AdvanceMs(1100); // now >= 3100ms clear on good quality frames
        sm.Process(new ObservationEvent(Obs(clock, secondary: false)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);
    }

    [Fact]
    public void S06_SingleFramePhantomFace_ExpiresWithoutCover()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        clock.AdvanceMs(100);
        var fx1 = sm.Process(new ObservationEvent(Obs(clock, secondary: true)));
        sm.CurrentState.Should().Be(PrivacyState.SecondaryPersonDetected);
        fx1.Should().NotContain(e => e is ShowCoverEffect);

        // 5 clean frames push the single phantom out of ConfirmN=5 sliding window
        for (int i = 0; i < 5; i++)
        {
            clock.AdvanceMs(120);
            var fx = sm.Process(new ObservationEvent(Obs(clock, secondary: false)));
            fx.Should().NotContain(e => e is ShowCoverEffect);
        }
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);
    }

    [Fact]
    public void S07_PrimaryReturnsWhileSecondPersonStillPresent_StaysCovered_INV5()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Primary walks away AND second person appears
        for (int i = 0; i < 3; i++)
        {
            clock.AdvanceMs(100);
            sm.Process(new ObservationEvent(Obs(clock, primary: false, secondary: true)));
        }
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        // Primary returns and faces screen while second person remains → MUST stay covered
        for (int i = 0; i < 10; i++)
        {
            clock.AdvanceMs(500);
            var fx = sm.Process(new ObservationEvent(Obs(clock, primary: true, secondary: true)));
            sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
            fx.Should().NotContain(e => e is BeginRevealEffect || e is HideOverlayEffect);
        }
    }

    [Fact]
    public void S08_AdverseSignalDuringRevealAnimation_AbortsAndReCoversImmediately()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Cover via look-away
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 45f)));
        clock.AdvanceMs(1600);
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        // Begin returning & enter ReturningRevealing
        clock.AdvanceMs(900);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        clock.AdvanceMs(500);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        clock.AdvanceMs(550);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.ReturningRevealing);

        // Adverse signal arrives mid-reveal (second person suspected!)
        clock.AdvanceMs(50);
        var fxAbort = sm.Process(new ObservationEvent(Obs(clock, secondary: true)));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        fxAbort.Should().Contain(e => e is AbortRevealEffect);
        fxAbort.Should().Contain(e => e is ShowCoverEffect);
    }

    [Fact]
    public void S09_CameraUnplugged_GraceThenCover_RecoversViaGuard()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        clock.AdvanceMs(100);
        var fxLost = sm.Process(new VisionHealthChangedEvent(VisionHealth.Unavailable, CameraUnavailableReason.Lost));
        sm.CurrentState.Should().Be(PrivacyState.CameraUnavailable);
        fxLost.Should().Contain(e => e is RetryCameraEffect);

        clock.AdvanceMs(1050);
        var fxCover = sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        fxCover[0].Should().BeOfType<ShowCoverEffect>().Which.Reason.Should().Be(PrivacyReason.CameraUnavailable);

        // Camera returns + fresh good observations
        clock.AdvanceMs(900);
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Ok));
        sm.Process(new ObservationEvent(Obs(clock)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);
    }

    [Fact]
    public void S10_VisionWorkerStalled_GraceThenCover_RecoversOnRestart()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        clock.AdvanceMs(100);
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Stalled));
        sm.CurrentState.Should().Be(PrivacyState.CameraUnavailable);

        clock.AdvanceMs(1100);
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        clock.AdvanceMs(900);
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Ok));
        sm.Process(new ObservationEvent(Obs(clock)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);
    }

    [Fact]
    public void S11_ManualPrivacy_PersistsThroughAllClear_AndChecksGuardOnExit()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        var fxOn = sm.Process(new ManualPrivacyOnCommand());
        sm.CurrentState.Should().Be(PrivacyState.ManualPrivacy);
        fxOn[0].Should().BeOfType<ShowCoverEffect>().Which.Reason.Should().Be(PrivacyReason.Manual);

        // Even with clean observations, Manual stays locked
        for (int i = 0; i < 5; i++)
        {
            clock.AdvanceMs(500);
            sm.Process(new ObservationEvent(Obs(clock))).Should().NotContain(e => e is BeginRevealEffect || e is HideOverlayEffect);
            sm.CurrentState.Should().Be(PrivacyState.ManualPrivacy);
        }

        // Now turn manual off while a second person is confirmed nearby
        // (Actually ManualPrivacy ignored obs updates, so let's test ManualPrivacyOff when obs stale/bad → stays PrivacyActive)
        clock.AdvanceMs(2000); // obs now stale (> 1200ms)
        var fxOffStale = sm.Process(new ManualPrivacyOffCommand());
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        fxOffStale.Should().NotContain(e => e is BeginRevealEffect || e is HideOverlayEffect);

        // Fresh clean observations arrive → now reveals via ReturningConfirming
        sm.Process(new ObservationEvent(Obs(clock)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);

        // Also test T18: ManualPrivacyOn from Disabled → ManualPrivacyOff reveals without monitoring guard
        sm.Process(new DisableMonitoringCommand());
        sm.Process(new RevealCompletedEvent());
        sm.CurrentState.Should().Be(PrivacyState.Disabled);
        sm.Process(new ManualPrivacyOnCommand());
        sm.CurrentState.Should().Be(PrivacyState.ManualPrivacy);
        var fxT18 = sm.Process(new ManualPrivacyOffCommand());
        sm.CurrentState.Should().Be(PrivacyState.Disabled);
        fxT18.Should().Contain(e => e is BeginRevealEffect);
        sm.Process(new RevealCompletedEvent()).Should().Contain(e => e is HideOverlayEffect);
    }

    [Fact]
    public void S12_EmergencyReveal_FromAnyProtectedState_HidesOverlayAndPauses()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Protected by ManualPrivacy
        sm.Process(new ManualPrivacyOnCommand());
        var fx1 = sm.Process(new EmergencyRevealCommand());
        sm.CurrentState.Should().Be(PrivacyState.Paused);
        fx1.Should().Contain(e => e is HideOverlayEffect);
        fx1.Should().Contain(e => e is StopVisionEffect);

        // Timer expiry auto-resumes after 10 min (T22)
        clock.Advance(TimeSpan.FromMinutes(10));
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.Initializing);
    }

    [Fact]
    public void S13_SessionLockUnlock_SuspendResume_CoverFirstThenVerifyAndReveal()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        var fxLock = sm.Process(new SessionLockedEvent());
        sm.CurrentState.Should().Be(PrivacyState.Suspended);
        fxLock.Should().Contain(e => e is HideOverlayEffect);
        fxLock.Should().Contain(e => e is StopVisionEffect);

        // T25: Unlock MUST cover-first before vision is even ready!
        var fxUnlock = sm.Process(new SessionUnlockedEvent());
        sm.CurrentState.Should().Be(PrivacyState.Initializing);
        fxUnlock[0].Should().BeOfType<ShowCoverEffect>();
        fxUnlock.Should().Contain(e => e is StartVisionEffect && ((StartVisionEffect)e).CoverFirst);

        // Even when first good observation arrives, cover-first MUST go through ReturningConfirming (NOT snap straight to UserPresent)
        clock.AdvanceMs(900);
        sm.Process(new VisionHealthChangedEvent(VisionHealth.Ok));
        sm.Process(new ObservationEvent(Obs(clock)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);

        clock.AdvanceMs(550);
        sm.Process(new ObservationEvent(Obs(clock)));
        clock.AdvanceMs(550);
        sm.Process(new ObservationEvent(Obs(clock)));
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.ReturningRevealing);
        sm.Process(new RevealCompletedEvent());
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);
    }

    [Fact]
    public void S14_DisplayHotPlugWhileCovered_EnsuresCoverageImmediately()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        sm.Process(new ManualPrivacyOnCommand());
        var fx = sm.Process(new DisplayConfigChangedEvent());
        fx.Should().Contain(e => e is ShowCoverEffect);
    }

    [Fact]
    public void S15_StaleObservations_NeverReveal_ProtectAfterGrace()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Advance clock without new observations past MaxObservationAgeMs (1200ms) + UnreliableGraceMs (1500ms)
        clock.AdvanceMs(1300);
        sm.Process(new TickEvent(clock.MonotonicTicks));
        clock.AdvanceMs(1600);
        var fx = sm.Process(new TickEvent(clock.MonotonicTicks));

        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        fx[0].Should().BeOfType<ShowCoverEffect>();

        // Submitting an old (stale) observation does NOT trigger reveal
        long staleTicks = clock.MonotonicTicks - IClock.MsToTicks(5000);
        var staleObs = new Observation
        {
            TimestampTicks = staleTicks,
            FrameSeq = 99,
            CameraState = CameraState.Streaming,
            Quality = new QualityMeasures { IsValid = true, Overall = 0.99f },
            Faces = [new FaceObservation { TrackId = 1, IsPrimary = true, Score = 0.99f, SizeFrac = 0.3f }],
            Primary = new PrimaryObservation { Pose = new HeadPose { IsValid = true, Confidence = 0.99f } },
        };
        var fxStale = sm.Process(new ObservationEvent(staleObs));
        fxStale.Should().NotContain(e => e is BeginRevealEffect || e is HideOverlayEffect);
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
    }

    [Fact]
    public void S16_LowLightBlackFrames_TriggersDetectionUnreliable_ThenRecovers()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, primary: false, quality: 0.05f)));
        sm.CurrentState.Should().Be(PrivacyState.DetectionUnreliable);

        clock.AdvanceMs(1550);
        var fx = sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        fx[0].Should().BeOfType<ShowCoverEffect>().Which.Reason.Should().Be(PrivacyReason.DetectionUnreliable);

        // Lighting returns → recover through guard
        clock.AdvanceMs(900);
        sm.Process(new ObservationEvent(Obs(clock, primary: true, quality: 0.85f)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);
    }

    // ─── Additional transition coverage (T03, T11, T21, T27, T28, Blinks) ────

    [Fact]
    public void BlinksUnder400ms_DoNotTriggerLookAway()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Eyes closed (EAR=0.08) for 350ms (< 400ms blinkIgnoreMs) even if pose confidence drops briefly
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, ear: 0.08f, yaw: 35f)));
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);

        clock.AdvanceMs(250);
        sm.Process(new ObservationEvent(Obs(clock, ear: 0.08f, yaw: 35f)));
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);
    }

    [Fact]
    public void T03_InitTimeout_MovesToCameraUnavailable()
    {
        var (sm, clock, _) = CreateMachine();
        sm.Process(new EnableMonitoringCommand());
        sm.CurrentState.Should().Be(PrivacyState.Initializing);

        clock.AdvanceMs(8100);
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.CameraUnavailable);
    }

    [Fact]
    public void T11_And_T27_And_T28_ReasonUpdate_OverlayFault_CalibrationInvalidated()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // Activate LookAway
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 45f)));
        clock.AdvanceMs(1600);
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);

        // Now Secondary person also confirms → T11 UpdateOverlayMessageEffect to SecondaryPerson
        PrivacyEffect[] lastFx = [];
        for (int i = 0; i < 3; i++)
        {
            clock.AdvanceMs(100);
            lastFx = sm.Process(new ObservationEvent(Obs(clock, yaw: 45f, secondary: true))).ToArray();
        }
        sm.CurrentReasons.TopReason().Should().Be(PrivacyReason.SecondaryPerson);
        lastFx.Should().Contain(e => e is UpdateOverlayMessageEffect && ((UpdateOverlayMessageEffect)e).Reason == PrivacyReason.SecondaryPerson);

        // T27: CoverWindowFailed escalates to LockWorkstation
        var fxFault = sm.Process(new OverlayFaultEvent(OverlayFaultKind.CoverWindowFailed));
        fxFault.Should().Contain(e => e is LockWorkstationEffect);

        // T28: CalibrationInvalidated disables monitoring & hides non-manual overlay
        var fxCal = sm.Process(new CalibrationInvalidatedEvent());
        sm.CurrentState.Should().Be(PrivacyState.Disabled);
        fxCal.Should().Contain(e => e is StopVisionEffect);
        fxCal.Should().Contain(e => e is HideOverlayEffect);
    }

    [Fact]
    public void PitchDownTolerance_And_IgnoreZones_And_UnlistedEvents_WorkCorrectly()
    {
        var (sm, clock, cfg) = CreateMachine(c =>
        {
            c.IgnoreZones.Add(new IgnoreZone { X = 0.70f, Y = 0.25f, Width = 0.25f, Height = 0.25f, Label = "Poster" });
        });
        BringToUserPresent(sm, clock);

        // Pitch -35° (within PitchMin=-15 minus PitchDownTolerance=25 minus EnterMargin=10 => -50°) stays Facing!
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, pitch: -35f)));
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);

        // Secondary inside ignore zone (center ~0.81, 0.375) is ignored!
        for (int i = 0; i < 5; i++)
        {
            clock.AdvanceMs(100);
            sm.Process(new ObservationEvent(Obs(clock, secondary: true)));
        }
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);

        // Unlisted no-op events (CoverShownEvent, FrostReadyEvent) do not change state or emit effects
        sm.Process(new CoverShownEvent()).Should().BeEmpty();
        sm.Process(new FrostReadyEvent()).Should().BeEmpty();
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);

        // T21 Pause & T22 Resume
        sm.Process(new PauseCommand(null));
        sm.CurrentState.Should().Be(PrivacyState.Paused);
        sm.Process(new ResumeCommand());
        sm.CurrentState.Should().Be(PrivacyState.Initializing);
    }

    [Fact]
    public void ProfileTurn_LostLandmarksOrLowConfidenceInDecentLight_DoesNotResetAwayTimer_AndBlurs()
    {
        var (sm, clock, _) = CreateMachine();
        BringToUserPresent(sm, clock);

        // User turns sideways 40°, entering AwayCandidate
        clock.AdvanceMs(100);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 40f)));
        sm.CurrentState.Should().Be(PrivacyState.UserLookingAway);

        // Steep turn causes MediaPipe to drop landmarks (Primary == null) while YuNet still detects profile face
        // and lighting remains decent (Quality = 0.85f). Timer MUST NOT reset!
        for (int i = 0; i < 6; i++)
        {
            clock.AdvanceMs(300);
            var profileObs = new Observation
            {
                TimestampTicks = clock.MonotonicTicks,
                FrameSeq = (uint)(10 + i),
                CameraState = CameraState.Streaming,
                Quality = new QualityMeasures { IsValid = true, Overall = 0.85f, Brightness = 0.55f, Sharpness = 0.8f },
                Faces =
                [
                    new FaceObservation
                    {
                        TrackId = 1, IsPrimary = true, Score = 0.90f, SizeFrac = 0.28f,
                        Box = new NormalizedRect(0.35f, 0.25f, 0.28f, 0.28f),
                    },
                ],
                Primary = null,
                InferenceMs = 8.0f,
                Mode = VisionMode.Alert,
            };
            sm.Process(new ObservationEvent(profileObs));
        }

        sm.CurrentState.Should().Be(PrivacyState.PrivacyActive);
        sm.CurrentReasons.Should().HaveFlag(PrivacyReason.LookAway);

        // Looking back cleanly restores UserPresent after MinProtectMs + ReturnConfirmMs + RevealCompleted
        clock.AdvanceMs(900);
        sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        sm.CurrentState.Should().Be(PrivacyState.ReturningConfirming);
        for (int i = 0; i < 4; i++)
        {
            clock.AdvanceMs(260);
            sm.Process(new ObservationEvent(Obs(clock, yaw: 0f)));
        }
        sm.Process(new TickEvent(clock.MonotonicTicks));
        sm.CurrentState.Should().Be(PrivacyState.ReturningRevealing);
        sm.Process(new RevealCompletedEvent());
        sm.CurrentState.Should().Be(PrivacyState.UserPresent);
    }
}
