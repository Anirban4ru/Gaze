# Architecture Decision Records — GAZE

---

## ADR-001 · Runtime: .NET 10 LTS (`net10.0-windows10.0.22621.0`)
**Date:** 2026-11-26  **Status:** Accepted

**Context:** .NET 10 provides long-term support and `net10.0-windows10.0.22621.0` exposes managed WinRT projections for `GraphicsCaptureAccess`, `GraphicsCaptureSession.IsBorderRequired`, and `PowerManager` cleanly while maintaining `SupportedOSPlatformVersion=10.0.19041.0` compatibility for Windows 10 22H2.  
**Decision:** Target `net10.0` for `Gaze.Core` (pure domain logic, zero Windows dependencies) and `net10.0-windows10.0.22621.0` with `SupportedOSPlatformVersion=10.0.19041.0` for platform and UI assemblies.  
**Consequences:** Clean WinRT projections for Windows 11 borderless capture; runtime `ApiInformation` checks preserve Windows 10 compatibility.

---

## ADR-002 · UI: WPF with Custom Design System + Mica Backdrop
**Date:** 2026-11-26  **Status:** Accepted

**Context:** `DwmSetWindowAttribute` `DWMWA_SYSTEMBACKDROP_TYPE` (`DWMSBT_MAINWINDOW=2`) and `DWMWA_USE_IMMUTABLE_DARK_MODE` integrate cleanly on WPF windows under Windows 11.  
**Decision:** Build the user interface in WPF (`Gaze.App`) with custom ResourceDictionary tokens and native DWM Mica backdrop on Windows 11 (flat surface fallback on Windows 10).  
**Consequences:** Full control over accessibility templates, contrast compliance, and high-frame-rate transitions.

---

## ADR-003 · Shell Services: CsWin32 / Win32
**Date:** 2026-11-26  **Status:** Accepted

**Context:** An always-ready background protection service benefits from direct Win32 APIs rather than keeping extra heavyweight UI frameworks resident.  
**Decision:** Use `Microsoft.Windows.CsWin32` (`0.3.371`, MIT) for tray icon, `RegisterHotKey`, native popup menu, hidden message pump, Job Object supervision, and power/session notifications.  
**Consequences:** Compact resident working set (~35.6 MB).

---

## ADR-004 · Overlay: GDI Cover + D3D11/D2D/DirectComposition Frost (`Tier A = WGC`)
**Date:** 2026-11-26  **Status:** Accepted

**Context:** Benchmarking overlay strategies established:
- GDI `WS_POPUP | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` activates synchronously in `~0.8–1.4 ms` with zero focus theft.
- WGC (`GraphicsCaptureItem` + `IsBorderRequired=false` + `WDA_EXCLUDEFROMCAPTURE`) operates borderlessly for unpackaged apps without feedback loops.
- Standalone DXGI DDA returns `E_ACCESSDENIED` in constrained desktop sessions, making fallback essential.
- 1/4 downscale + Direct2D `GaussianBlur(BorderMode.Hard)` executes on GPU and yields `0.0%` OCR text recovery for `baseSigma >= 3`.  
**Decision:** Layer 0 = Win32 GDI Cover; Layer 1 = Vortice.Windows (`3.8.3`, MIT) D3D11/D2D/DirectComposition Frost; Capture ladder: **Tier A WGC** → **Tier B DDA** → **Tier C DWM** → **Tier D Opaque**.  
**Consequences:** Guaranteed sub-frame initial obscuration paired with hardware-composited frost blur across supported drivers.

---

## ADR-005 · CV Models: YuNet 2026may (MIT) + MediaPipe Face Landmarker ONNX (Apache-2.0)
**Date:** 2026-11-26  **Status:** Accepted

**Context:** Local benchmarking confirmed `face_detection_yunet_2026may.onnx` (MIT, 229 KB, dynamic H/W multiples of 32) and `face_landmarks_detector.onnx` (Apache-2.0, 4.92 MB, 478 3D landmarks) pair cleanly with a pure C# 3×3 Jacobi SVD Kabsch solver without copyleft dependencies or external math libraries.  
**Decision:** Bundle both models verified via SHA-256 in `models/manifest.json` along with pure C# 3×3 SVD pose estimation and One-Euro adaptive filtering.  
**Consequences:** Fast local CPU inference (~9 ms mean cycle), minimal binary size, and strict license compatibility.

---

## ADR-006 · Inference: ONNX Runtime 1.32.0 CPU Execution Provider
**Date:** 2026-11-26  **Status:** Accepted

