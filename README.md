# GAZE

Automatic screen privacy for Windows powered by local on-device computer vision and GPU-composited frosted glass.

When you turn away from your screen or someone steps behind you, GAZE blurs your connected displays within milliseconds and clears cleanly when you look back. Everything runs offline in volatile memory with zero accounts, zero network requests, and zero saved frames.

![GAZE frosted privacy overlay](docs/assets/frost-overlay.png)

## Releases

Download the single self-contained Windows installer (`~59.6 MB`, no admin privileges or extra runtime downloads required):

- **[Download Gaze-1.0.0.exe](https://github.com/Anirban4ru/Gaze/releases/download/v1.0.0/Gaze-1.0.0.exe)**
- **[Checksum: Gaze-1.0.0.exe.sha256](https://github.com/Anirban4ru/Gaze/releases/download/v1.0.0/Gaze-1.0.0.exe.sha256)**

Verify the installer before running in PowerShell:

```powershell
(Get-FileHash .\Gaze-1.0.0.exe -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\Gaze-1.0.0.exe.sha256).Split(' ')[0].Trim()
```

GAZE is currently an unsigned open-source release, so Windows SmartScreen may show *"Windows protected your PC"* on first launch until download reputation or open-source code signing via the **SignPath Foundation** is active. After checking the SHA-256 hash above, click **More info** then **Run anyway**.

## Features & Controls

- **Look away & return:** Covers screens smoothly when you look away or leave your desk, and fades back cleanly at your display refresh rate (`60–240 Hz` DirectComposition VSync).
- **Shoulder-surfer protection:** Detects a second face behind you and keeps screens covered until only you are in view.
- **Hidden from screen shares:** Uses `WDA_EXCLUDEFROMCAPTURE` so remote viewers on Zoom or Teams never see the overlay.
- **Always escapable:** Press `Ctrl+Alt+G` to toggle manual privacy anytime, or `Ctrl+Alt+Shift+G` for immediate emergency reveal.
- **6-pose guided calibration:** Learns your neutral posture and monitor boundaries to avoid false triggers during everyday work.

## Screenshots

**Home Dashboard (Dark Mode)**
![GAZE Home Dark Mode](docs/assets/home-dark.png)

**Home Dashboard (Light Mode)**
![GAZE Home Light Mode](docs/assets/home-light.png)

**Live Overlay Settings**
![GAZE Overlay Settings](docs/assets/settings-overlay-dark.png)

**Guided Calibration & Safety Test**
![GAZE Calibration Wizard](docs/assets/onboarding-calibrate-dark.png)

## Engineering & Benchmarks

Measured on a Windows 11 laptop (`Ryzen 7 7840U`, `640×480 @ 30 fps` webcam):

| Metric | Measured Result | Notes |
|---|---|---|
| Layer-0 cover latency | `< 2 ms` | Synchronous Win32 topmost window before GPU frost fades in |
| Frost text leakage | `0.0%` OCR recovery | 1/4-downscale GPU Gaussian blur tested across `100–200%` DPI |
| Hot-path allocations | `0` GC collections | Pooled frame buffers and `Unsafe`/`MemoryMarshal` loops (1,000 frames) |
| Vision cycle (`Stable`) | `9.05 ms` mean | `0.05 ms` 64×36 motion gate skips ONNX inference when stationary |
| 3D head pose | `0.0000°` exact MAE | Pure-C# 3×3 Kabsch Jacobi SVD + 1-Euro adaptive jitter filter |
| Steady CPU / GPU | `1.8%–2.9%` CPU · `0.0%` GPU | Mode-gated scheduler releases camera and swapchains when idle |
| Working set | `35.60 MB` + `70.17 MB` | `GAZE.exe` + isolated child `GAZE.Vision.exe` (Job Object guarded) |

Verification covers `94` passing tests across state-machine logic (`FsCheck`), CV geometry, live Windows OCR tests, process supervision, and UI automation (`FlaUI`).

## Documentation

- [User Guide](docs/USER_GUIDE.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Performance Report](docs/PERFORMANCE_REPORT.md)
- [CV Evaluation](docs/CV_EVALUATION.md)
- [Privacy & Security](docs/PRIVACY.md)
- [Limitations](docs/LIMITATIONS.md)
- [Design Decisions](docs/DECISIONS.md)
- [Release Notes (v1.0.0)](docs/releases/v1.0.0.md) · [Changelog](CHANGELOG.md) · [License](LICENSE)
