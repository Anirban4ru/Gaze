using System.Numerics;
using FluentAssertions;
using Gaze.Core.Config;
using Gaze.Vision.Abstractions;
using Gaze.Vision.Geometry;
using Xunit;

namespace Gaze.Vision.Tests;

public class GeometryTests
{
    private static readonly (int Index, Vector3 Canonical)[] CanonicalRigidPoints =
    [
        (1,   new( 0.000f,  0.000f,  0.035f)),
        (152, new( 0.000f, -0.072f, -0.010f)),
        (263, new( 0.044f,  0.030f, -0.018f)),
        (33,  new(-0.044f,  0.030f, -0.018f)),
        (287, new( 0.026f, -0.032f, -0.005f)),
        (57,  new(-0.026f, -0.032f, -0.005f)),
        (10,  new( 0.000f,  0.068f, -0.015f)),
    ];

    /// <summary>
    /// Builds synthetic MediaPipe 478-point landmark array rotated by intrinsic Ry(yaw)*Rx(-pitch)*Rz(roll)
    /// matching SvdHeadPoseEstimator's sign convention (+Yaw right, +Pitch up, -Pitch down, +Roll CCW).
    /// </summary>
    public static LandmarkResult CreateRotatedSyntheticLandmarks(
        float yawDeg,
        float pitchDeg,
        float rollDeg,
        float scale = 1.8f,
        float noiseAmplitude = 0f,
        int seed = 42)
    {
        const float d2r = MathF.PI / 180f;
        var ry = Matrix4x4.CreateRotationY(yawDeg * d2r);
        var rx = Matrix4x4.CreateRotationX(-pitchDeg * d2r);
        var rz = Matrix4x4.CreateRotationZ(rollDeg * d2r);
        // Column-vector product R = Ry * Rx * Rz -> System.Numerics uses row vectors, so transpose order for Transform(v, M)
        // Instead compute rotation matrix explicitly via basis vectors:
        float cy = MathF.Cos(yawDeg * d2r), sy = MathF.Sin(yawDeg * d2r);
        float cp = MathF.Cos(-pitchDeg * d2r), sp = MathF.Sin(-pitchDeg * d2r);
        float cr = MathF.Cos(rollDeg * d2r), sr = MathF.Sin(rollDeg * d2r);

        // R = Ry * Rx * Rz (applied to column vector)
        float r00 = cy * cr + sy * sp * sr;
        float r01 = -cy * sr + sy * sp * cr;
        float r02 = sy * cp;
        float r10 = cp * sr;
        float r11 = cp * cr;
        float r12 = -sp; // note: sp = sin(-pitch) = -sin(pitch) => r12 = +sin(pitch)!
        float r20 = -sy * cr + cy * sp * sr;
        float r21 = sy * sr + cy * sp * cr;
        float r22 = cy * cp;
        _ = (ry, rx, rz);

        float[] pts = new float[478 * 3];
        var rng = new Random(seed);

        foreach (var (idx, p) in CanonicalRigidPoints)
        {
            float vx = r00 * p.X + r01 * p.Y + r02 * p.Z;
            float vy = r10 * p.X + r11 * p.Y + r12 * p.Z;
            float vz = r20 * p.X + r21 * p.Y + r22 * p.Z;

            if (noiseAmplitude > 0f)
            {
                vx += (float)(rng.NextDouble() * 2 - 1) * noiseAmplitude;
                vy += (float)(rng.NextDouble() * 2 - 1) * noiseAmplitude;
                vz += (float)(rng.NextDouble() * 2 - 1) * noiseAmplitude;
            }

            // Convert world (+Y up, +Z toward camera) -> normalized MediaPipe image coords (+Y down, z negative toward camera)
            int off = idx * 3;
            pts[off + 0] = 0.5f + vx * scale;
            pts[off + 1] = 0.5f - vy * scale;
            pts[off + 2] = -vz * scale;
        }

        return new LandmarkResult { Points = pts, Confidence = 0.99f };
    }

    [Fact]
    public void SvdHeadPose_RecoversFull3DRotationGrid_SubDegreeAccuracyAndExactSigns()
    {
        var est = new SvdHeadPoseEstimator();
        float[] yaws = [-45f, -25f, 0f, 25f, 45f];
        float[] pitches = [-35f, -18f, 0f, 18f, 35f];
        float[] rolls = [-30f, -15f, 0f, 15f, 30f];

        double totalAbsErr = 0;
        int count = 0;

        foreach (float y in yaws)
        foreach (float p in pitches)
        foreach (float r in rolls)
        {
            var lm = CreateRotatedSyntheticLandmarks(y, p, r);
            var pose = est.Estimate(lm, calibration: null);

            pose.IsValid.Should().BeTrue();
            pose.Yaw.Should().BeApproximately(y, 0.25f);
            pose.Pitch.Should().BeApproximately(p, 0.25f);
            pose.Roll.Should().BeApproximately(r, 0.25f);

            totalAbsErr += Math.Abs(pose.Yaw - y) + Math.Abs(pose.Pitch - p) + Math.Abs(pose.Roll - r);
            count += 3;
        }

        (totalAbsErr / count).Should().BeLessThan(0.1);
    }