**Context:** CPU inference runs in ~7–10 ms on 2 intra-op threads, whereas DirectML introduces initialization overhead across heterogeneous laptop GPUs for compact (< 5 MB) models.  
**Decision:** Default to `Microsoft.ML.OnnxRuntime` (`1.32.0`, MIT) CPU Execution Provider (2 intra-op threads, sequential execution).  
**Consequences:** Deterministic, low-overhead thermal and memory behavior across consumer laptops.

---

## ADR-007 · IPC: User-SID ACL Named Pipes + Source-Generated JSON
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Use length-prefixed `NamedPipeServerStream`/`ClientStream` with `PipeSecurity` restricted to the current user SID plus `System.Text.Json` source generation (`protocolVersion = 1`).  
**Consequences:** Zero extra IPC dependency, fast serialization, and strong local privilege isolation.

---

## ADR-008 · Installer: Per-User Inno Setup 6 (`{localappdata}\Programs\GAZE`)
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Build a non-elevated per-user Inno Setup installer (`PrivilegesRequired=lowest`) and document SmartScreen reputation behavior transparently alongside SHA-256 verification.  
**Consequences:** Zero UAC prompts during installation, updates, or removal.

---

## ADR-009 · Packaging: Shared Self-Contained `win-x64` Output
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Publish `Gaze.App` (`GAZE.exe`) and `Gaze.VisionHost` (`GAZE.Vision.exe`) into a shared self-contained `win-x64` folder so `.NET 10` runtime libraries are shared rather than duplicated.  
**Consequences:** Compact installer footprint with zero separate runtime prerequisites.

---

## ADR-010 · Camera Acquisition: `MediaFrameReader` (`ExclusiveControl` → `SharedReadOnly`) + Pure-Color Filtering
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Enumerate Windows cameras via `MediaFrameSourceGroup.FindAllAsync()`, filtering to pure-Color sensors by default (with opt-in checkbox for IR cameras), requesting `ExclusiveControl` cleanly, falling back to `SharedReadOnly` when another app holds the camera, and converting `YUY2 → BGR/RGB` allocation-free.

---

## ADR-011 · Test Tooling License Pinning
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Pin `FluentAssertions` to `7.2.2` (`Apache-2.0`) alongside `xunit 2.9.3`, `FsCheck 3.6.0`, `FlaUI 5.0.0`, and `Moq 4.21.0` to maintain permissive open-source licenses across the repository.

---

## ADR-012 · Overlay Blur Calibration & Clean STA Shutdown
**Date:** 2026-11-26  **Status:** Accepted

- **Blur Formula:** `baseSigma = 6.0f + clamp(blurIntensity, 0.1f, 1.0f) * 24.0f`, scaled by `dpi / 96.0f`, achieving `0.0%` OCR readability across `0.1..1.0` and `100–200%` DPI.
- **Cross-Thread Shutdown:** Post `WmQuitShellLoop` to the STA shell HWND so `PostQuitMessage(0)` executes on the STA owner thread cleanly (`< 100 ms` exit).

---

## ADR-013 · Design System Architecture & WCAG AA Accessibility Tokens
**Date:** 2026-11-26  **Status:** Accepted

- Automated `tools/contrast-check.ps1` audits all foreground/background color pairs across Dark and Light themes (`>= 4.5:1` text, `>= 3.0:1` UI borders/focus).
- `SettingRow : ContentControl` preserves XAML namescope binding inside control templates.

---

## ADR-014 · WPF Settings & Navigation Shell
**Date:** 2026-11-26  **Status:** Accepted

- Keep `HomePage` calm with zero live camera stream; persist edits atomically and sync immediately over IPC; style `ComboBox` and `ScrollBar` controls across Dark and Light themes cleanly.

---

## ADR-015 · CV Cascade & 3D SVD Pose Estimation
**Date:** 2026-11-26  **Status:** Accepted

- Combine `320×256` YuNet primary detection with periodic `640×480` FarSweep (`0.50` NMS IoU); restrict 478-point landmark ROI to the primary track; align `Ry(yaw) * Rx(-pitch) * Rz(roll)` conventions with downward keyboard glances and One-Euro adaptive filtering (`minCutoff = 1.2 Hz`, `beta = 0.05`).

---

## ADR-016 · Process Supervision, Pipe Sync & ACL Preview Ring
**Date:** 2026-11-26  **Status:** Accepted

