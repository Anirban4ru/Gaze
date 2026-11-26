namespace Gaze.Core.Privacy;

/// <summary>Explicit states of the Privacy State Machine (§9.2).</summary>
public enum PrivacyState
{
    Disabled,
    Initializing,
    Paused,
    Suspended,
    UserPresent,
    UserLookingAway,
    UserAbsent,
    SecondaryPersonDetected,
    DetectionUnreliable,
    CameraUnavailable,
    PrivacyActive,
    ReturningConfirming,
    ReturningRevealing,
    ManualPrivacy,
}

/// <summary>Reason(s) why the privacy overlay is currently active.</summary>
[Flags]
public enum PrivacyReason
{
    None              = 0,
    Manual            = 1 << 0,
    SecondaryPerson   = 1 << 1,
    CameraUnavailable = 1 << 2,
    DetectionUnreliable = 1 << 3,
    Absent            = 1 << 4,
    LookAway          = 1 << 5,
}

public static class PrivacyReasonExtensions
{
    /// <summary>Returns the highest-priority reason per §9.2 priority table.</summary>
    public static PrivacyReason TopReason(this PrivacyReason reasons) =>
        reasons.HasFlag(PrivacyReason.Manual)             ? PrivacyReason.Manual :
        reasons.HasFlag(PrivacyReason.SecondaryPerson)    ? PrivacyReason.SecondaryPerson :
        reasons.HasFlag(PrivacyReason.CameraUnavailable)  ? PrivacyReason.CameraUnavailable :
        reasons.HasFlag(PrivacyReason.DetectionUnreliable)? PrivacyReason.DetectionUnreliable :
        reasons.HasFlag(PrivacyReason.Absent)             ? PrivacyReason.Absent :
        reasons.HasFlag(PrivacyReason.LookAway)           ? PrivacyReason.LookAway :
        PrivacyReason.None;

    /// <summary>Descriptive message for overlay display per §6.5.</summary>
    public static string ToDescriptiveMessage(this PrivacyReason reason) => reason switch
    {
        PrivacyReason.Manual            => "Privacy mode",
        PrivacyReason.SecondaryPerson   => "Someone else is nearby",
        PrivacyReason.CameraUnavailable => "Privacy protection is active",
        PrivacyReason.DetectionUnreliable => "Privacy protection is active",
        PrivacyReason.Absent            => "Protecting your screen",
        PrivacyReason.LookAway          => "You're looking away",
        _                               => "Protecting your screen",
    };

    public static string ToDiscreetMessage(this PrivacyReason _) => "Protecting your screen";
}
