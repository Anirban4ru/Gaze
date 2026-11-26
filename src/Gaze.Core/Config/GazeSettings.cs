using System.Text.Json.Serialization;

namespace Gaze.Core.Config;

/// <summary>
/// Root settings model. Persisted at %LOCALAPPDATA%\GAZE\settings.json.
/// Schema versioned; atomic write (temp+replace); user-ACL.
/// </summary>
public sealed class GazeSettings
{
    public int SchemaVersion { get; set; } = 1;
    public MonitoringSettings Monitoring { get; set; } = new();
    public ProtectionSettings Protection { get; set; } = new();
    public SensitivitySettings Sensitivity { get; set; } = new();
    public OverlaySettings Overlay { get; set; } = new();
    public PerformanceSettings Performance { get; set; } = new();
    public SystemSettings System { get; set; } = new();
    public FailSafeSettings FailSafe { get; set; } = new();
    public List<IgnoreZone> IgnoreZones { get; set; } = new();
}

public sealed class MonitoringSettings
{
    public bool Enabled { get; set; }
    public bool StartWithWindows { get; set; }
    public CloseBehavior CloseBehavior { get; set; } = CloseBehavior.MinimizeToTray;
}

public sealed class ProtectionSettings
{
    public bool LookAway { get; set; } = true;
    public bool HeadTurn { get; set; } = true;
    public bool Absence { get; set; } = true;
    public bool SecondaryPerson { get; set; } = true;
    public GazeMode GazeMode { get; set; } = GazeMode.Off;
}

public sealed class SensitivitySettings
{
    public SensitivityPreset Preset { get; set; } = SensitivityPreset.Balanced;
    public int LookAwayDelayMs { get; set; } = 1500;
    public int AbsentDelayMs { get; set; } = 2500;
    public float HeadTurnEnterMarginDeg { get; set; } = 10f;
    public float HeadTurnExitMarginDeg { get; set; } = 5f;
    public float PitchDownToleranceDeg { get; set; } = 25f;
    public int BlinkIgnoreMs { get; set; } = 400;
    public SecondaryPersonSettings Secondary { get; set; } = new();
    public int ReturnConfirmMs { get; set; } = 1000;
    public int MinProtectMs { get; set; } = 800;
    public int UnreliableGraceMs { get; set; } = 1500;
    public int CameraUnavailableGraceMs { get; set; } = 1000;
    public int MaxObservationAgeMs { get; set; } = 1200;
    public int InitTimeoutMs { get; set; } = 8000;
}

public sealed class SecondaryPersonSettings
{
    public int ConfirmK { get; set; } = 3;
    public int ConfirmN { get; set; } = 5;
    public float MinScore { get; set; } = 0.6f;
    public DetectionRange DetectionRange { get; set; } = DetectionRange.Medium;
    public int ClearMs { get; set; } = 3000;
}

public sealed class OverlaySettings
{
    public float BlurIntensity { get; set; } = 0.8f;
    public float Darkening { get; set; } = 0.35f;
    public bool ShowIndicator { get; set; } = true;
    public MessageStyle MessageStyle { get; set; } = MessageStyle.Descriptive;
    public bool ActivationAnimation { get; set; } = true;
    public bool RevealAnimation { get; set; } = true;
    public float AnimationSpeed { get; set; } = 1.0f;
    public ReduceMotion ReduceMotion { get; set; } = ReduceMotion.System;
    public MultiMonitorBehavior MultiMonitor { get; set; } = MultiMonitorBehavior.AllDisplays;
    public int LiveFrostRefreshFps { get; set; } = 2;
    public CaptureTier CaptureTier { get; set; } = CaptureTier.Auto;
}

public sealed class PerformanceSettings
{
    public CameraResolution CameraResolution { get; set; } = CameraResolution.Auto;
    public DetectionFrequency DetectionFrequency { get; set; } = DetectionFrequency.Auto;
    public BatterySaverMode BatterySaver { get; set; } = BatterySaverMode.Auto;
    public InferenceDevice InferenceDevice { get; set; } = InferenceDevice.Cpu;
    public bool AdaptiveMonitoring { get; set; } = true;
}

public sealed class SystemSettings
{
    public string PrivacyHotkey { get; set; } = "Ctrl+Alt+G";
    public string EmergencyHotkey { get; set; } = "Ctrl+Alt+Shift+G";
    public int EmergencyPauseMinutes { get; set; } = 10;
    public string? CameraId { get; set; }
    public AppTheme Theme { get; set; } = AppTheme.System;
    public bool ProtectOnResume { get; set; }
    public bool OnboardingCompleted { get; set; }
    public int OnboardingLastStep { get; set; }
}

public sealed class FailSafeSettings
{
    public FailSafeAction OnOverlayCannotCover { get; set; } = FailSafeAction.LockWorkstation;
    public FailSafeAction OnAgentFatalWhileProtected { get; set; } = FailSafeAction.LockWorkstation;
    public CameraUnavailableAction CameraUnavailableAction { get; set; } = CameraUnavailableAction.Protect;
}

public sealed class IgnoreZone
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public string? Label { get; set; }
}

// ─── Enumerations ─────────────────────────────────────────────────────────────
public enum CloseBehavior { MinimizeToTray, Exit }
public enum GazeMode { Off, Assist, Strict }
public enum SensitivityPreset { Relaxed, Balanced, Strict, Custom }
public enum DetectionRange { Near, Medium, Far }
public enum MessageStyle { Descriptive, Discreet }
public enum ReduceMotion { System, Always, Never }
public enum MultiMonitorBehavior { AllDisplays, PrimaryOnly }
public enum CaptureTier { Auto, Wgc, Dda, DwmAcrylic, Opaque }
public enum CameraResolution { Auto, Low, Medium, High }
public enum DetectionFrequency { Auto, Low, Medium, High }
public enum BatterySaverMode { Off, Auto, Always }
public enum InferenceDevice { Cpu, Gpu }
public enum AppTheme { System, Dark, Light }
public enum FailSafeAction { LockWorkstation, NotifyOnly }
public enum CameraUnavailableAction { Protect, PauseAfterMinutes, Ignore }