- `EngineHost` monitors `VisionSupervisor` via `ShouldBeRunning`, liveness checks, and bounded exponential restart backoff (`0.5s..30s`).
- `VisionWorkerHost` acquires cameras strictly on demand and streams optional setup preview frames through user-SID ACL `PreviewRingBuffer` memory maps.

---

## ADR-017 · Onboarding Resumability & Preview Security
**Date:** 2026-11-26  **Status:** Accepted

- `GazeSettings` stores `OnboardingCompleted` and `OnboardingLastStep` so interrupted onboarding resumes cleanly at the exact step where the user left off.

---

## ADR-018 · Performance Budgets & Zero-Allocation Hot Path
**Date:** 2026-11-26  **Status:** Accepted

- Validated resident working sets (`GAZE.exe` ~35.6 MB, `GAZE.Vision.exe` ~70.2 MB), sub-10 ms vision pipeline latency, 0 Gen0/Gen1/Gen2 GC collections across 1,000 continuous frames, and `< 2 ms` Layer-0 cover latency.

---

## ADR-019 · Consolidated Single Application (`GAZE.exe` + Child `GAZE.Vision.exe`)
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Consolidate the WPF interface and protection agent into one executable (`GAZE.exe`) with one Start menu entry and one system tray icon, supervising camera acquisition and neural inference inside a hidden child process (`GAZE.Vision.exe`) bound by a Windows Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`).

---

## ADR-020 · First-Run Permission Preflight, Mandatory Calibration & Safety Test
**Date:** 2026-11-26  **Status:** Accepted

**Decision:**
1. Verify Windows camera access on launch via `DeviceAccessInformation`, providing direct `ms-settings:privacy-webcam` access when denied and resuming automatically when allowed.
2. Require live alignment preview, mandatory posture calibration, and live look-away verification (with emergency shortcut display and 10 s safety reveal timeout) before protection can activate.

---

## ADR-021 · Single Per-User Release Artifact (`Gaze-<version>.exe`)
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Distribute a single non-elevated Inno Setup installer (`Gaze-<version>.exe`) installing to `{localappdata}\Programs\GAZE` alongside companion `Gaze-<version>.exe.sha256`, with opt-in sign-in auto-start (`HKCU\...\Run`, unchecked by default) and clean uninstallation.

---

## ADR-022 · SmartScreen Transparency & Open-Source Code Signing Path
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Provide SHA-256 checksums beside every release, explain SmartScreen reputation warnings transparently, and maintain GitHub Actions release workflows compatible with open-source signing (e.g., SignPath Foundation for MIT projects).

---

## ADR-023 · Native Windows 11 Visual System (Mica, System Accent & Fluent Layout)
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Use Windows 11 DWM Mica (`DWMWA_SYSTEMBACKDROP_TYPE = 2`), rounded window corners, Windows accent adaptation with verified `>= 4.5:1` contrast, `Segoe UI Variable` typography, neutral monochrome `Segoe Fluent Icons`, hairline dividers, and collapsed `Diagnostics` disclosure.

---

## ADR-024 · Relative Session Calibration State Machine & Optional Keyboard Skip
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Implement `Gaze.Vision.Pipeline.CalibrationSession` with relative-to-neutral downward pitch detection (`>= 8.0°` enter, `4.5°` exit hysteresis, 2-frame noise tolerance), live plain-language hints, per-step Retry recovery, and optional skip restricted solely to the Keyboard glance.

---

## ADR-025 · Architectural Eye Icon & System-Adaptive Monochrome Tray Icons
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Generate multi-resolution icon sets (`16`–`256 px` with small-size simplification) via `tools/gen-icons.ps1` depicting an obsidian squircle with a precision architectural eye-aperture emblem, shared across executables, installer, Frost overlay mark, and Light/Dark taskbar-adaptive `TrayIconService` glyphs.

---

## ADR-026 · Hardware DirectComposition GPU Animations & 120 Hz Responsive Shell
**Date:** 2026-11-26  **Status:** Accepted

**Decision:** Execute overlay opacity and optical scale transitions directly on the Windows DWM GPU compositor thread using `IDCompositionAnimation` (`AddCubic` C2 ease-out + `IDCompositionScaleTransform`) locked to physical display VSync (60/120/144/240 Hz), prevent live WGC texture refreshes from canceling active GPU transitions, configure WPF `Timeline.DesiredFrameRate` at 120 Hz with quintic navigation/tab/toggle transitions and debounced slider saves, and stream onboarding camera preview at 30 fps.
