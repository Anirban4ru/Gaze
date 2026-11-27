# GAZE — Architecture Overview (v1.0)

## 1. Process Isolation Model

GAZE operates as a single user-facing Windows application (`GAZE.exe`) bundled with an isolated child vision worker (`GAZE.Vision.exe`) inside a shared self-contained `win-x64` installation directory:

| Process | Executable | Lifecycle | Responsibilities |
|---|---|---|---|
| **Main App & Protection Agent** | `GAZE.exe` | Launches into Tray / Settings or Onboarding on demand | Single instance lock, tray icon, global hotkeys, Win32 power/session/display listeners, pure `PrivacyStateMachine`, dual-layer Overlay Manager, Job Object supervision of the vision worker, IPC named pipe servers, and WPF Mica shell windows |
| **Vision Worker** | `GAZE.Vision.exe` | Hidden child process of `GAZE.exe` (`KILL_ON_JOB_CLOSE`) | Owns webcam capture (`MediaFrameReader`), adaptive frame scheduler, ONNX inference (`YuNet` + `MediaPipe Face Landmarker`), primary/secondary tracking, 3D pose estimation, and frame quality scoring. Emits **numeric pose/status telemetry only** + 500 ms heartbeats |

When the user closes the UI window while *"Keep protection in tray"* is active, WPF views close and memory returns to background protection levels; terminating `GAZE.exe` immediately tears down `GAZE.Vision.exe` at the OS kernel level via `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`.

## 2. Threading & Rendering Model

- **Agent Shell Thread (STA Win32 message pump):** Tray icon (`Shell_NotifyIcon`), global hotkeys, `WTSRegisterSessionNotification`, `RegisterPowerSettingNotification`, `WM_DISPLAYCHANGE` / `WM_DPICHANGED`, and synchronous Layer-0 Cover show/hide (< 2 ms).
- **Privacy Engine Loop:** Single-threaded event consumer processing `Channel<PrivacyEvent>` with deterministic clock timestamps and lock-free state transitions.
- **DirectComposition GPU Frost Pipeline:** Direct3D 11 / Direct2D 1 / DirectComposition Frost (`Vortice.Windows`) runs hardware Gaussian blur and VSync-locked `IDCompositionAnimation` transitions asynchronously without ever blocking Layer-0 protection.
- **WPF Composition Shell (`120 Hz`):** Hardware-rendered WPF views (`Home`, `Settings`, `Privacy`, `About`, and Onboarding Wizard) with `Timeline.DesiredFrameRate = 120`, DWM Mica backdrop, and Reduced Motion awareness.

## 3. IPC & Security Boundaries

- **Transport:** User-SID ACL named pipes (`GAZE_Vision_{SID}_{SessionId}`, `GAZE_Ui_{SID}_{SessionId}`) restricting access exclusively to the interactive user account.
- **Framing:** 4-byte little-endian length prefix (`MaxMessageBytes = 256 KB`) + source-generated UTF-8 JSON serialization. Unknown/malformed frames are safely dropped.
- **Heartbeat & Watchdog:** `GAZE.Vision.exe` emits heartbeats every `500 ms`; `GAZE.exe` marks vision stalled after `> 1500 ms` silence and enforces fail-safe crash recovery.
- **Supervision:** `JobObjectSupervisor` sets `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` + 512 MB process memory cap; `GAZE.Vision.exe` also monitors its parent PID handle (`OpenProcess(SYNCHRONIZE)`).
- **Live Preview Ring:** User-ACL `MemoryMappedFile` (`GAZE_Preview_{SID}_{SessionId}`), max 320×240 RGB24 at 30 fps, active only while preview is explicitly opened during onboarding.

## 4. Head-Pose Coordinate Conventions

- **Normalized Bounding Box `[x, y, w, h]`:** Normalized `[0, 1]` relative to frame top-left corner.
- **Camera-Frame 3D Coordinates:** Right-handed (`+X` = user's left / viewer right, `+Y` = up, `+Z` = toward camera).
- **Yaw (degrees):** Positive = head turned right; negative = head turned left.
- **Pitch (degrees):** Positive = looking up; negative = looking down (toward keyboard/desk).
- **Roll (degrees):** Positive = head tilted toward right shoulder.

## 5. Dual-Layer Overlay Strategy

- **Layer 0 (Cover):** Plain Win32 GDI `WS_POPUP | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` spanning exact monitor `rcMonitor` physical pixels, with `WDA_EXCLUDEFROMCAPTURE` and zero focus theft.
- **Layer 1 (Frost):** `WS_EX_NOREDIRECTIONBITMAP` DirectComposition visual layer above Cover; resilient capture ladder:
  - **Tier A:** Windows Graphics Capture (`IsBorderRequired = false`) -> 1/4 downscale -> D2D `GaussianBlur(BorderMode.Hard)` -> upscale + darkening + vignette + anti-banding grain.
  - **Tier B:** DXGI Desktop Duplication (`IDXGIOutput1.DuplicateOutput`).
  - **Tier C / D:** DWM fallback / frosted dark-glass panel (always available).
