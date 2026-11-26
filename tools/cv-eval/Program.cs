using System.Diagnostics;
using System.Globalization;
using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;
using Gaze.Vision.Camera;
using Gaze.Vision.Geometry;
using Gaze.Vision.Inference;
using Gaze.Vision.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;

namespace Gaze.CvEval;

public record LatencyStats(
    double Mean,
    double Median,
    double P90,
    double P95,
    double P99,
    double Min,
    double Max,
    double StdDev);

public record AllocationStats(
    int TotalFrames,
    int Gen0Collections,
    int Gen1Collections,
    int Gen2Collections,
    long TotalAllocatedBytes,
    double BytesPerFrame);

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Any(a => a.Equals("--inspect-models", StringComparison.OrdinalIgnoreCase)))
        {
            var verifiedModels = ModelManifestVerifier.VerifyAndResolve();
            foreach (string path in new[] { verifiedModels.YuNetPath, verifiedModels.LandmarkerPath })
            {
                using var session = new InferenceSession(path);
                Console.WriteLine($"=== {Path.GetFileName(path)}");
                foreach (var kv in session.InputMetadata)
                    Console.WriteLine($"  IN  {kv.Key} : [{string.Join(", ", kv.Value.Dimensions)}] ({kv.Value.ElementType})");
                foreach (var kv in session.OutputMetadata)
                    Console.WriteLine($"  OUT {kv.Key} : [{string.Join(", ", kv.Value.Dimensions)}] ({kv.Value.ElementType})");
            }
            return 0;
        }

        var verified = ModelManifestVerifier.VerifyAndResolve();

        if (args.Any(a => a.Equals("--perf-bench", StringComparison.OrdinalIgnoreCase)))
        {
            string outDir = "tools/perf/results";
            int outIdx = Array.FindIndex(args, a => a.Equals("--out-dir", StringComparison.OrdinalIgnoreCase));
            if (outIdx >= 0 && outIdx + 1 < args.Length)
                outDir = args[outIdx + 1];

            return RunPerfBenchmark(verified, outDir);
        }

        Console.WriteLine("=== GAZE M6 Computer Vision Evaluation & Latency Benchmark ===");
        Console.WriteLine($"Manifest SHA-256 Verified: {verified.ManifestHash}");
        Console.WriteLine($"  YuNet     : {Path.GetFileName(verified.YuNetPath)} ({new FileInfo(verified.YuNetPath).Length:N0} bytes)");
        Console.WriteLine($"  Landmarker: {Path.GetFileName(verified.LandmarkerPath)} ({new FileInfo(verified.LandmarkerPath).Length:N0} bytes)");

        using var yunet = new YuNetFaceDetector(verified.YuNetPath, InferenceDevice.Cpu);
        using var landmarker = new MediaPipeFaceLandmarker(verified.LandmarkerPath, InferenceDevice.Cpu);
        var qualityAssessor = new FrameQualityAssessor();
        var scheduler = new AdaptiveFrameScheduler();

        // Synthetic 640x480 textured pattern (allocation-free test buffer)
        const int w = 640, h = 480;
        byte[] rgb = new byte[w * h * 3];
        for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)((i * 31) % 210 + 20);
        var roi = new NormalizedRect(0.35f, 0.25f, 0.30f, 0.35f);

        // Warmup
        for (int i = 0; i < 10; i++)
        {
            yunet.Detect(rgb, w, h);
            yunet.DetectFarSweep(rgb, w, h);
            landmarker.Estimate(rgb, w, h, roi);
            scheduler.DetectMotion(rgb, w, h, out _);
            qualityAssessor.Assess(rgb, w, h, Array.Empty<TrackedFace>(), i);
        }

        const int N = 100;
        var y320 = Benchmark(N, () => yunet.Detect(rgb, w, h));
        var y640 = Benchmark(N, () => yunet.DetectFarSweep(rgb, w, h));
        var lm256 = Benchmark(N, () => landmarker.Estimate(rgb, w, h, roi));
        var gateQual = Benchmark(N, () =>
        {
            scheduler.DetectMotion(rgb, w, h, out _);
            qualityAssessor.Assess(rgb, w, h, Array.Empty<TrackedFace>(), 12345);
        });

        Console.WriteLine("\n--- ONNX Runtime CPU Latency (100 runs after 10 warmup) ---");
        PrintStats("YuNet 320x256 (Primary)", y320);
        PrintStats("YuNet 640x480 (FarSweep)", y640);
        PrintStats("MediaPipe Landmarker 256x256", lm256);
        PrintStats("MotionGate (64x36) + QualityAssessor", gateQual);

        // Synthetic SVD Pose Recovery Accuracy
        var (exactMae, noisyMae, maxErr) = EvaluateSyntheticPoseGrid();
        Console.WriteLine("\n--- 3D Rigid SVD Pose Recovery (125 rotations: Yaw ±45°, Pitch ±35°, Roll ±30°) ---");
        Console.WriteLine($"  Exact landmarks MAE : {exactMae:F4} deg (max {maxErr:F4} deg)");
        Console.WriteLine($"  Noisy (±1.5e-3) MAE : {noisyMae:F4} deg");

        if (args.Any(a => a.Equals("--camera", StringComparison.OrdinalIgnoreCase)))
        {
            await RunSingleCameraProbeAsync(verified);
        }

        return 0;
    }

    private static int RunPerfBenchmark(VerifiedModels verified, string outDir)
    {
        Console.WriteLine("=== GAZE M10 Performance & Latency Benchmark Harness ===");
        Console.WriteLine($"Output Directory: {Path.GetFullPath(outDir)}");
        Directory.CreateDirectory(outDir);

        using var yunet = new YuNetFaceDetector(verified.YuNetPath, InferenceDevice.Cpu);
        using var landmarker = new MediaPipeFaceLandmarker(verified.LandmarkerPath, InferenceDevice.Cpu);
        var qualityAssessor = new FrameQualityAssessor();
        var scheduler = new AdaptiveFrameScheduler();
        var poseEstimator = new SvdHeadPoseEstimator();
        var eyeEstimator = new EyeCueEstimator();
        var poseFilter = new OneEuroPoseFilter();
        using var pipeline = VisionPipeline.CreateDefault();
        var settings = new GazeSettings();

        const int w = 640, h = 480;
        byte[] rgb = new byte[w * h * 3];
        for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)((i * 43) % 230 + 15);
        var roi = new NormalizedRect(0.35f, 0.25f, 0.30f, 0.35f);

        // Landmark test array for geometry estimators
        float[] sampleLandmarks = new float[478 * 3];
        for (int i = 0; i < 478; i++)
        {
            sampleLandmarks[i * 3 + 0] = 0.5f + (float)Math.Sin(i * 0.1) * 0.15f;
            sampleLandmarks[i * 3 + 1] = 0.5f + (float)Math.Cos(i * 0.1) * 0.15f;
            sampleLandmarks[i * 3 + 2] = (float)Math.Sin(i * 0.2) * 0.05f;
        }
        var lmRes = new LandmarkResult { Points = sampleLandmarks, Confidence = 0.95f };

        // Warmup (30 runs across all components)
        Console.WriteLine("Warming up inference sessions and caches (30 runs)...");
        for (int i = 0; i < 30; i++)
        {
            yunet.Detect(rgb, w, h);
            yunet.DetectFarSweep(rgb, w, h);
            landmarker.Estimate(rgb, w, h, roi);
            scheduler.DetectMotion(rgb, w, h, out _);
            qualityAssessor.Assess(rgb, w, h, Array.Empty<TrackedFace>(), i);
            var pose = poseEstimator.Estimate(lmRes, null);
            eyeEstimator.Estimate(lmRes);
            poseFilter.Filter(pose.Yaw, pose.Pitch, pose.Roll, (long)i * 666666);
            pipeline.TryProcessFrame(rgb, w, h, (long)i * 666666, i, CameraState.Streaming, VisionMode.Stable, null, settings, out _);
        }

        const int N = 300;
        Console.WriteLine($"Executing {N} benchmark iterations per component...");

        var benchmarks = new List<(string Name, LatencyStats Stats)>();

        void RunAndRecord(string name, Action action)
        {
            var stats = BenchmarkDetailed(N, action);
            benchmarks.Add((name, stats));
            Console.WriteLine($"  {name,-40} | mean={stats.Mean,6:F2}ms | p50={stats.Median,6:F2}ms | p90={stats.P90,6:F2}ms | p95={stats.P95,6:F2}ms | p99={stats.P99,6:F2}ms | std={stats.StdDev,5:F2}ms");
        }

        RunAndRecord("YuNet Face Detection (320x256 Primary)", () => yunet.Detect(rgb, w, h));
        RunAndRecord("YuNet FarSweep Detection (640x480)", () => yunet.DetectFarSweep(rgb, w, h));
        RunAndRecord("MediaPipe 478 Mesh (256x256 ROI)", () => landmarker.Estimate(rgb, w, h, roi));
        RunAndRecord("3D Rigid SVD Pose Estimator", () => poseEstimator.Estimate(lmRes, null));
        RunAndRecord("Eye Cue & EAR Estimator", () => eyeEstimator.Estimate(lmRes));
        RunAndRecord("1-Euro Adaptive Pose Filter", () => poseFilter.Filter(10f, -5f, 2f, 1000L));
        RunAndRecord("Motion Gate (64x36 Subsampled Luma)", () => scheduler.DetectMotion(rgb, w, h, out _));
        RunAndRecord("Frame Quality Assessor (Laplacian+Luma)", () => qualityAssessor.Assess(rgb, w, h, Array.Empty<TrackedFace>(), 500));
        RunAndRecord("Full VisionPipeline (Stable Mode)", () =>
        {
            pipeline.TryProcessFrame(rgb, w, h, 200000000L, 500, CameraState.Streaming, VisionMode.Stable, null, settings, out _);
        });
        RunAndRecord("Full VisionPipeline (Alert / FarSweep)", () =>
        {
            pipeline.TryProcessFrame(rgb, w, h, 200000000L, 500, CameraState.Streaming, VisionMode.Alert, null, settings, out _);
        });

        // Write latencies.csv
        string latCsvPath = Path.Combine(outDir, "latencies.csv");
        using (var sw = new StreamWriter(latCsvPath, false))
        {
            sw.WriteLine("Benchmark,MeanMs,MedianMs,P90Ms,P95Ms,P99Ms,MinMs,MaxMs,StdDevMs");
            foreach (var (name, s) in benchmarks)
            {
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "\"{0}\",{1:F4},{2:F4},{3:F4},{4:F4},{5:F4},{6:F4},{7:F4},{8:F4}",
                    name, s.Mean, s.Median, s.P90, s.P95, s.P99, s.Min, s.Max, s.StdDev));
            }
        }
        Console.WriteLine($"\nLatency results written to: {latCsvPath}");

        // Allocation & Memory Verification on Hot Path (1,000 frames)
        Console.WriteLine("\nExecuting Hot-Path Zero-Allocation Verification (1,000 frames)...");
        var allocStats = MeasureAllocations(1000);
        Console.WriteLine($"  Total Frames        : {allocStats.TotalFrames:N0}");
        Console.WriteLine($"  Gen0 Collections    : {allocStats.Gen0Collections}");
        Console.WriteLine($"  Gen1 Collections    : {allocStats.Gen1Collections}");
        Console.WriteLine($"  Gen2 Collections    : {allocStats.Gen2Collections}");
        Console.WriteLine($"  Total Bytes Alloc   : {allocStats.TotalAllocatedBytes:N0} bytes ({allocStats.BytesPerFrame:F1} B/frame)");

        string allocCsvPath = Path.Combine(outDir, "allocations.csv");
        using (var sw = new StreamWriter(allocCsvPath, false))
        {
            sw.WriteLine("TotalFrames,Gen0Collections,Gen1Collections,Gen2Collections,TotalAllocatedBytes,BytesPerFrame");
            sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5:F2}",
                allocStats.TotalFrames, allocStats.Gen0Collections, allocStats.Gen1Collections,
                allocStats.Gen2Collections, allocStats.TotalAllocatedBytes, allocStats.BytesPerFrame));
        }
        Console.WriteLine($"Allocation results written to: {allocCsvPath}");

        return 0;
    }

    private static LatencyStats BenchmarkDetailed(int n, Action act)
    {
        double[] samples = new double[n];
        for (int i = 0; i < n; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            act();
            samples[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }
        Array.Sort(samples);
        double mean = samples.Average();
        double sumSqDiff = samples.Sum(s => (s - mean) * (s - mean));
        double stdDev = Math.Sqrt(sumSqDiff / n);
        return new LatencyStats(
            Mean: mean,
            Median: samples[n / 2],
            P90: samples[(int)(n * 0.90)],
            P95: samples[(int)(n * 0.95)],
            P99: samples[(int)(n * 0.99)],
            Min: samples[0],
            Max: samples[^1],
            StdDev: stdDev);
    }

    private static AllocationStats MeasureAllocations(int frames)
    {
        var pipeline = VisionPipeline.CreateDefault();
        var settings = new GazeSettings();
        byte[] rgb = new byte[640 * 480 * 3];
        for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)((i * 37) % 255);

        // Warm up pipeline internal pools
        for (int i = 0; i < 50; i++)
        {
            pipeline.TryProcessFrame(rgb, 640, 480, (long)i * 666666, i, CameraState.Streaming, VisionMode.Stable, null, settings, out _);
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        int g0Before = GC.CollectionCount(0);
        int g1Before = GC.CollectionCount(1);
        int g2Before = GC.CollectionCount(2);
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < frames; i++)
        {
            pipeline.TryProcessFrame(rgb, 640, 480, 100000000L + (long)i * 666666, 100 + i, CameraState.Streaming, VisionMode.Stable, null, settings, out _);
        }

        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        int g0After = GC.CollectionCount(0);
        int g1After = GC.CollectionCount(1);
        int g2After = GC.CollectionCount(2);

        pipeline.Dispose();

        return new AllocationStats(
            TotalFrames: frames,
            Gen0Collections: g0After - g0Before,
            Gen1Collections: g1After - g1Before,
            Gen2Collections: g2After - g2Before,
            TotalAllocatedBytes: bytesAfter - bytesBefore,
            BytesPerFrame: (double)(bytesAfter - bytesBefore) / frames);
    }

    private static (double MeanMs, double P50Ms, double P95Ms) Benchmark(int n, Action act)
    {
        double[] samples = new double[n];
        for (int i = 0; i < n; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            act();
            samples[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }
        Array.Sort(samples);
        return (samples.Average(), samples[n / 2], samples[(int)(n * 0.95)]);
    }

    private static void PrintStats(string label, (double MeanMs, double P50Ms, double P95Ms) s)
        => Console.WriteLine($"  {label,-36}: mean={s.MeanMs,6:F2} ms | p50={s.P50Ms,6:F2} ms | p95={s.P95Ms,6:F2} ms");

    private static (double ExactMae, double NoisyMae, double MaxErr) EvaluateSyntheticPoseGrid()
    {
        var est = new SvdHeadPoseEstimator();
        float[] yaws = [-45f, -25f, 0f, 25f, 45f];
        float[] pitches = [-35f, -18f, 0f, 18f, 35f];
        float[] rolls = [-30f, -15f, 0f, 15f, 30f];

        double exactSum = 0, noisySum = 0, maxErr = 0;
        int cnt = 0;
        const float d2r = MathF.PI / 180f;

        (int Idx, System.Numerics.Vector3 P)[] canon =
        [
            (1,   new( 0.000f,  0.000f,  0.035f)),
            (152, new( 0.000f, -0.072f, -0.010f)),
            (263, new( 0.044f,  0.030f, -0.018f)),
            (33,  new(-0.044f,  0.030f, -0.018f)),
            (287, new( 0.026f, -0.032f, -0.005f)),
            (57,  new(-0.026f, -0.032f, -0.005f)),
            (10,  new( 0.000f,  0.068f, -0.015f)),
        ];

        var rng = new Random(77);
        foreach (float y in yaws)
        foreach (float p in pitches)
        foreach (float r in rolls)
        {
            float cy = MathF.Cos(y * d2r), sy = MathF.Sin(y * d2r);
            float cp = MathF.Cos(-p * d2r), sp = MathF.Sin(-p * d2r);
            float cr = MathF.Cos(r * d2r), sr = MathF.Sin(r * d2r);

            float r00 = cy * cr + sy * sp * sr, r01 = -cy * sr + sy * sp * cr, r02 = sy * cp;
            float r10 = cp * sr,                r11 = cp * cr,                 r12 = -sp;
            float r20 = -sy * cr + cy * sp * sr, r21 = sy * sr + cy * sp * cr, r22 = cy * cp;

            float[] exactPts = new float[478 * 3];
            float[] noisyPts = new float[478 * 3];
            foreach (var (idx, cp3) in canon)
            {
                float vx = r00 * cp3.X + r01 * cp3.Y + r02 * cp3.Z;
                float vy = r10 * cp3.X + r11 * cp3.Y + r12 * cp3.Z;
                float vz = r20 * cp3.X + r21 * cp3.Y + r22 * cp3.Z;
                int off = idx * 3;
                exactPts[off + 0] = 0.5f + vx * 1.8f;
                exactPts[off + 1] = 0.5f - vy * 1.8f;
                exactPts[off + 2] = -vz * 1.8f;

                noisyPts[off + 0] = 0.5f + (vx + (float)(rng.NextDouble() * 2 - 1) * 0.0015f) * 1.8f;
                noisyPts[off + 1] = 0.5f - (vy + (float)(rng.NextDouble() * 2 - 1) * 0.0015f) * 1.8f;
                noisyPts[off + 2] = -(vz + (float)(rng.NextDouble() * 2 - 1) * 0.0015f) * 1.8f;
            }

            var ePose = est.Estimate(new LandmarkResult { Points = exactPts, Confidence = 1f }, null);
            var nPose = est.Estimate(new LandmarkResult { Points = noisyPts, Confidence = 1f }, null);

            double err = (Math.Abs(ePose.Yaw - y) + Math.Abs(ePose.Pitch - p) + Math.Abs(ePose.Roll - r)) / 3.0;
            exactSum += err;
            maxErr = Math.Max(maxErr, Math.Max(Math.Abs(ePose.Yaw - y), Math.Max(Math.Abs(ePose.Pitch - p), Math.Abs(ePose.Roll - r))));
            noisySum += (Math.Abs(nPose.Yaw - y) + Math.Abs(nPose.Pitch - p) + Math.Abs(nPose.Roll - r)) / 3.0;
            cnt++;
        }

        return (exactSum / cnt, noisySum / cnt, maxErr);
    }

    private static async Task RunSingleCameraProbeAsync(VerifiedModels verified)
    {
        Console.WriteLine("\n--- Live Camera Probe (--camera, numeric output only) ---");
        var cams = await CameraEnumerator.ListCamerasAsync();
        if (cams.Count == 0)
        {
            Console.WriteLine("  No cameras enumerated.");
            return;
        }
        var cam = cams[0];
        Console.WriteLine($"  Using: {cam.DisplayName} ({cam.Id})");
        var settings = new GazeSettings();
        settings.System.CameraId = cam.Id;
        using var pipeline = VisionPipeline.CreateDefault();
        using var src = new MediaFrameCameraSource(new SystemClock(), settings, NullLogger<MediaFrameCameraSource>.Instance);
        var gotFrames = new TaskCompletionSource();
        int count = 0;

        src.FrameArrived += (_, f) =>
        {
            if (pipeline.TryProcessFrame(f.RgbData, f.Width, f.Height, f.TimestampTicks, f.FrameSeq, CameraState.Streaming, VisionMode.Active, null, settings, out var obs) && obs != null)
            {
                count++;
                Console.WriteLine($"  Frame #{obs.FrameSeq} {f.Width}x{f.Height} | faces={obs.Faces.Count} | q={obs.Quality.Overall:F2} (bright={obs.Quality.Brightness:F2}, sharp={obs.Quality.Sharpness:F2}) | infer={obs.InferenceMs:F1}ms | pose={(obs.Primary?.Pose.IsValid == true ? $"({obs.Primary.Pose.Yaw:F1},{obs.Primary.Pose.Pitch:F1},{obs.Primary.Pose.Roll:F1})" : "none")}");
                if (count >= 5) gotFrames.TrySetResult();
            }
        };

        await src.StartAsync(CancellationToken.None);
        await Task.WhenAny(gotFrames.Task, Task.Delay(3500));
        await src.StopAsync();
    }
}
