# GAZE — Honest Limitations & Platform Boundaries

Per **INV-6 (Honest State & Honest Limitations)**, this document states plainly what GAZE can and cannot protect against on Windows 11.

---

## 1. Windows Security & Windowing Boundaries

- **Ctrl+Alt+Del Secure Attention Sequence (SAS), UAC prompts, and Windows Lock Screen:**
  Windows isolates the Secure Desktop (`Winlogon`) from normal user-mode processes. GAZE's overlay windows run on the user's interactive desktop and cannot cover UAC elevation prompts or the Ctrl+Alt+Del screen. When the session is locked (`WTS_SESSION_LOCK`), GAZE releases the camera and hides its overlay cleanly, re-covering immediately on unlock before revealing.
- **Hardware / Kernel-Level Capture & External Cameras:**
  `WDA_EXCLUDEFROMCAPTURE` hides GAZE's overlay windows from standard Windows screen capture APIs (`BitBlt`, Windows Graphics Capture, DXGI Desktop Duplication) so screen-sharing apps see only the blacked-out region instead of the overlay—it does **not** prevent a person with a physical camera from photographing your display or capture cards wired externally to HDMI/DisplayPort.
- **Same-Account Administrator / Elevated Topmost Windows:**
  As a standard (non-elevated) per-user application, Windows UIPI prevents GAZE from forcefully placing its overlay above an elevated (`Administrator`) topmost window using `SetWindowPos`. GAZE's Z-order guard keeps it above normal and standard topmost applications.
- **Capture Ladder Fallback (WGC → DDA → DWM / Opaque):**
  - If Windows Graphics Capture (Tier A) and DXGI Desktop Duplication (Tier B) are unavailable in a particular GPU/RDP/protected-content environment, GAZE automatically steps down to frosted dark glass (Layer 0 Cover `#0E1116` + dark gradient/typography) without failing coverage.
  - Note: Protected/DRM video playback surfaces (e.g., hardware-protected media in Edge/Netflix) may appear black in WGC/DDA frosted snapshots; GAZE still covers them opaquely or with dark glass.

---

## 2. Physical & Computer Vision Boundaries

- **Camera Field of View (FoV) & Occlusion:**
  GAZE can only detect faces and people visible within your webcam's optical field of view in sufficient lighting. A shoulder-surfer standing directly behind a narrow FoV, completely outside the frame, or hidden by severe backlighting may not be visible to the camera.
- **Single-User Posture Assumptions & Calibration:**
  Accurate head-pose ("looking away") and viewing-envelope detection depends on completing calibration in your normal seating position. Moving your laptop dramatically or changing external monitor geometry invalidates parts of the calibrated envelope until recalibrated.
- **No Identity Authentication:**
  GAZE does not perform facial recognition or store biometric templates. Its primary/secondary tracker distinguishes faces geometrically by position and size consistency—if two people swap seats while the screen is uncovered, GAZE protects conservatively until confident.
- **Webcam Hardware LED & OS Privacy:**
  When monitoring is enabled, Windows turns on your webcam's hardware privacy indicator LED (cannot be suppressed in software by design). Disabling monitoring or pausing releases the camera (`VisionHost` stops capture) and turns the LED off.

---

## 3. Fail-Safe Behavior

- **Camera Unplugged / Denied / In Use by Another App:**
  GAZE never quietly exposes your screen while monitoring is enabled. When the camera becomes unavailable or detection becomes unreliable (dark/occluded frames), GAZE covers the screen (`CameraUnavailableAction.Protect` by default) or pauses per your explicit setting.
- **Always Escapable (`INV-2`):**
  You are never trapped behind the overlay: press **`Ctrl+Alt+Shift+G`** (Emergency Reveal) at any time to immediately reveal the screen and pause monitoring for 10 minutes.
