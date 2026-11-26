<div align="center">
  <img src="src/Gaze.App/Assets/gaze-brand.svg" width="92" height="92" alt="Gaze logo" />
  <h1>Gaze — Screen Privacy for Windows</h1>
  <p>
    <strong>Hardware-accelerated adaptive screen privacy powered by 100% local on-device vision.</strong><br/>
    Protects sensitive work the instant you look away or someone stands behind you — zero cloud, zero recording, zero telemetry.
  </p>
  <p>
    <a href="https://github.com/Anirban4ru/Gaze/releases"><img src="https://img.shields.io/badge/release-v1.0.0-0078d4?style=flat-square" alt="Release v1.0.0"></a>
    <img src="https://img.shields.io/badge/Windows-11%20%2F%2010%2022H2-2b2b2b?style=flat-square&logo=windows" alt="Windows 11 / 10">
    <img src="https://img.shields.io/badge/.NET-10%20Self--Contained-512bd4?style=flat-square" alt=".NET 10">
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-2ea043?style=flat-square" alt="MIT License"></a>
  </p>
</div>

---

## Overview

- **Look away** — Gaze detects head pose and attention shifts and covers every monitor within one display frame (< 2 ms synchronous GDI cover + GPU DirectComposition frost fade).
- **Someone appears behind you** — An independent bystander detector keeps protection engaged until the view is clear again.
- **Look back** — Smoothly clears the frosted overlay at native display refresh rate (60 / 120 / 144 Hz+ DirectComposition VSync) once your attention returns.
- **Always escapable** — Global emergency hotkey (`Ctrl+Alt+Shift+G`) reveals your desktop immediately even if the camera is covered or disconnected.

All inference runs strictly offline on CPU via ONNX Runtime. Zero frames ever leave RAM, and no outbound network sockets exist anywhere in the codebase.

---

## Releases

