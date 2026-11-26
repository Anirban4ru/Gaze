using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Gaze.Vision.Inference;

/// <summary>
/// On-device YuNet 2026may ONNX face detector (§4.5, §7.2, Spike S3).
/// Enforces multiple-of-32 input dims (320x256 primary, 640x480 far-sweep), BGR [0..255] NCHW tensor,
/// pre-allocated buffers, and bystander-friendly NMS (IoU 0.50).
/// </summary>
public sealed class YuNetFaceDetector : IFaceDetector
{
    public const int DefaultWidth = 320;
    public const int DefaultHeight = 256;
    public const int FarSweepWidth = 640;
    public const int FarSweepHeight = 480;

    private static readonly int[] s_strides = [8, 16, 32];

    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly Lock _inferLock = new();

    private readonly float[] _primaryBuf = new float[3 * DefaultWidth * DefaultHeight];
    private readonly float[] _farBuf = new float[3 * FarSweepWidth * FarSweepHeight];

    public float ScoreThreshold { get; set; } = 0.50f;
    public float NmsIouThreshold { get; set; } = 0.50f;

    public YuNetFaceDetector(string modelPath, InferenceDevice device = InferenceDevice.Cpu)
    {
        using var opts = CreateSessionOptions(device);
        _session = new InferenceSession(modelPath, opts);
        _inputName = _session.InputNames[0];
    }

    public IReadOnlyList<FaceDetection> Detect(ReadOnlyMemory<byte> rgb, int width, int height)
        => DetectAtSize(rgb.Span, width, height, DefaultWidth, DefaultHeight, ScoreThreshold);

    public IReadOnlyList<FaceDetection> DetectFarSweep(ReadOnlyMemory<byte> rgb, int width, int height, float minScore = 0.45f)
        => DetectAtSize(rgb.Span, width, height, FarSweepWidth, FarSweepHeight, minScore);

    public IReadOnlyList<FaceDetection> DetectAtSize(
        ReadOnlySpan<byte> rgb24,
        int srcWidth,
        int srcHeight,
        int netWidth,
        int netHeight,
        float scoreThreshold)
    {
        if (srcWidth <= 0 || srcHeight <= 0 || rgb24.Length < srcWidth * srcHeight * 3)
            return Array.Empty<FaceDetection>();
        if (netWidth % 32 != 0 || netHeight % 32 != 0)
            throw new ArgumentException("YuNet requires dimensions that are multiples of 32 (S3).");

        lock (_inferLock)
        {
            float[] buf = (netWidth == DefaultWidth && netHeight == DefaultHeight)
                ? _primaryBuf
                : (netWidth == FarSweepWidth && netHeight == FarSweepHeight ? _farBuf : new float[3 * netWidth * netHeight]);

            ResizeRgb24ToNchwBgrFloat(rgb24, srcWidth, srcHeight, buf, netWidth, netHeight);

            var tensor = new DenseTensor<float>(buf, [1, 3, netHeight, netWidth]);
            var inputs = new NamedOnnxValue[] { NamedOnnxValue.CreateFromTensor(_inputName, tensor) };

            using var results = _session.Run(inputs);
            return DecodePyramidOutputs(results, netWidth, netHeight, scoreThreshold, NmsIouThreshold);
        }
    }

