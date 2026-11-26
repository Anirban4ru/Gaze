namespace Gaze.Core.Observations;

/// <summary>State of the camera device.</summary>
public enum CameraState
{
    Unknown = 0, Starting, Streaming, Degraded, Lost, Denied, Busy, Retrying, Released,
}

/// <summary>Current CV pipeline operating mode.</summary>
public enum VisionMode
{
    Released = 0, Init, Stable, Active, Alert, Away, BatterySaver,
}
