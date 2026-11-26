using System.Numerics;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;

namespace Gaze.Vision.Geometry;

/// <summary>
/// Pure C# SVD / Kabsch rigid 3D head-pose estimator over 7 canonical MediaPipe landmarks (§7.4).
/// Avoids native OpenCV solvePnP dependencies while yielding sub-degree accuracy.
/// Coordinates: right-handed (+X user's right/image right, +Y up, +Z toward camera).
/// </summary>
public sealed class SvdHeadPoseEstimator : IHeadPoseEstimator
{
    // 7 rigid anatomical MediaPipe FaceLandmarker indices
    private static readonly int[] s_indices = [1, 152, 263, 33, 287, 57, 10];

    // Canonical frontal anthropomorphic face coordinates (Y up, Z toward viewer, meters scaled around nose)
    private static readonly Vector3[] s_canonical =
    [
        new( 0.000f,  0.000f,  0.035f), // 1: nose tip (protruding forward +Z)
        new( 0.000f, -0.072f, -0.010f), // 152: chin
        new( 0.044f,  0.030f, -0.018f), // 263: left eye outer (image right +X)
        new(-0.044f,  0.030f, -0.018f), // 33: right eye outer (image left -X)
        new( 0.026f, -0.032f, -0.005f), // 287: left mouth corner
        new(-0.026f, -0.032f, -0.005f), // 57: right mouth corner
        new( 0.000f,  0.068f, -0.015f), // 10: forehead top
    ];

    public HeadPose Estimate(LandmarkResult landmarks, CalibrationProfile? calibration)
    {
        if (landmarks.Points.Length < 468 * 3 || landmarks.Confidence < 0.2f)
            return HeadPose.Unknown;

        var obs = new Vector3[s_indices.Length];
        for (int i = 0; i < s_indices.Length; i++)
        {
            int off = s_indices[i] * 3;
            float x = landmarks.Points[off + 0];
            float y = landmarks.Points[off + 1];
            float z = landmarks.Points[off + 2];
            // Image space has +Y down and MediaPipe z negative toward camera -> convert to +Y up, +Z toward camera
            obs[i] = new Vector3(x, -y, -z);
        }

        // Normalize scale + center both sets
        Vector3 meanC = Vector3.Zero, meanO = Vector3.Zero;
        for (int i = 0; i < obs.Length; i++)
        {
            meanC += s_canonical[i];
            meanO += obs[i];
        }
        meanC /= obs.Length;
        meanO /= obs.Length;

        double normC = 0, normO = 0;
        for (int i = 0; i < obs.Length; i++)
        {
            normC += (s_canonical[i] - meanC).LengthSquared();
            normO += (obs[i] - meanO).LengthSquared();
        }
        if (normO < 1e-8) return HeadPose.Unknown;
        float invScaleO = MathF.Sqrt((float)(normC / normO));

        // Covariance H = sum(p_c * p_o^T) -> rotation mapping canonical -> observed
        double[,] h = new double[3, 3];
        for (int i = 0; i < obs.Length; i++)
        {
            Vector3 pc = s_canonical[i] - meanC;
            Vector3 po = (obs[i] - meanO) * invScaleO;
            h[0, 0] += pc.X * po.X; h[0, 1] += pc.X * po.Y; h[0, 2] += pc.X * po.Z;
            h[1, 0] += pc.Y * po.X; h[1, 1] += pc.Y * po.Y; h[1, 2] += pc.Y * po.Z;
            h[2, 0] += pc.Z * po.X; h[2, 1] += pc.Z * po.Y; h[2, 2] += pc.Z * po.Z;
        }

        double[,] r = ComputeKabschRotation(h);

        // Extract intrinsic Tait-Bryan Y(yaw)-X(-pitch)-Z(roll) angles from R = Ry(yaw)*Rx(-pitch)*Rz(roll)
        // Standard conventions: +Yaw turns head right (+X nose shift), +Pitch looks UP (+Y nose shift, -Pitch = DOWN), +Roll tilts head CCW.
        float pitchRad = MathF.Asin(Math.Clamp((float)r[1, 2], -1f, 1f));
        float yawRad = MathF.Atan2((float)r[0, 2], (float)r[2, 2]);
        float rollRad = MathF.Atan2((float)r[1, 0], (float)r[1, 1]);

        const float rad2Deg = 180f / MathF.PI;
        float yawDeg = yawRad * rad2Deg;
        float pitchDeg = pitchRad * rad2Deg;
        float rollDeg = rollRad * rad2Deg;

        if (calibration is { IsValid: true })
        {
            yawDeg -= calibration.Neutral.Yaw;
            pitchDeg -= calibration.Neutral.Pitch;
            rollDeg -= calibration.Neutral.Roll;
        }

        return new HeadPose
        {
            Yaw = yawDeg,
            Pitch = pitchDeg,
            Roll = rollDeg,
            Confidence = landmarks.Confidence,
            IsValid = true,
        };
    }