Download the single self-contained installer from the **[Releases](https://github.com/Anirban4ru/Gaze/releases)** page — no admin privileges and no external `.NET` downloads required:

| Version | Release Date | Installer | Checksum |
|---------|--------------|-----------|----------|
| **v1.0.0** | 2026-11-26 | [`Gaze-1.0.0.exe`](https://github.com/Anirban4ru/Gaze/releases/download/v1.0.0/Gaze-1.0.0.exe) | [`Gaze-1.0.0.exe.sha256`](https://github.com/Anirban4ru/Gaze/releases/download/v1.0.0/Gaze-1.0.0.exe.sha256) |

> **Automated releases:** Pushing a semantic version tag (`v1.0.0`) builds, verifies all quality gates and tests, packages `Gaze-<version>.exe` + SHA-256 checksum, and publishes directly via [`.github/workflows/release.yml`](.github/workflows/release.yml).

### Verify Download Integrity (PowerShell)

Download both `Gaze-1.0.0.exe` and `Gaze-1.0.0.exe.sha256` to the same folder, then verify:

```powershell
(Get-FileHash .\Gaze-1.0.0.exe -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\Gaze-1.0.0.exe.sha256).Split(' ')[0].Trim()
```

A result of `True` confirms the installer matches the build byte-for-byte.

### Windows SmartScreen Notice

Because Gaze v1.0.0 is an unsigned open-source installer, Windows Defender SmartScreen may display *"Windows protected your PC"* until the binary establishes download reputation. Verify the SHA-256 hash above, click **More info**, and choose **Run anyway**. See [Privacy & Security](docs/PRIVACY.md) for details on open-source code signing eligibility via SignPath Foundation.

---

## Key Capabilities

| Area | Details |
|------|---------|
| **Zero-Leak Two-Layer Overlay** | Synchronous Win32 GDI Cover (< 2 ms) paired with GPU DirectComposition VSync Frost (`IDCompositionAnimation`, WGC borderless capture ladder fallback). |
| **On-Device Computer Vision** | YuNet face detector + MediaPipe 478-point landmarker with 3D rigid SVD head pose and 1-Euro adaptive filtering. |
| **Motion-Gated Efficiency** | Subsampled 64×36 luma motion gate skips redundant neural passes when still (~1.8–2.9% CPU, zero hot-path GC collections). |
| **Guided Onboarding & Calibration** | Camera permission preflight (`DeviceAccessInformation`), live preview, mandatory 6-pose calibration with outlier rejection, and 10-second safe test. |
| **Single-App Process Isolation** | `GAZE.exe` supervises the hidden `GAZE.Vision.exe` worker inside a Windows Job Object (`KILL_ON_JOB_CLOSE`) over user-SID ACL named pipes. |
| **Native Windows 11 Integration** | Hardware DWM Mica backdrop, Windows system accent color contrast adaptation, WCAG AA Light & Dark themes, Reduced Motion support. |

---

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| `Ctrl+Alt+G` | **Manual Privacy** — cover or reveal all displays on demand |
| `Ctrl+Alt+Shift+G` | **Emergency Reveal** — immediately uncover screen and pause monitoring |

Shortcuts can be customized anytime under **Settings → System & Hotkeys**.

---

## System Requirements

| Component | Requirement |
|-----------|-------------|
| **Operating System** | Windows 11 or Windows 10 22H2 (Build 19045+), x64 |
| **Processor** | x64 CPU with AVX2 support |
| **Memory** | ~106 MB combined active background footprint (agent + vision worker) |
| **Camera** | Any built-in or USB UVC webcam |
| **Permissions** | Standard user account — installs per-user into `%LOCALAPPDATA%\Programs\GAZE` |

---

## Privacy Guarantees

1. **Zero Recording:** Camera frames live momentarily in volatile memory buffers during inference and are immediately overwritten. Nothing is saved to disk.
2. **Zero Network Activity:** Verified statically by `tools/check-no-network.ps1` — zero HTTP/TCP/UDP clients or analytics SDKs.
3. **Numeric Calibration Only:** `%LOCALAPPDATA%\GAZE\calibration.json` stores only viewing-angle bounds — never photos, videos, or facial embeddings.
4. **Hardware Camera Indicator Honesty:** Pausing protection, locking Windows (`Win+L`), or exiting immediately terminates `GAZE.Vision.exe` and turns off your webcam LED.
5. **Fail-Safe Defaults:** If camera access is revoked or obstructed while monitoring is active, displays remain covered rather than silently exposing private content.

Read the full privacy specification in [docs/PRIVACY.md](docs/PRIVACY.md) and honest platform limits in [docs/LIMITATIONS.md](docs/LIMITATIONS.md).

---

## Building from Source

### Prerequisites

- Windows 10 / 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Python 3.12 (`onnx`, `tf2onnx`, `onnxruntime`) for first-time ONNX model conversion via `fetch-models.ps1`
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (for creating `Gaze-<version>.exe`)

### Build & Test

```powershell
git clone https://github.com/Anirban4ru/Gaze.git
cd Gaze

# Download and verify ONNX models into ./models/
./tools/fetch-models.ps1

# Build Release configuration
./tools/build.ps1 -Configuration Release

# Run full automated test suite
./tools/test.ps1 -Configuration Release
```

### Package & Verify Installer

```powershell
./tools/package.ps1 -Version "1.0.0"
./tools/verify-installer.ps1
```

Outputs `dist/Gaze-1.0.0.exe` and `dist/Gaze-1.0.0.exe.sha256`.

### Quality Gates

```powershell
./tools/verify-models.ps1         # ONNX SHA-256 verification against models/manifest.json
./tools/contrast-check.ps1        # WCAG 2.1 AA contrast audit (Light & Dark themes)
./tools/check-no-network.ps1      # Zero networking APIs in src/
./tools/check-no-placeholders.ps1 # Zero TODO/FIXME/NotImplemented in src/
```

---

## Repository Layout

```text
├── .github/workflows/     # Automated CI build, tests, and GitHub Release publishing
├── docs/                  # Architecture, ADRs, privacy, CV evaluation, benchmarks
├── models/                # Model manifest & SHA-256 checksums
├── src/
│   ├── Gaze.App/          # Consolidated WPF shell & tray entry point (GAZE.exe)
│   ├── Gaze.Agent/        # Background protection engine, hotkeys & Job Object supervisor
│   ├── Gaze.Core/         # Pure privacy state machine, settings & configuration
│   ├── Gaze.Ipc/          # User-SID ACL named pipes & shared-memory preview ring
│   ├── Gaze.Overlay/      # Layer-0 Cover + GPU DirectComposition Frost overlay
│   ├── Gaze.Platform/     # Win32 tray, hotkeys, power/session/display observers
│   ├── Gaze.Vision/       # Camera acquisition, YuNet, MediaPipe & 3D SVD pose
│   └── Gaze.VisionHost/   # Isolated hidden camera & inference worker (GAZE.Vision.exe)
├── tests/                 # Unit, property-based, UI automation & integration test suites
└── tools/                 # Build, packaging, installer verification & quality scripts
```

---

## Documentation

- [User Guide](docs/USER_GUIDE.md) — Setup walkthrough, calibration tips & troubleshooting
- [Privacy & Security](docs/PRIVACY.md) — Privacy invariants, ACLs, SmartScreen & data deletion
- [Architecture](docs/ARCHITECTURE.md) — Process supervision, threading, IPC & overlay pipeline
- [Performance Report](docs/PERFORMANCE_REPORT.md) — Latency, CPU & zero-allocation benchmarks
- [Honest Limitations](docs/LIMITATIONS.md) — Secure Desktop, UAC & physical camera boundaries
- [Architecture Decisions](docs/DECISIONS.md) — Engineering decision log
- [Release Notes (v1.0.0)](docs/releases/v1.0.0.md) · [Changelog](CHANGELOG.md) · [Third-Party Notices](THIRD_PARTY_NOTICES.md)

---

## License

Released under the [MIT License](LICENSE).
