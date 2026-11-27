# GAZE Roadmap

This roadmap reflects current maintenance priorities and planned exploration. Items outside the current `v1.0.x` series are exploratory and carry **no guaranteed release date**.

---

## Current Focus (`v1.0.x` — Windows)

- **Windows Stability & Onboarding:** Refine webcam permission handling, camera selection clarity, posture calibration ergonomics, and multi-monitor edge cases reported on real Windows 10/11 hardware.
- **CI & Release Reliability:** Maintain reproducible build, static privacy-gate verification, pull-request CI, and repeatable GitHub Release packaging.
- **Open-Source Code Signing:** Grow real community visibility, contributors, external discussions, and sustained commit history before reapplying to the **SignPath Foundation** (initial application on Nov 27, 2026 was deferred until broader public adoption thresholds are met).
- **Documentation & Community Feedback:** Expand troubleshooting coverage, screen-reader / keyboard accessibility audits, and contributor workflows.

---

## Planned / Exploratory (No Promised Release Date)

- **Expanded Hardware Compatibility Testing:** Document real-world calibration behavior across external USB webcams, IR/Windows Hello hybrid cameras, ultrawide setups, and varying lighting conditions.
- **Product Demo Recordings:** Capture authentic desktop demonstrations and poster clips once real-hardware recordings are reviewed cleanly for sensitive data.
- **macOS Feasibility Prototype (Exploratory Only):** Investigate native macOS camera, Apple Vision / CoreML, and compositor overlay equivalents as a separate research prototype. macOS is **not available today** and does not have an estimated shipping date.

---

## Community Help Wanted

Contributions and testing reports are especially welcome in these areas:

- **Windows Configuration Testing:** Reproducible bug reports across diverse webcams, laptop form factors, GPU drivers (Intel/AMD/NVIDIA), and multi-monitor DPI mixes.
- **Accessibility Feedback:** Keyboard navigation, focus indicators, High Contrast mode compatibility, and screen-reader announcements in the WPF shell and installer.
- **Documentation Improvements:** Clearer onboarding explanations, FAQ answers, and architectural documentation fixes.

---

## Non-Goals (Out of Scope)

Per `docs/governance/PRIVACY.md` and `docs/governance/LIMITATIONS.md`, GAZE intentionally avoids:

- **Cloud Processing, Accounts, or Telemetry:** All inference runs strictly offline on the user's machine with zero telemetry or user tracking.
- **Biometric Identity Recognition / Login:** GAZE estimates presence and head pose without storing faceprints or performing user authentication.
- **Kernel-Level Capture Prevention:** GAZE will not install kernel drivers to defeat physical external cameras or HDMI/DisplayPort capture hardware.
- **Commercial Anti-Tamper Overlays on Secure Desktop:** Windows isolates UAC prompts, `Ctrl+Alt+Del`, and the Lock Screen from user-mode apps by OS design.