    /// <summary>
    /// Computes closest proper rotation R = V * diag(1, 1, sign(det(V*U^T))) * U^T via 3x3 Jacobi eigensolve + SVD.
    /// </summary>
    public static double[,] ComputeKabschRotation(double[,] h)
    {
        // Symmetric M = H^T * H = V * Lambda * V^T
        double[,] m = new double[3, 3];
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
            m[i, j] = h[0, i] * h[0, j] + h[1, i] * h[1, j] + h[2, i] * h[2, j];

        double[,] v = JacobiEigenVectors(m, out double[] eig);

        // Order eigenvalues descending so singular vector axes align cleanly
        int[] order = [0, 1, 2];
        Array.Sort(order, (a, b) => eig[b].CompareTo(eig[a]));

        double[,] vSorted = new double[3, 3];
        double[] sig = new double[3];
        for (int c = 0; c < 3; c++)
        {
            int srcC = order[c];
            sig[c] = Math.Sqrt(Math.Max(0.0, eig[srcC]));
            for (int r = 0; r < 3; r++)
                vSorted[r, c] = v[r, srcC];
        }

        // U_c = H * V_c / sigma_c
        double[,] u = new double[3, 3];
        for (int c = 0; c < 2; c++)
        {
            double invS = sig[c] > 1e-9 ? 1.0 / sig[c] : 0.0;
            for (int r = 0; r < 3; r++)
                u[r, c] = (h[r, 0] * vSorted[0, c] + h[r, 1] * vSorted[1, c] + h[r, 2] * vSorted[2, c]) * invS;
        }
        // Complete right-handed/orthonormal U[:,2] = U[:,0] x U[:,1]
        u[0, 2] = u[1, 0] * u[2, 1] - u[2, 0] * u[1, 1];
        u[1, 2] = u[2, 0] * u[0, 1] - u[0, 0] * u[2, 1];
        u[2, 2] = u[0, 0] * u[1, 1] - u[1, 0] * u[0, 1];

        // Also guarantee det(V) > 0? No, R = V * D * U^T automatically aligns det(R) = +1
        double[,] rot = new double[3, 3];
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
            rot[i, j] = vSorted[i, 0] * u[j, 0] + vSorted[i, 1] * u[j, 1] + vSorted[i, 2] * u[j, 2];

        double det =
            rot[0, 0] * (rot[1, 1] * rot[2, 2] - rot[1, 2] * rot[2, 1]) -
            rot[0, 1] * (rot[1, 0] * rot[2, 2] - rot[1, 2] * rot[2, 0]) +
            rot[0, 2] * (rot[1, 0] * rot[2, 1] - rot[1, 1] * rot[2, 0]);

        if (det < 0)
        {
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                rot[i, j] = vSorted[i, 0] * u[j, 0] + vSorted[i, 1] * u[j, 1] - vSorted[i, 2] * u[j, 2];
        }

        return rot;
    }

    private static double[,] JacobiEigenVectors(double[,] aIn, out double[] diag)
    {
        double[,] a = (double[,])aIn.Clone();
        double[,] v = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };

        for (int sweep = 0; sweep < 18; sweep++)
        {
            for (int p = 0; p < 2; p++)
            for (int q = p + 1; q < 3; q++)
            {
                double apq = a[p, q];
                if (Math.Abs(apq) < 1e-12) continue;
                double tau = (a[q, q] - a[p, p]) / (2.0 * apq);
                double t = tau >= 0
                    ? 1.0 / (tau + Math.Sqrt(1.0 + tau * tau))
                    : -1.0 / (-tau + Math.Sqrt(1.0 + tau * tau));
                double c = 1.0 / Math.Sqrt(1.0 + t * t);
                double s = t * c;

                double app = a[p, p] - t * apq;
                double aqq = a[q, q] + t * apq;
                a[p, p] = app;
                a[q, q] = aqq;
                a[p, q] = 0.0;
                a[q, p] = 0.0;

                for (int k = 0; k < 3; k++)
                {
                    if (k != p && k != q)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = a[p, k] = c * akp - s * akq;
                        a[k, q] = a[q, k] = s * akp + c * akq;
                    }
                    double vkp = v[k, p], vkq = v[k, q];
                    v[k, p] = c * vkp - s * vkq;
                    v[k, q] = s * vkp + c * vkq;
                }
            }
        }

        diag = [a[0, 0], a[1, 1], a[2, 2]];
        return v;
    }
}
