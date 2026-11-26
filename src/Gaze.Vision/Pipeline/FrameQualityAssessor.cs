using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;

namespace Gaze.Vision.Pipeline;

/// <summary>
/// Allocation-free frame brightness, Laplacian edge sharpness, and composite quality scorer (§7.8).
/// Distinguishes unusable/blocked images (dark, flat, over-exposed) from crisp empty scenes where the user simply stepped away.
/// </summary>
public sealed class FrameQualityAssessor : IQualityAssessor
{
    public QualityMeasures Assess(
        ReadOnlyMemory<byte> rgb,
        int width,
        int height,
        IReadOnlyList<TrackedFace> faces,
        long timestampTicks)
    {
        var span = rgb.Span;
        if (width < 8 || height < 8 || span.Length < width * height * 3)
            return QualityMeasures.Unknown;

        int stepX = Math.Max(2, width / 64);
        int stepY = Math.Max(2, height / 48);
        int stride = width * 3;

        double lumaSum = 0;
        double gradSum = 0;
        int samples = 0;
        int gradSamples = 0;

        for (int y = stepY; y < height - stepY; y += stepY)
        {
            int rowOff = y * stride;
            int upOff = (y - stepY) * stride;
            int dnOff = (y + stepY) * stride;

            for (int x = stepX; x < width - stepX; x += stepX)
            {
                int i = rowOff + x * 3;
                float c = Luma(span[i], span[i + 1], span[i + 2]);
                lumaSum += c;
                samples++;

                int il = i - stepX * 3;
                int ir = i + stepX * 3;
                int iu = upOff + x * 3;
                int id = dnOff + x * 3;

                float l = Luma(span[il], span[il + 1], span[il + 2]);
                float r = Luma(span[ir], span[ir + 1], span[ir + 2]);
                float u = Luma(span[iu], span[iu + 1], span[iu + 2]);
                float d = Luma(span[id], span[id + 1], span[id + 2]);

                float lap = MathF.Abs(4f * c - l - r - u - d);
                gradSum += lap;
                gradSamples++;
            }
        }

        if (samples == 0)
            return QualityMeasures.Unknown;

        float brightness = Math.Clamp((float)(lumaSum / (samples * 255.0)), 0f, 1f);
        float avgLap = gradSamples > 0 ? (float)(gradSum / gradSamples) : 0f;
        float sharpness = Math.Clamp(avgLap / 28.0f, 0f, 1f);

        // Extremely dark/blocked shutter (< 0.035 luma) or near-flat texture (< 0.02 sharpness): unusable
        float brightUsability = brightness switch
        {
            < 0.035f => brightness / 0.035f * 0.25f,
            < 0.14f => 0.25f + (brightness - 0.035f) / 0.105f * 0.65f,
            <= 0.88f => 1.0f,
            <= 0.96f => 1.0f - (brightness - 0.88f) / 0.08f * 0.55f,
            _ => 0.15f,
        };

        float sharpUsability = sharpness < 0.02f
            ? sharpness / 0.02f * 0.15f
            : Math.Clamp(0.25f + sharpness * 0.75f, 0f, 1f);

        float faceConfFactor = 0.85f;
        if (faces.Count > 0)
        {
            float bestScore = 0f;
            foreach (var f in faces)
                bestScore = MathF.Max(bestScore, f.Score);
            faceConfFactor = Math.Clamp(0.55f + 0.45f * bestScore, 0f, 1f);
        }

        float overall = Math.Clamp(
            brightUsability * (0.45f * brightUsability + 0.35f * sharpUsability + 0.20f * faceConfFactor),
            0f, 1f);

        // If completely flat/dark frame (e.g. webcam privacy cover), clamp strictly into Bad zone (< 0.25)
        if (brightness < 0.03f || avgLap < 0.35f)
            overall = MathF.Min(overall, 0.18f);

        return new QualityMeasures
        {
            Overall = overall,
            Brightness = brightness,
            Sharpness = sharpness,
            IsValid = true,
        };
    }

    private static float Luma(byte r, byte g, byte b)
        => 0.299f * r + 0.587f * g + 0.114f * b;
}
