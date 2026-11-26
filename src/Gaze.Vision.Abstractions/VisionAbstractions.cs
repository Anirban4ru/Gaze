using Gaze.Core.Config;
using Gaze.Core.Observations;

namespace Gaze.Vision.Abstractions;

/// <summary>Source of camera frames.</summary>
public interface ICameraSource : IDisposable
{
    string DeviceId { get; }
    string FriendlyName { get; }
    bool IsStreaming { get; }

    Task<bool> StartAsync(CancellationToken ct);
    Task StopAsync();

    /// <summary>Raised when a new frame is available. Must be allocation-free on the hot path.</summary>
    event EventHandler<CameraFrame>? FrameArrived;

    /// <summary>Raised when the camera state changes.</summary>
    event EventHandler<CameraState>? StateChanged;
}

/// <summary>A single camera frame with pooled buffer management.</summary>
public sealed class CameraFrame : IDisposable
{
    private bool _disposed;

    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public long TimestampTicks { get; }
    public long FrameSeq { get; }

    /// <summary>RGB24 pixel data. Caller must not retain after returning from FrameArrived handler.</summary>
    public ReadOnlyMemory<byte> RgbData { get; }

    private readonly Action _returnToPool;

    public CameraFrame(int width, int height, int stride, long timestampTicks, long frameSeq,
        ReadOnlyMemory<byte> rgbData, Action returnToPool)
    {
        Width = width; Height = height; Stride = stride;
        TimestampTicks = timestampTicks; FrameSeq = frameSeq;
        RgbData = rgbData; _returnToPool = returnToPool;
    }

    public void Dispose()
    {
        if (!_disposed) { _disposed = true; _returnToPool(); }
    }
}

/// <summary>Detects faces in a frame.</summary>
public interface IFaceDetector : IDisposable
{
    /// <summary>Detect faces in the given frame. Returns bounding boxes in normalized [0,1] coordinates.</summary>
    IReadOnlyList<FaceDetection> Detect(ReadOnlyMemory<byte> rgb, int width, int height);
}

public readonly record struct FaceDetection(NormalizedRect Box, float Score);

/// <summary>Estimates 468/478 3-D landmarks for a face ROI.</summary>
public interface IFaceLandmarker : IDisposable
{
    LandmarkResult? Estimate(ReadOnlyMemory<byte> rgb, int width, int height, NormalizedRect faceRoi);
}

public sealed class LandmarkResult
{
    /// <summary>478 3-D landmarks in face-local coordinates.</summary>
    public required float[] Points { get; init; } // [x0,y0,z0, x1,y1,z1, ...]
    public float Confidence { get; init; }
}

/// <summary>Estimates head pose from landmarks using geometric SVD-based rigid fitting.</summary>
public interface IHeadPoseEstimator
{
    HeadPose Estimate(LandmarkResult landmarks, CalibrationProfile? calibration);
}

/// <summary>Estimates eye cues (EAR, iris offset) from landmarks.</summary>
public interface IEyeCueEstimator
{
    EyeCues Estimate(LandmarkResult landmarks);
}

/// <summary>Detects persons (body, not just face) for bystander detection.</summary>
public interface IPersonDetector : IDisposable
{
    IReadOnlyList<PersonDetection> Detect(ReadOnlyMemory<byte> rgb, int width, int height);
}

public readonly record struct PersonDetection(NormalizedRect Box, float Score);

/// <summary>Tracks face identities across frames using IoU + velocity prediction.</summary>
public interface IFaceTracker
{
    IReadOnlyList<TrackedFace> Update(IReadOnlyList<FaceDetection> detections, long timestampTicks);
    void Reset();
}

public sealed class TrackedFace
{
    public int TrackId { get; init; }
    public NormalizedRect Box { get; init; }
    public float Score { get; init; }
    public bool IsPrimary { get; init; }
    public float SizeFrac { get; init; }
    public int Age { get; init; } // frames alive
    public int MissedFrames { get; init; }
}

/// <summary>Computes a quality score for a frame.</summary>
public interface IQualityAssessor
{
    QualityMeasures Assess(ReadOnlyMemory<byte> rgb, int width, int height,
        IReadOnlyList<TrackedFace> faces, long timestampTicks);
}

/// <summary>Controls inference scheduling and frame dropping based on current mode.</summary>
public interface IFrameScheduler
{
    /// <summary>Returns true if the current frame should be inferred.</summary>
    bool ShouldInfer(long timestampTicks, bool hasMotion, VisionMode mode);

    /// <summary>Returns true if a wide/far-sweep detection should run this frame.</summary>
    bool ShouldFarSweep(long timestampTicks, VisionMode mode);
}
