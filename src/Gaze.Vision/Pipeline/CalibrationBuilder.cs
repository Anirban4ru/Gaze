using Gaze.Core.Config;
using Gaze.Core.Observations;

namespace Gaze.Vision.Pipeline;

/// <summary>
/// Builds a numeric-only <see cref="CalibrationProfile"/> from collected head-pose, bounding-box, and quality windows
/// using IQR outlier rejection and sample medians (§7.7, INV-3). Stores zero images and zero landmarks.
/// </summary>
public static class CalibrationBuilder
{
    public sealed record PoseSample(float Yaw, float Pitch, float Roll);

    public static NeutralPose ComputeRobustNeutral(IReadOnlyList<PoseSample> samples)
    {
        if (samples.Count == 0) return new NeutralPose();
        return new NeutralPose
        {
            Yaw = RobustMedian(samples.Select(s => s.Yaw).ToArray()),
            Pitch = RobustMedian(samples.Select(s => s.Pitch).ToArray()),
            Roll = RobustMedian(samples.Select(s => s.Roll).ToArray()),
        };
    }

    public static CalibrationProfile Build(
        string? cameraId,
        int width,
        int height,
        IReadOnlyList<PoseSample> neutralSamples,
        IReadOnlyList<PoseSample> leftGlances,
        IReadOnlyList<PoseSample> rightGlances,
        IReadOnlyList<PoseSample> upGlances,
        IReadOnlyList<PoseSample> downGlances,
        IReadOnlyList<NormalizedRect> faceBoxes,
        IReadOnlyList<QualityMeasures> qualitySamples)
        => Build(
            cameraId, width, height,
            neutralSamples, leftGlances, rightGlances, upGlances, downGlances,
            keyboardGlances: null, keyboardCalibrated: true,
            faceBoxes, qualitySamples);

    public static CalibrationProfile Build(
        string? cameraId,
        int width,
        int height,
        IReadOnlyList<PoseSample> neutralSamples,
        IReadOnlyList<PoseSample> leftGlances,
        IReadOnlyList<PoseSample> rightGlances,
        IReadOnlyList<PoseSample> upGlances,
        IReadOnlyList<PoseSample> downGlances,
        IReadOnlyList<PoseSample>? keyboardGlances,
        bool keyboardCalibrated,
        IReadOnlyList<NormalizedRect> faceBoxes,
        IReadOnlyList<QualityMeasures> qualitySamples)
    {
        var neutral = ComputeRobustNeutral(neutralSamples);

        float relLeft = leftGlances.Count > 0 ? RobustMedian(leftGlances.Select(s => s.Yaw - neutral.Yaw).ToArray()) : -24f;
        float relRight = rightGlances.Count > 0 ? RobustMedian(rightGlances.Select(s => s.Yaw - neutral.Yaw).ToArray()) : 24f;
        float relDown = downGlances.Count > 0 ? RobustMedian(downGlances.Select(s => s.Pitch - neutral.Pitch).ToArray()) : -18f;
        float relUp = upGlances.Count > 0 ? RobustMedian(upGlances.Select(s => s.Pitch - neutral.Pitch).ToArray()) : 16f;
        float relKeyboard = keyboardCalibrated && keyboardGlances is { Count: > 0 }
            ? RobustMedian(keyboardGlances.Select(s => s.Pitch - neutral.Pitch).ToArray())
            : relDown;

        float yawMin = MathF.Min(-14f, MathF.Min(relLeft, relRight) - 4f);
        float yawMax = MathF.Max(14f, MathF.Max(relLeft, relRight) + 4f);
        float lowestPitch = keyboardCalibrated ? MathF.Min(relDown, relKeyboard) : relDown;
        float pitchMin = MathF.Min(-12f, MathF.Min(lowestPitch, relUp) - 4f);
        float pitchMax = MathF.Max(12f, MathF.Max(relDown, relUp) + 4f);

        float cx = faceBoxes.Count > 0 ? RobustMedian(faceBoxes.Select(b => b.CenterX).ToArray()) : 0.50f;
        float cy = faceBoxes.Count > 0 ? RobustMedian(faceBoxes.Select(b => b.CenterY).ToArray()) : 0.48f;
        float medW = faceBoxes.Count > 0 ? RobustMedian(faceBoxes.Select(b => b.Width).ToArray()) : 0.24f;
        float medH = faceBoxes.Count > 0 ? RobustMedian(faceBoxes.Select(b => b.Height).ToArray()) : 0.28f;

        float minH = faceBoxes.Count > 0 ? MathF.Max(0.06f, faceBoxes.Min(b => b.Height) * 0.75f) : 0.10f;
        float maxH = faceBoxes.Count > 0 ? MathF.Min(0.90f, faceBoxes.Max(b => b.Height) * 1.35f) : 0.55f;

        float baseBright = qualitySamples.Count > 0 ? RobustMedian(qualitySamples.Select(q => q.Brightness).ToArray()) : 0.45f;
        float baseSharp = qualitySamples.Count > 0 ? RobustMedian(qualitySamples.Select(q => q.Sharpness).ToArray()) : 0.45f;

        return new CalibrationProfile
        {
            SchemaVersion = 1,
            CameraId = cameraId,
            ResolutionWidth = width,
            ResolutionHeight = height,
            Neutral = neutral,
            Envelope = new ViewingEnvelope
            {
                YawMin = yawMin,
                YawMax = yawMax,
                PitchMin = pitchMin,
                PitchMax = pitchMax,
            },
            SeatZone = new SeatZone
            {
                CenterX = cx,
                CenterY = cy,
                Width = MathF.Max(0.22f, medW * 1.6f),
                Height = MathF.Max(0.22f, medH * 1.6f),
            },
            FaceScaleRange = new FaceScaleRange { Min = minH, Max = maxH },
            QualityBaseline = new QualityBaseline { Brightness = baseBright, Sharpness = baseSharp },
            CreatedUtc = DateTimeOffset.UtcNow,
            KeyboardCalibrated = keyboardCalibrated,
            IsValid = true,
        };
    }

    public static float RobustMedian(float[] values)
    {
        if (values.Length == 0) return 0f;
        if (values.Length <= 3) return MedianSorted(values.Order().ToArray());

        float[] sorted = values.Order().ToArray();
        float q1 = sorted[sorted.Length / 4];
        float q3 = sorted[(sorted.Length * 3) / 4];
        float span = q3 - q1;
        float iqr = span > 1e-4f ? span : MathF.Max(1e-4f, MathF.Abs(q3 + q1) * 0.02f);
        float lo = q1 - 1.5f * iqr;
        float hi = q3 + 1.5f * iqr;

        var inliers = sorted.Where(v => v >= lo && v <= hi).ToArray();
        return inliers.Length > 0 ? MedianSorted(inliers) : MedianSorted(sorted);
    }

    private static float MedianSorted(float[] sorted)
    {
        int n = sorted.Length;
        return (n & 1) == 1
            ? sorted[n / 2]
            : 0.5f * (sorted[n / 2 - 1] + sorted[n / 2]);
    }
}
