using System.Text.Json;
using Gaze.Core.Observations;

namespace Gaze.Testing;

/// <summary>
/// Replays scripted JSON observation timelines with deterministic timestamps (§7.1, §9.8).
/// </summary>
public sealed class ReplayObservationSource
{
    private static readonly JsonSerializerOptions s_opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    public static IReadOnlyList<Observation> LoadTimeline(string json) =>
        JsonSerializer.Deserialize<List<Observation>>(json, s_opts) ?? [];

    public static Observation MakePresentFacing(long timestampTicks, long seq = 1, float yaw = 0f, float pitch = 0f) => new()
    {
        TimestampTicks = timestampTicks,
        FrameSeq = seq,
        CameraState = CameraState.Streaming,
        Quality = new QualityMeasures { IsValid = true, Overall = 0.9f, Brightness = 0.55f, Sharpness = 0.8f },
        Faces = [new FaceObservation { TrackId = 1, IsPrimary = true, Score = 0.97f, SizeFrac = 0.35f, Box = new NormalizedRect(0.35f, 0.25f, 0.30f, 0.35f) }],
        Primary = new PrimaryObservation
        {
            Pose = new HeadPose { IsValid = true, Yaw = yaw, Pitch = pitch, Roll = 0f, Confidence = 0.95f },
            Eyes = new EyeCues { IsValid = true, EarLeft = 0.3f, EarRight = 0.3f, Confidence = 0.9f },
        },
        InferenceMs = 7.5f,
        Mode = VisionMode.Stable,
    };
}
