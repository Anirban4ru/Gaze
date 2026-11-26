using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Gaze.Vision.Inference;

/// <summary>
/// MediaPipe 478-point 3D FaceLandmarker ONNX runner (§4.5, §7.3, Spike S3).
/// Expects [1, 256, 256, 3] NHWC RGB [0..1] float input, returning 478 3D points normalized to frame coordinates.
/// </summary>
public sealed class MediaPipeFaceLandmarker : IFaceLandmarker
{
    public const int RoiSize = 256;
    public const int LandmarkCount = 478;

    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly Lock _inferLock = new();
    private readonly float[] _roiBuf = new float[RoiSize * RoiSize * 3];

    public MediaPipeFaceLandmarker(string modelPath, InferenceDevice device = InferenceDevice.Cpu)
    {
        using var opts = YuNetFaceDetector.CreateSessionOptions(device);
        _session = new InferenceSession(modelPath, opts);
        _inputName = _session.InputNames[0];
    }

    public LandmarkResult? Estimate(ReadOnlyMemory<byte> rgb, int width, int height, NormalizedRect faceRoi)
    {
        var span = rgb.Span;
        if (width <= 0 || height <= 0 || span.Length < width * height * 3)
            return null;

        // Expand tight face box 1.4x into square crop so chin, brow, and irises remain centered inside 256x256
        float sideNorm = MathF.Max(faceRoi.Width, faceRoi.Height) * 1.45f;
        float cropW = sideNorm * width;
        float cropH = sideNorm * height;
        float sidePx = MathF.Max(cropW, cropH);
        if (sidePx < 8f) return null;

        float cx = faceRoi.CenterX * width;
        float cy = faceRoi.CenterY * height;
        float x0 = cx - sidePx * 0.5f;
        float y0 = cy - sidePx * 0.5f;

        lock (_inferLock)
        {
            ExtractNhwcRgbCrop(span, width, height, x0, y0, sidePx, _roiBuf);

            var tensor = new DenseTensor<float>(_roiBuf, [1, RoiSize, RoiSize, 3]);
            var inputs = new NamedOnnxValue[] { NamedOnnxValue.CreateFromTensor(_inputName, tensor) };

            using var results = _session.Run(inputs);
            Tensor<float>? meshTensor = null;
            Tensor<float>? scoreTensor = null;

            foreach (var res in results)
            {
                if (res.Name == "Identity") meshTensor = res.AsTensor<float>();
                else if (res.Name == "Identity_1") scoreTensor = res.AsTensor<float>();
            }
            if (meshTensor == null || meshTensor.Length < LandmarkCount * 3)
                return null;

            float rawPresence = scoreTensor != null ? scoreTensor.GetValue(0) : 1.0f;
            float presenceConf = rawPresence is >= 0f and <= 1f
                ? rawPresence
                : 1.0f / (1.0f + MathF.Exp(-Math.Clamp(rawPresence, -15f, 15f)));

            float[] points = new float[LandmarkCount * 3];
            // Detect whether landmarks are emitted in [0..256] pixels vs [0..1] normalized
            float maxAbs = 0f;
            for (int i = 0; i < Math.Min(60, points.Length); i++)
                maxAbs = MathF.Max(maxAbs, MathF.Abs(meshTensor.GetValue(i)));
            float coordScale = maxAbs > 2.0f ? 1.0f / RoiSize : 1.0f;

            for (int i = 0; i < LandmarkCount; i++)
            {
                int k = i * 3;
                float lx = meshTensor.GetValue(k + 0) * coordScale;
                float ly = meshTensor.GetValue(k + 1) * coordScale;
                float lz = meshTensor.GetValue(k + 2) * coordScale;

                points[k + 0] = (x0 + lx * sidePx) / width;
                points[k + 1] = (y0 + ly * sidePx) / height;
                points[k + 2] = (lz * sidePx) / width;
            }

            return new LandmarkResult
            {
                Points = points,
                Confidence = presenceConf,
            };
        }
    }

    private static void ExtractNhwcRgbCrop(
        ReadOnlySpan<byte> rgb, int srcW, int srcH, float x0, float y0, float sidePx, float[] dst)
    {
        float step = sidePx / RoiSize;
        int srcStride = srcW * 3;
        const float inv255 = 1.0f / 255.0f;

        for (int dy = 0; dy < RoiSize; dy++)
        {
            int sy = Math.Clamp((int)MathF.Round(y0 + (dy + 0.5f) * step), 0, srcH - 1);
            var row = rgb.Slice(sy * srcStride, srcStride);
            int dRow = dy * RoiSize * 3;

            for (int dx = 0; dx < RoiSize; dx++)
            {
                int sx = Math.Clamp((int)MathF.Round(x0 + (dx + 0.5f) * step), 0, srcW - 1) * 3;
                int dIdx = dRow + dx * 3;
                dst[dIdx + 0] = row[sx + 0] * inv255;
                dst[dIdx + 1] = row[sx + 1] * inv255;
                dst[dIdx + 2] = row[sx + 2] * inv255;
            }
        }
    }

    public void Dispose() => _session.Dispose();
}
