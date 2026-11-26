using Gaze.Core.Observations;

namespace Gaze.Core.Privacy;

/// <summary>Events consumed by the Privacy State Machine (§9.3).</summary>
public abstract record PrivacyEvent;

// ─── Observation-driven ──────────────────────────────────────────────────────
public sealed record ObservationEvent(Observation Obs) : PrivacyEvent;
public sealed record VisionHealthChangedEvent(VisionHealth Health, CameraUnavailableReason Reason = CameraUnavailableReason.Unknown) : PrivacyEvent;
public sealed record TickEvent(long MonotonicTicks) : PrivacyEvent;

// ─── User commands ───────────────────────────────────────────────────────────
public sealed record EnableMonitoringCommand : PrivacyEvent;
public sealed record DisableMonitoringCommand : PrivacyEvent;
public sealed record PauseCommand(TimeSpan? Duration) : PrivacyEvent;
public sealed record ResumeCommand : PrivacyEvent;
public sealed record ManualPrivacyOnCommand : PrivacyEvent;
public sealed record ManualPrivacyOffCommand : PrivacyEvent;
public sealed record EmergencyRevealCommand : PrivacyEvent;
public sealed record ConfigChangedEvent : PrivacyEvent;
public sealed record CalibrationInvalidatedEvent : PrivacyEvent;

// ─── System events ───────────────────────────────────────────────────────────
public sealed record SessionLockedEvent : PrivacyEvent;
public sealed record SessionUnlockedEvent : PrivacyEvent;
public sealed record SuspendEvent : PrivacyEvent;
public sealed record ResumeFromSuspendEvent : PrivacyEvent;
public sealed record DisplayOffEvent : PrivacyEvent;
public sealed record DisplayOnEvent : PrivacyEvent;
public sealed record DisplayConfigChangedEvent : PrivacyEvent;
public sealed record PowerSourceChangedEvent(bool IsOnBattery) : PrivacyEvent;

// ─── Overlay feedback ────────────────────────────────────────────────────────
public sealed record CoverShownEvent : PrivacyEvent;
public sealed record FrostReadyEvent : PrivacyEvent;
public sealed record RevealCompletedEvent : PrivacyEvent;
public sealed record OverlayFaultEvent(OverlayFaultKind Kind) : PrivacyEvent;

public enum OverlayFaultKind { CoverWindowFailed, FrostFailed, GpuDeviceLost }