    [Fact]
    public void SvdHeadPose_WithSyntheticJitter_StaysWithinTolerance_AndHonorsCalibrationNeutral()
    {
        var est = new SvdHeadPoseEstimator();
        var cal = new CalibrationProfile
        {
            IsValid = true,
            Neutral = new NeutralPose { Yaw = 4.0f, Pitch = -3.0f, Roll = 1.0f },
        };

        double absErr = 0;
        int n = 0;
        for (int trial = 0; trial < 20; trial++)
        {
            var lm = CreateRotatedSyntheticLandmarks(24f, -13f, 6f, scale: 1.8f, noiseAmplitude: 0.0015f, seed: 100 + trial);
            var pose = est.Estimate(lm, cal);
            absErr += Math.Abs(pose.Yaw - 20f) + Math.Abs(pose.Pitch - (-10f)) + Math.Abs(pose.Roll - 5f);
            n += 3;
        }

        (absErr / n).Should().BeLessThan(2.5);
    }

    [Fact]
    public void EyeCueEstimator_ComputesEarBlinkContrastAndIrisOffsetDirection()
    {
        var est = new EyeCueEstimator();

        // Open eyes + iris shifted right (+X)
        var openPts = new float[478 * 3];
        Set2D(openPts, 33, 0.30f, 0.40f);
        Set2D(openPts, 133, 0.40f, 0.40f);
        Set2D(openPts, 160, 0.33f, 0.382f);
        Set2D(openPts, 158, 0.37f, 0.382f);
        Set2D(openPts, 144, 0.33f, 0.418f);
        Set2D(openPts, 153, 0.37f, 0.418f);
        Set2D(openPts, 159, 0.35f, 0.382f);
        Set2D(openPts, 145, 0.35f, 0.418f);
        Set2D(openPts, 468, 0.375f, 0.40f); // shifted +X right

        Set2D(openPts, 362, 0.60f, 0.40f);
        Set2D(openPts, 263, 0.70f, 0.40f);
        Set2D(openPts, 385, 0.63f, 0.382f);
        Set2D(openPts, 387, 0.67f, 0.382f);
        Set2D(openPts, 380, 0.63f, 0.418f);
        Set2D(openPts, 373, 0.67f, 0.418f);
        Set2D(openPts, 386, 0.65f, 0.382f);
        Set2D(openPts, 374, 0.65f, 0.418f);
        Set2D(openPts, 473, 0.675f, 0.40f);

        var openRes = est.Estimate(new LandmarkResult { Points = openPts, Confidence = 0.95f });
        openRes.IsValid.Should().BeTrue();
        openRes.EarRight.Should().BeGreaterThan(0.28f);
        openRes.EarLeft.Should().BeGreaterThan(0.28f);
        openRes.IrisOffsetX.Should().BeGreaterThan(0.35f);

        // Closed eyes -> EAR drops low
        var closedPts = (float[])openPts.Clone();
        Set2D(closedPts, 160, 0.33f, 0.398f);
        Set2D(closedPts, 158, 0.37f, 0.398f);
        Set2D(closedPts, 144, 0.33f, 0.402f);
        Set2D(closedPts, 153, 0.37f, 0.402f);
        Set2D(closedPts, 385, 0.63f, 0.398f);
        Set2D(closedPts, 387, 0.67f, 0.398f);
        Set2D(closedPts, 380, 0.63f, 0.402f);
        Set2D(closedPts, 373, 0.67f, 0.402f);

        var closedRes = est.Estimate(new LandmarkResult { Points = closedPts, Confidence = 0.95f });
        closedRes.EarRight.Should().BeLessThan(0.10f);
        closedRes.EarLeft.Should().BeLessThan(0.10f);
    }

    [Fact]
    public void OneEuroPoseFilter_DampensStaticJitterYetTracksRapidTurns()
    {
        var filter = new OneEuroPoseFilter();
        long ticks = TimeSpan.TicksPerSecond;
        long dt = TimeSpan.TicksPerSecond / 15;

        var rawJitter = new List<float>();
        var filtered = new List<float>();
        for (int i = 0; i < 30; i++)
        {
            float raw = (i % 2 == 0 ? 1.8f : -1.8f);
            rawJitter.Add(raw);
            var (fy, _, _) = filter.Filter(raw, 0f, 0f, ticks);
            filtered.Add(fy);
            ticks += dt;
        }

        double maxRaw = rawJitter.Skip(5).Max(Math.Abs);
        double maxFilt = filtered.Skip(5).Max(Math.Abs);
        maxFilt.Should().BeLessThan(maxRaw * 0.5);

        // Sudden 35-degree turn should track rapidly without lagging behind for seconds
        float afterTurn = 0f;
        for (int i = 0; i < 8; i++)
        {
            (afterTurn, _, _) = filter.Filter(35f, 0f, 0f, ticks);
            ticks += dt;
        }
        afterTurn.Should().BeGreaterThan(28f);
    }

    private static void Set2D(float[] pts, int idx, float x, float y)
    {
        int o = idx * 3;
        pts[o + 0] = x;
        pts[o + 1] = y;
        pts[o + 2] = 0f;
    }
}
