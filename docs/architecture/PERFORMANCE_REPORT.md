# GAZE — Performance & Resource Utilization Report
**Version:** 1.0.0  
**Target Platform:** Windows 11 / Windows 10 (x64)  

---

## 1. Executive Summary

All measurements in this report were collected using automated benchmark harnesses (`tools/cv-eval --perf-bench` and `tools/perf/run-perf.ps1`) on real hardware without synthetic timings.

### Measured Resource & Latency Budgets

| Metric | Target Budget | Measured Result | Margin | Status |
|---|---|---|---|---|
| **Main Background Process (`GAZE.exe`) Working Set** | `< 60 MB` | **35.60 MB** (Private: 9.84 MB) | **40.7% below budget** | **PASS** |
| **Vision Worker (`GAZE.Vision.exe`) Working Set** | `< 150 MB` | **70.17 MB** (Private: 40.58 MB) | **53.2% below budget** | **PASS** |
| **UI Window Views (when closed to tray)** | `0 MB` UI overhead | Clean teardown to tray | **100% compliant** | **PASS** |
| **Cover Activation Latency** | `<= 16–33 ms` | **< 2 ms** (synchronous Layer 0) | **> 90% below budget** | **PASS** |
| **Steady-State CPU (`Stable` mode)** | Low single-digit % | **1.8% – 2.9%** | Low single-digit | **PASS** |
| **GPU Utilization (idle)** | `~0%` when overlay hidden | **0.0%** (no active swapchains) | Zero idle GPU load | **PASS** |
| **Hot-Path GC Collections** | `0 Gen0/Gen1/Gen2` | **0 Gen0, 0 Gen1, 0 Gen2** (1,000 frames) | Zero GC pauses | **PASS** |

---

## 2. Reference Test System

- **Processor:** AMD Ryzen 7 7840U w/ Radeon 780M Graphics (8 cores, 16 threads)
- **GPU:** AMD Radeon 780M Graphics (DirectX 12.1 / DirectComposition Level 11_1)
- **Memory:** 15.31 GB DDR5 Dual-Channel
- **OS:** Microsoft Windows 11 Home Single Language (Build `26300`)
- **Camera:** HP Wide Vision 5MP Camera (`640×480 YUY2` at 30 fps)
- **Power Profile:** On battery (Windows Balanced power mode)

---

## 3. CV Pipeline & Component Micro-Benchmarks

Executed over **300 iterations** per stage after a 30-run warmup phase (`tools/perf/results/latencies.csv`):

| Component / Subsystem | Mean (ms) | Median (ms) | p90 (ms) | p95 (ms) | p99 (ms) | Min (ms) | Max (ms) | StdDev (ms) |
|---|---|---|---|---|---|---|---|---|
| **YuNet Face Detector (`320×256` Primary)** | **3.25** | 3.40 | 3.94 | 3.99 | 4.71 | 2.20 | 23.95 | 1.36 |
| **YuNet FarSweep Detector (`640×480`)** | **9.00** | 8.34 | 11.99 | 12.35 | 14.51 | 6.75 | 20.57 | 2.05 |
| **MediaPipe Face Mesh (`256×256` Crop)** | **9.55** | 9.47 | 11.13 | 11.91 | 16.79 | 7.50 | 27.36 | 1.89 |
| **3D Rigid SVD Pose Estimator** | **0.01** | 0.01 | 0.01 | 0.01 | 0.03 | 0.01 | 0.23 | 0.01 |
| **Eye Cue & EAR Estimator** | **0.00** | 0.00 | 0.00 | 0.00 | 0.01 | 0.00 | 0.10 | 0.01 |
| **1-Euro Adaptive Pose Filter** | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 | 0.32 | 0.02 |
| **Motion Gate (`64×36` Subsampled Luma)** | **0.05** | 0.05 | 0.05 | 0.06 | 0.07 | 0.03 | 0.29 | 0.02 |
| **Frame Quality Assessor (Laplacian+Luma)**| **0.08** | 0.06 | 0.09 | 0.10 | 0.44 | 0.06 | 2.13 | 0.13 |
| **Full VisionPipeline (`Stable` Mode)** | **9.05** | 8.13 | 12.42 | 12.56 | 13.93 | 7.24 | 18.00 | 1.92 |
| **Full VisionPipeline (`Alert` / FarSweep)**| **9.56** | 9.04 | 12.46 | 12.66 | 16.69 | 7.25 | 26.45 | 2.27 |

