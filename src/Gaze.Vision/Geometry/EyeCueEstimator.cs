using System.Numerics;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;

namespace Gaze.Vision.Geometry;

/// <summary>
/// Computes Eye Aspect Ratio (EAR, Soukupová &amp; Čech) for blink tolerance and
/// normalized iris offset from MediaPipe 478-landmark meshes (§7.4).
/// </summary>
public sealed class EyeCueEstimator : IEyeCueEstimator
{
    public EyeCues Estimate(LandmarkResult landmarks)
    {
        if (landmarks.Points.Length < 478 * 3 || landmarks.Confidence < 0.2f)
            return EyeCues.Unknown;

        var pts = landmarks.Points;

        // Right eye: outer=33, inner=133, top=(160,158), bottom=(144,153), iris=468
        float earR = ComputeEar(pts, 33, 133, 160, 158, 144, 153);
        // Left eye: inner=362, outer=263, top=(385,387), bottom=(380,373), iris=473
        float earL = ComputeEar(pts, 362, 263, 385, 387, 380, 373);

        var (rx, ry) = ComputeIrisNormalizedOffset(pts, 33, 133, 159, 145, 468);
        var (lx, ly) = ComputeIrisNormalizedOffset(pts, 362, 263, 386, 374, 473);

        return new EyeCues
        {
            EarRight = earR,
            EarLeft = earL,
            IrisOffsetX = (rx + lx) * 0.5f,
            IrisOffsetY = (ry + ly) * 0.5f,
            Confidence = landmarks.Confidence,
            IsValid = true,
        };
    }

    private static float ComputeEar(float[] pts, int c1, int c2, int t1, int t2, int b1, int b2)
    {
        float horiz = Dist2D(pts, c1, c2);
        if (horiz < 1e-5f) return 0f;
        float v1 = Dist2D(pts, t1, b1);
        float v2 = Dist2D(pts, t2, b2);
        return (v1 + v2) / (2.0f * horiz);
    }

    private static (float OffsetX, float OffsetY) ComputeIrisNormalizedOffset(
        float[] pts, int leftEdge, int rightEdge, int topLid, int botLid, int irisIdx)
    {
        Vector2 pL = Get2D(pts, leftEdge);
        Vector2 pR = Get2D(pts, rightEdge);
        Vector2 pTop = Get2D(pts, topLid);
        Vector2 pBot = Get2D(pts, botLid);
        Vector2 iris = Get2D(pts, irisIdx);

        float eyeW = Vector2.Distance(pL, pR);
        float eyeH = Vector2.Distance(pTop, pBot);
        Vector2 eyeMid = (pL + pR) * 0.5f;
        Vector2 lidMid = (pTop + pBot) * 0.5f;

        float ox = eyeW > 1e-5f ? (iris.X - eyeMid.X) / (eyeW * 0.5f) : 0f;
        float oy = eyeH > 1e-5f ? (iris.Y - lidMid.Y) / (eyeH * 0.5f) : 0f;
        return (Math.Clamp(ox, -1f, 1f), Math.Clamp(oy, -1f, 1f));
    }

    private static Vector2 Get2D(float[] pts, int idx)
    {
        int o = idx * 3;
        return new Vector2(pts[o], pts[o + 1]);
    }

    private static float Dist2D(float[] pts, int a, int b)
        => Vector2.Distance(Get2D(pts, a), Get2D(pts, b));
}
