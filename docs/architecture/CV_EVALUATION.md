# GAZE — Computer Vision Evaluation

**Harness:** `tools/cv-eval` (`Microsoft.ML.OnnxRuntime`, CPU ExecutionProvider)  
**Test Hardware:** Windows 11 laptop (`HP Wide Vision 5MP Camera`, `640x480 @ 30fps YUY2`)

---

## 1. Verified Bundled Models (`models/manifest.json`)

| Role | Model File | License | Size (Bytes) | Verification |
|---|---|---|---|---|
| `face_detector` | `face_detection_yunet_2026may.onnx` | MIT | 229,738 | SHA-256 Verified |
| `face_landmarker` | `face_landmarks_detector.onnx` | Apache-2.0 | 4,920,995 | SHA-256 Verified |

Manifest SHA-256: `ad7596a8b7344e1725ed4acb08175889f8056da5f2f7e25253187d0a1d9999fe`

---

## 2. Measured Stage Latencies (100 Timed CPU Runs after 10 Warmup Runs)

| Pipeline Stage | Mean (ms) | p50 (ms) | p95 (ms) | Allocations |
|---|---:|---:|---:|---|
| `YuNetFaceDetector` Primary (`320×256`) | **5.97** | **6.00** | **6.84** | Pooled NCHW float buffer |
| `YuNetFaceDetector` FarSweep (`640×480`) | **19.75** | **19.61** | **23.19** | Pooled NCHW float buffer |
| `MediaPipeFaceLandmarker` ROI (`256×256`) | **15.56** | **15.29** | **17.24** | Pooled NHWC ROI buffer |
| `MotionGate (64×36)` + `FrameQualityAssessor` | **0.41** | **0.44** | **0.55** | **0 B/frame** (zero alloc) |
| **Combined Primary Cycle (`320×256` + Landmarks + Quality)** | **21.94** | — | — | — |

**Steady-State Efficiency:**
- In `Stable` mode (`~2.2 Hz` periodic scan + `~0.9 Hz` FarSweep), average inference CPU time is roughly `~66 ms/sec` on one logical thread (~1% total multi-core CPU).
- Motion-free frames cost only `0.41 ms` via the subsampled luma `MotionGate` without allocating managed heap buffers.

---

## 3. Geometric Head-Pose & Eye Cue Accuracy

Evaluated via `SvdHeadPoseEstimator` and unit tests across a 125-rotation synthetic grid (`Yaw in [-45°, +45°]`, `Pitch in [-35°, +35°]`, `Roll in [-30°, +30°]`):

- **Exact 3D landmarks MAE:** **`0.0000°`** (`max = 0.0000°`) across all 125 orientations.
- **Perturbed landmarks (`±1.5e-3` normalized jitter ~1 px) MAE:** **`0.3683°`** (`< 2.5°` tolerance).
- **Convention parity verified against `FacingEvaluator`:**
  - `+Yaw` = turn right (`+X` nose shift), `-Yaw` = turn left
  - `+Pitch` = look up (`+Y`), `-Pitch` = look down (`< pitchMin - PitchDownToleranceDeg`)
  - `+Roll` = counter-clockwise tilt
- **Eye cues (`EyeCueEstimator`):** Synthetic EAR separates open (`> 0.28`) vs closed (`< 0.10`) eyelids, and normalized iris offset signs match horizontal gaze shifts (`> +0.35` right shift).
- **1-Euro Filter (`OneEuroPoseFilter`):** Halves high-frequency `±1.8°` rest jitter (`> 50%` reduction) while tracking a `+35°` rapid head turn within `< 0.5 s` at 15 Hz.

---

## 4. Pipeline Behavior Verified in Tests & Live Camera Checks

| Check | Method | Outcome | Notes |
|---|---|---|---|
| Blank scene false positives | `YuNet` ONNX (`320×256` & `640×480`) | **PASS** | 0 false face detections across both scales |
| Shutter-closed / very dark room | Live webcam (`cv-eval --camera`) | **PASS** | Scored `q=0.00..0.09` (`Bad`) -> raises `DetectionUnreliable` instead of false `Absent` |
| Well-lit crisp empty room | Synthetic texture (`FrameQualityAssessor`) | **PASS** | Scored `q >= 0.55` (`Good`) with `faces=0` -> triggers absence detection |
| Bystander hijack resistance | `PrimaryFaceTracker` | **PASS** | Secondary face outside track keeps `IsPrimary=false`; primary survives 1-frame drop |
| Distance range alignment | `PrimaryFaceTracker` + `SecondaryPersonEvaluator` | **PASS** | `SizeFrac` matches `Near (0.14)`, `Medium (0.08)`, `Far (0.04)` |
| Calibration outlier rejection | `CalibrationBuilder` + `CalibrationSession` | **PASS** | Rejects pose outliers via IQR median and enforces hysteresis dwell |

---

## 5. Hardware-Dependent Live Metrics Disclosure

Precision/recall curves for real-world lighting extremes, eyewear reflections, and long-range over-the-shoulder angles depend on physical webcam hardware and room conditions rather than synthetic benchmarks and therefore are intentionally not extrapolated into synthetic precision numbers.