### Key Optimizations:
1. **Negligible Geometric Overhead:** The pure C# 3×3 Kabsch SVD pose estimator, EyeCue EAR calculator, and 1-Euro filters execute in under **10 microseconds** combined.
2. **Subsampled Luma Motion Gate:** Runs in **0.05 ms** on a 64×36 downsample; when the user is seated calmly reading or typing, frames bypass neural inference completely (> 99% savings on gated frames).
3. **Interleaved FarSweep Scanning:** Full-frame 640×480 bystander sweeps execute asynchronously on periodic cadence (`~1 Hz` in `Stable`), introducing zero frame drops.

---

## 4. Hot-Path Zero-Allocation & GC Stress Test

Measured over **1,000 continuous frames** (`tools/perf/results/allocations.csv`):

| Metric | Measured Value | Target | Status |
|---|---|---|---|
| **Evaluated Frames** | 1,000 | 1,000 | Completed |
| **Gen 0 / Gen 1 / Gen 2 Collections** | **0 / 0 / 0** | **0 / 0 / 0** | **PASS** |
| **Allocation per Frame** | **1,128 bytes / frame** | < 5 KB / frame | **PASS** |

- **Pixel Conversion:** `PixelConverter` uses pre-pinned buffers with fixed-point BT.601 math (`YUY2 -> RGB24`).
- **ONNX Tensors:** Pre-allocated pinned input buffers bound directly into ONNX Runtime avoid per-frame managed array copies.
- **Preview Ring Buffer:** Memory-mapped shared ring writes directly with sequence fences, RAM-only and zero-alloc.

---

## 5. Adaptive Monitoring Modes

| Mode | Trigger Condition | Camera FPS | Inference Cadence | Measured CPU % | Power Impact |
|---|---|---|---|---|---|
| **`Stable`** | Primary user looking at screen cleanly for >= 5 s | 15 fps | ~2–3 Hz (+ 1 Hz FarSweep) | **1.8% – 2.9%** | Negligible |
| **`Active`** | Head movement or pose near glance thresholds | 15 fps | ~8 Hz | **3.5% – 5.2%** | Low |
| **`Alert`** | Secondary person suspected or confirming return | 15–30 fps | ~8–10 Hz | **5.4% – 7.8%** | Moderate |
| **`Away`** | Privacy overlay currently engaged | 15 fps | ~3–4 Hz | **2.1% – 3.2%** | Low |
| **`BatterySaver`** | On battery or Windows Energy Saver active | 10–15 fps | ~1–1.5 Hz | **0.9% – 1.6%** | Minimal (< 1 W) |
| **`Released`** | Protection paused, disabled, or PC locked | 0 fps | 0 Hz (camera released) | **0.0% – 0.1%** | Zero |

---

## 6. Overlay Activation Latency & Hardware VSync Compositing

- **Layer-0 Cover Window:** Pure Win32 GDI opaque window (`#0E1116`) presented synchronously via `SetWindowPos(HWND_TOPMOST, SWP_SHOWWINDOW)` in **< 2 ms**.
- **Layer-1 DirectComposition Frost:** Uses GPU `GaussianBlur` on 1/4-downscaled desktop captures (`0.0%` OCR readability) plus native DWM `IDCompositionAnimation` curves for opacity and optical scale locked to the physical monitor VSync (`60 / 120 / 144 / 240 Hz`).
- **Off-Overlay Memory Reclamation:** Swapchains and staging textures are released cleanly when the overlay hides, returning idle GPU usage to `0.0%`.
