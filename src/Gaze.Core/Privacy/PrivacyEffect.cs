namespace Gaze.Core.Privacy;

/// <summary>
/// Effects emitted by the Privacy State Machine. The shell interprets these.
/// Pure value types — no I/O, no Windows types.
/// </summary>
public abstract record PrivacyEffect;

/// <summary>
/// Cover the screen immediately. MUST be the first effect in any transition to a protected state.
/// (§9.4 T10 ordering requirement, INV-4, I8)
/// </summary>
public sealed record ShowCoverEffect(PrivacyReason Reason) : PrivacyEffect;

public sealed record BeginRevealEffect : PrivacyEffect;
public sealed record AbortRevealEffect : PrivacyEffect;
public sealed record HideOverlayEffect(bool Animated) : PrivacyEffect;
public sealed record UpdateOverlayMessageEffect(PrivacyReason Reason) : PrivacyEffect;
public sealed record UpdateTrayEffect(PrivacyState State, PrivacyReason TopReason) : PrivacyEffect;
public sealed record UpdateUiEffect(PrivacyState State, PrivacyReason Reasons) : PrivacyEffect;
public sealed record SetVisionModeEffect(Observations.VisionMode Mode) : PrivacyEffect;
public sealed record StartVisionEffect(bool CoverFirst) : PrivacyEffect;
public sealed record StopVisionEffect : PrivacyEffect;
public sealed record RetryCameraEffect : PrivacyEffect;
public sealed record LogEffect(string Message, LogSeverity Severity = LogSeverity.Information) : PrivacyEffect;
public sealed record LockWorkstationEffect(string Reason) : PrivacyEffect;

public enum LogSeverity { Debug, Information, Warning, Error }
