# GAZE — Privacy & Security Architecture

**GAZE** is designed from the ground up on the principle of strict on-device data minimization. This document details the privacy architecture, security guarantees, local storage boundaries, and transparency surrounding Windows SmartScreen.

---

## 1. Core Privacy Invariants

GAZE strictly enforces the following architectural invariants across its entire codebase:

- **INV-1 (Fail-Safe Privacy):** If any component fails (camera disconnect, model checksum mismatch, process crash, corrupt configuration), the screen is immediately covered or monitoring paused. It is never silently left exposed.
- **INV-2 (Always Escapable):** You are never trapped behind a privacy overlay. Pressing **`Ctrl+Alt+Shift+G`** (Emergency Reveal) immediately uncovers the display and pauses monitoring.
- **INV-3 (Zero Persistent Frames):** Zero webcam frames, images, video recordings, or facial crops are ever written to disk or persistent storage. Frame buffers are processed entirely in volatile memory and immediately recycled.
- **INV-4 (Deterministic Effect Ordering):** Privacy coverage is always ordered before secondary notifications, tray updates, or audio cues.
- **INV-5 (Two-Face Persistence):** When multiple people are detected in view, privacy protection persists until confirmed clear.
- **INV-6 (Honest State & Honest Limitations):** What GAZE can and cannot protect against is documented plainly without deceptive claims.

---

## 2. On-Device Local Processing (Zero Network Activity)

GAZE operates completely offline:
- **No Cloud Inference:** Face detection (YuNet) and 478-point landmark estimation (MediaPipe) execute 100% on your local machine using the Microsoft ONNX Runtime CPU execution provider.
- **Zero Network Sockets:** GAZE contains zero telemetry SDKs, analytics trackers, cloud crash reporters, or auto-updaters. It does not open outbound HTTP, HTTPS, TCP, or UDP sockets.
- **Enforced via Automated CI Gates:** The repository enforces a static network gate (`tools/check-no-network.ps1`) that scans all source code and dependencies to guarantee no networking libraries or endpoints exist in the application.

---

## 3. Single-Application Process Model & Windows Security

GAZE runs as a consolidated desktop application (`GAZE.exe`) supervising a background vision worker (`GAZE.Vision.exe`):

- **Per-User Permissions:** GAZE installs and runs strictly with standard user privileges (`PrivilegesRequired=lowest`). It requires zero administrative elevation or UAC prompts.
- **Windows Job Object Containment:** `GAZE.exe` places the vision worker inside a Windows Job Object configured with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`. When `GAZE.exe` exits or is terminated, Windows kernel automatically terminates `GAZE.Vision.exe`.
- **User-SID IPC Access Control Lists (ACLs):** Inter-process communication between `GAZE.exe` and `GAZE.Vision.exe` occurs over named pipes and shared memory-mapped files protected by Windows Security Descriptors restricted strictly to the current user's Security Identifier (SID). No other local user account can access or inject commands into GAZE's IPC channels.
- **Process Hardening:** Processes configure DEP (Data Execution Prevention), ASLR (Address Space Layout Randomization), and strict dynamic code mitigation policies where supported.

---

## 4. Local Data Storage & User Deletion

GAZE stores only non-biometric user settings and head-pose calibration coordinates locally on your computer:

- **Data Directory:** `%LOCALAPPDATA%\GAZE`
- **Files Stored:**
  - `settings.json`: User configuration (sensitivity presets, hotkey chords, theme choice).
  - `calibration.json`: Normalized viewing-envelope coordinates (`YawMin`, `YawMax`, `PitchMin`, `PitchMax`). **No face images, biometric templates, or embeddings are ever stored.**
  - `logs/`: Local rotating text logs (limited to 5 MB total).
- **User Agency & Deletion:**
  - You can inspect the data directory or click **"Delete All Data"** at any time on the in-app **Privacy** page.
  - The uninstaller prompts you whether to delete personal settings and calibration data upon removal.

---

## 5. Windows SmartScreen & Code Signing Transparency

When installing or running unsigned open-source applications on Windows 11, Microsoft SmartScreen displays a warning:
> **"Windows protected your PC — Microsoft Defender SmartScreen prevented an unrecognized app from starting."**

### Why This Warning Appears
SmartScreen assigns trust based on cryptographic certificates with established historical reputation. As an open-source project distributed directly from GitHub without expensive commercial Extended Validation (EV) certificates, new releases initially lack SmartScreen reputation.

### How to Verify Integrity & Proceed
We provide cryptographic SHA-256 checksums alongside every release so you can verify that the downloaded installer has not been modified or tampered with:

1. Download `Gaze-1.0.0.exe` and `Gaze-1.0.0.exe.sha256` from GitHub Releases into the same folder.
2. Open PowerShell in that folder and run:
   ```powershell
   (Get-FileHash .\Gaze-1.0.0.exe -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\Gaze-1.0.0.exe.sha256).Split(' ')[0].Trim()
   ```
3. If PowerShell outputs **`True`**, the file is 100% authentic and identical to the build produced by our verified pipeline.
4. Launch the installer. On the "Windows protected your PC" screen, click **"More info"**, then click **"Run anyway"**.

### Community Code Signing Roadmap
We are committed to transparent, free open-source code signing. GAZE is eligible for the [SignPath Foundation](https://about.signpath.io/foundation) free open-source code signing program for GitHub public projects. Once onboarding is complete, releases will be signed automatically via trusted GitHub Actions CI/CD workflows. We will never purchase proprietary commercial certificates that require recurring subscription fees.
