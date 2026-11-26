namespace Gaze.Core.Observations;

/// <summary>
/// A single inference result emitted by VisionHost to the Agent.
/// Contains only numeric values — no pixels, no raw landmarks, no images (§7.9, INV-3).
/// </summary>
public sealed class Observation
{
    public long TimestampTicks { get; init; }
    public long FrameSeq { get; init; }
    public CameraState CameraState { get; init; }
    public QualityMeasures Quality { get; init; } = QualityMeasures.Unknown;
    public IReadOnlyList<FaceObservation> Faces { get; init; } = Array.Empty<FaceObservation>();
    public PrimaryObservation? Primary { get; init; }
    public float InferenceMs { get; init; }
    public VisionMode Mode { get; init; }
    public int DroppedFrames { get; init; }
}

public sealed class QualityMeasures
{
    public static readonly QualityMeasures Unknown = new();
    public float Overall { get; init; }
    public float Brightness { get; init; }
    public float Sharpness { get; init; }
    public bool IsValid { get; init; }
}

public sealed class FaceObservation
{
    public int TrackId { get; init; }
    public NormalizedRect Box { get; init; }
    public float Score { get; init; }
    public bool IsPrimary { get; init; }
    public float SizeFrac { get; init; }
}

public sealed class PrimaryObservation
{
    public HeadPose Pose { get; init; } = HeadPose.Unknown;
    public EyeCues Eyes { get; init; } = EyeCues.Unknown;
}

public sealed class HeadPose
{
    public static readonly HeadPose Unknown = new();
    public float Yaw { get; init; }
    public float Pitch { get; init; }
    public float Roll { get; init; }
    public float Confidence { get; init; }
    public bool IsValid { get; init; }
}

public sealed class EyeCues
{
    public static readonly EyeCues Unknown = new();
    public float EarLeft { get; init; }
    public float EarRight { get; init; }
    public float IrisOffsetX { get; init; }
    public float IrisOffsetY { get; init; }
    public float Confidence { get; init; }
    public bool IsValid { get; init; }
}

/// <summary>Normalized rectangle [0,1] in frame coordinates.</summary>
public readonly record struct NormalizedRect(float X, float Y, float Width, float Height)
{
    public float CenterX => X + Width / 2f;
    public float CenterY => Y + Height / 2f;
    public float Area => Width * Height;

    public float IntersectionOverUnion(NormalizedRect other)
    {
        var x1 = MathF.Max(X, other.X);
        var y1 = MathF.Max(Y, other.Y);
        var x2 = MathF.Min(X + Width, other.X + other.Width);
        var y2 = MathF.Min(Y + Height, other.Y + other.Height);
        if (x2 <= x1 || y2 <= y1) return 0f;
        var intersection = (x2 - x1) * (y2 - y1);
        return intersection / (Area + other.Area - intersection);
    }
}
