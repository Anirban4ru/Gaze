# Changelog — GAZE

All notable changes to this project will be documented in this file.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.0.0/) and Semantic Versioning.

## [1.0.0] - 2026-11-26

### Added
- **Consolidated Single-Application Architecture (`GAZE.exe` + `GAZE.Vision.exe`):** Unified Windows entry point with a single Start menu item and single taskbar/system-tray identity, supervising a hidden child vision worker via Windows Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`).
- **Per-User Release Installer (`Gaze-1.0.0.exe`):** Non-elevated Inno Setup installer deploying to `%LOCALAPPDATA%\Programs\GAZE` alongside companion SHA-256 verification checksum (`Gaze-1.0.0.exe.sha256`).
- **Native Windows 11 Experience:** DWM Mica backdrop, rounded corners, dynamic Windows system accent color with WCAG AA contrast compliance, Light/Dark adaptive taskbar tray icon, Segoe UI Variable typography, and Segoe Fluent Icons.
- **Hardware-VSync Animations & Responsive Shell:** GPU-composited `IDCompositionAnimation` opacity + optical scale transitions, 120 Hz WPF frame cadence, smooth quintic-eased navigation and toggle micro-interactions, and 30 fps onboarding live preview.
- **Guided First-Run Wizard & Mandatory Calibration:**
  - Camera privacy permission preflight (`DeviceAccessInformation`) with instant settings deep-link (`ms-settings:privacy-webcam`) and automatic recovery on window focus.
  - Resumable step progress across interrupted launches.
  - 6-step head-pose calibration (`CalibrationSession`) with relative-to-neutral keyboard glance detection, hysteresis filtering, plain-language retry guidance, and optional skip restricted solely to the keyboard step.
  - Real look-away privacy test with 10-second automatic reveal fail-safe and emergency reveal shortcut display.
- **Dual-Layer Zero-Leak Overlay:** Synchronous Win32 GDI Cover (< 2 ms) paired with Direct3D 11 / Direct2D / DirectComposition Frost blur and resilient capture ladder (`WGC -> DDA -> DWM -> Solid Glass`) excluded from screen capture (`WDA_EXCLUDEFROMCAPTURE`).
- **On-Device Computer Vision Pipeline:** YuNet face detection + MediaPipe 478-point landmarking, 3D rigid SVD pose estimation, 1-Euro adaptive smoothing, 64×36 integer luma motion gating, zero hot-path allocations, and secondary bystander alerting.
- **Architectural Optical-Eye Icon Set:** Multi-resolution icon assets (`16` through `256 px` with small-size simplification) shared seamlessly across window chrome, Start menu, installer, Frost lock mark, and Light/Dark system tray states.
