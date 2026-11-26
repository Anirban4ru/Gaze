namespace Gaze.Core.Config;

/// <summary>
/// Calibration data for a specific camera and position.
/// Persisted as numbers only — no images, no raw landmarks (§7.7, INV-3).
/// </summary>
public sealed class CalibrationProfile
{
    public int SchemaVersion { get; set; } = 1;
    public string? CameraId { get; set; }
    public int ResolutionWidth { get; set; }
    public int ResolutionHeight { get; set; }
    public NeutralPose Neutral { get; set; } = new();
    public ViewingEnvelope Envelope { get; set; } = new();
    public SeatZone SeatZone { get; set; } = new();
    public FaceScaleRange FaceScaleRange { get; set; } = new();
    public QualityBaseline QualityBaseline { get; set; } = new();
    public DateTimeOffset CreatedUtc { get; set; }
    public bool KeyboardCalibrated { get; set; } = true;
    public bool IsValid { get; set; }
}

public sealed class NeutralPose
{
    public float Yaw { get; set; }
    public float Pitch { get; set; }
    public float Roll { get; set; }
}

public sealed class ViewingEnvelope
{
    public float YawMin { get; set; }
    public float YawMax { get; set; }
    public float PitchMin { get; set; }
    public float PitchMax { get; set; }
}

public sealed class SeatZone
{
    public float CenterX { get; set; }
    public float CenterY { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
}

public sealed class FaceScaleRange
{
    public float Min { get; set; }
    public float Max { get; set; }
}

public sealed class QualityBaseline
{
    public float Brightness { get; set; }
    public float Sharpness { get; set; }
}