    private static IReadOnlyList<FaceDetection> DecodePyramidOutputs(
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs,
        int netW,
        int netH,
        float scoreThreshold,
        float nmsIouThreshold)
    {
        var candidates = new List<FaceDetection>(16);

        for (int sIdx = 0; sIdx < s_strides.Length; sIdx++)
        {
            int stride = s_strides[sIdx];
            var cls = FindTensor(outputs, $"cls_{stride}");
            var obj = FindTensor(outputs, $"obj_{stride}");
            var bbox = FindTensor(outputs, $"bbox_{stride}");
            if (cls == null || obj == null || bbox == null) continue;

            int cols = netW / stride;
            int rows = netH / stride;
            int cells = cols * rows;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int i = r * cols + c;
                    if (i >= cells) break;

                    float clsScore = Math.Clamp(cls.GetValue(i), 0f, 1f);
                    float objScore = Math.Clamp(obj.GetValue(i), 0f, 1f);
                    float score = MathF.Sqrt(clsScore * objScore);
                    if (score < scoreThreshold) continue;

                    int bOff = i * 4;
                    float cx = (c + bbox.GetValue(bOff + 0)) * stride;
                    float cy = (r + bbox.GetValue(bOff + 1)) * stride;
                    float bw = MathF.Exp(Math.Clamp(bbox.GetValue(bOff + 2), -10f, 10f)) * stride;
                    float bh = MathF.Exp(Math.Clamp(bbox.GetValue(bOff + 3), -10f, 10f)) * stride;

                    float xNorm = Math.Clamp((cx - bw * 0.5f) / netW, 0f, 1f);
                    float yNorm = Math.Clamp((cy - bh * 0.5f) / netH, 0f, 1f);
                    float wNorm = Math.Clamp(bw / netW, 0f, 1f - xNorm);
                    float hNorm = Math.Clamp(bh / netH, 0f, 1f - yNorm);

                    if (wNorm > 0.01f && hNorm > 0.01f)
                        candidates.Add(new FaceDetection(new NormalizedRect(xNorm, yNorm, wNorm, hNorm), score));
                }
            }
        }

        if (candidates.Count <= 1) return candidates;
        return NonMaxSuppression(candidates, nmsIouThreshold);
    }

    private static Tensor<float>? FindTensor(IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs, string name)
    {
        foreach (var item in outputs)
        {
            if (string.Equals(item.Name, name, StringComparison.Ordinal))
                return item.AsTensor<float>();
        }
        return null;
    }

    public static IReadOnlyList<FaceDetection> NonMaxSuppression(List<FaceDetection> detections, float iouThreshold)
    {
        detections.Sort((a, b) => b.Score.CompareTo(a.Score));
        var kept = new List<FaceDetection>(detections.Count);

        foreach (var d in detections)
        {
            bool suppressed = false;
            foreach (var k in kept)
            {
                if (d.Box.IntersectionOverUnion(k.Box) > iouThreshold)
                {
                    suppressed = true;
                    break;
                }
            }
            if (!suppressed) kept.Add(d);
        }
        return kept;
    }

    private static void ResizeRgb24ToNchwBgrFloat(
        ReadOnlySpan<byte> rgb, int srcW, int srcH, float[] dstNchwBgr, int dstW, int dstH)
    {
        int planeSize = dstW * dstH;
        float scaleX = (float)srcW / dstW;
        float scaleY = (float)srcH / dstH;
        int srcStride = srcW * 3;

        for (int dy = 0; dy < dstH; dy++)
        {
            int sy = Math.Min(srcH - 1, (int)(dy * scaleY));
            var sRow = rgb.Slice(sy * srcStride, srcStride);
            int dRow = dy * dstW;

            for (int dx = 0; dx < dstW; dx++)
            {
                int sx = Math.Min(srcW - 1, (int)(dx * scaleX)) * 3;
                int dIdx = dRow + dx;
                // NCHW BGR [0..255] per YuNet OpenCV Zoo convention (S3)
                dstNchwBgr[dIdx] = sRow[sx + 2];                 // B
                dstNchwBgr[planeSize + dIdx] = sRow[sx + 1];     // G
                dstNchwBgr[2 * planeSize + dIdx] = sRow[sx + 0]; // R
            }
        }
    }

    internal static SessionOptions CreateSessionOptions(InferenceDevice device)
    {
        var opts = new SessionOptions
        {
            IntraOpNumThreads = 2,
            InterOpNumThreads = 1,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            EnableMemoryPattern = true,
            EnableCpuMemArena = true,
        };
        if (device == InferenceDevice.Gpu)
        {
            try { opts.AppendExecutionProvider_DML(0); }
            catch { /* graceful fallback to CPU (§7.8) */ }
        }
        return opts;
    }

    public void Dispose() => _session.Dispose();
}
