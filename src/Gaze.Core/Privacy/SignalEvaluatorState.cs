namespace Gaze.Core.Privacy;

// ─── Signal evaluator output types (§9.1) ────────────────────────────────────

public enum PrimaryPresence { Unknown, Present, AbsentCandidate, Absent }
public enum FacingState { Unknown, Facing, AwayCandidate, Away }
public enum SecondaryState { None, Suspected, Confirmed, ClearingCandidate }
public enum QualityLevel { Unknown, Good, Degraded, Bad }
public enum VisionHealth { Unknown, Starting, Ok, Stalled, Unavailable }
public enum CameraUnavailableReason { Unknown, Lost, Denied, Busy, InitFailure, ModelFailure }

/// <summary>Snapshot of all signal evaluator outputs consumed by the state machine.</summary>
public readonly record struct SignalSnapshot(
    PrimaryPresence Presence,
    FacingState Facing,
    SecondaryState Secondary,
    QualityLevel Quality,
    VisionHealth Vision,
    CameraUnavailableReason CameraUnavailableReason,
    long ObservationTimestampTicks,
    long EvaluatedAtTicks)
{
    public static readonly SignalSnapshot Default = new(
        PrimaryPresence.Unknown, FacingState.Unknown, SecondaryState.None,
        QualityLevel.Unknown, VisionHealth.Unknown, CameraUnavailableReason.Unknown, 0L, 0L);
}
