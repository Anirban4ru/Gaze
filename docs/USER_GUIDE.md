# GAZE — User Guide

Welcome to **GAZE — Screen Privacy for Windows**. This guide walks you through installation, first-run setup, posture calibration, everyday controls, and fine-tuning settings.

---

## 1. Installation & First Launch

1. Download `Gaze-1.0.0.exe` and `Gaze-1.0.0.exe.sha256` from GitHub Releases.
2. (Optional) Verify the SHA-256 checksum in PowerShell:
   ```powershell
   (Get-FileHash .\Gaze-1.0.0.exe -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\Gaze-1.0.0.exe.sha256).Split(' ')[0].Trim()
   ```
3. Run `Gaze-1.0.0.exe`. No administrator prompt or elevation will appear.
4. When Windows SmartScreen appears ("Windows protected your PC"), click **More info** followed by **Run anyway**.
5. Once installation finishes, GAZE launches automatically and opens the Setup & Calibration Wizard.

---

## 2. First-Run Setup & Calibration Wizard

Setup teaches GAZE your natural head posture and screen viewing bounds before screen protection is activated. Setup cannot be skipped; if closed early, GAZE saves your progress and resumes where you left off on the next launch.

### Step 1: Welcome
Introduces GAZE's core behavior: blurring your display when you turn away or when someone stands behind you, and clearing smoothly when you return.

### Step 2: Privacy Guarantees
Explains GAZE's local-only design: 100% on-device vision inference, zero images or video written to disk, zero outbound network activity, and hardware camera LED reflection.

### Step 3: Camera Access & Device Selection
- **Permission Check:** Windows must allow desktop applications to access your webcam. If access is blocked, GAZE explains how to enable **"Let desktop apps access your camera"** in Windows Settings (`ms-settings:privacy-webcam`) and proceeds automatically as soon as access is restored.
- **Camera Selection:** Select your webcam from the list. GAZE prioritizes pure-color cameras by default and includes an option to show compound/IR devices if needed.

### Step 4: Alignment & Live Preview
- Click **Start Live Preview** to start the RAM-only local camera feed.
- Center your face comfortably inside the oval guide. An accent bounding frame confirms face detection.
- Click **Continue** once lighting and framing look good.

### Step 5: Guided 6-Pose Calibration
Calibration maps your natural viewing boundaries strictly in each direction so normal glances across your display don't trigger false blurs:
1. **Center (Neutral):** Look steadily at the center of your screen.
2. **Left Edge:** Turn or glance clearly toward the left edge of your screen.
3. **Right Edge:** Turn or glance clearly toward the opposite (right) edge.
4. **Top Edge:** Tilt or glance slightly toward the top edge.
5. **Bottom Edge:** Glance slightly down toward the bottom edge.
6. **Keyboard Glance:** Glance down toward your keyboard (can be optionally skipped if needed; skipping keeps tighter downward pitch protection).

If a step times out (e.g., too dark, multiple faces, or holding straight ahead without glancing in the target direction), GAZE shows a plain-language reason and a **Retry step** button.

### Step 6: Interactive Safety Test
Tests the real privacy overlay safely:
- Shows the emergency reveal hotkey (**`Ctrl+Alt+Shift+G`**) before starting.
- Look away briefly to trigger protection, then look back to reveal your display.
- **Safety Auto-Clear:** The test clears automatically after 10 seconds if nothing else ends it.

### Step 7: Sensitivity Preset
Choose how quickly GAZE protects your display:
- **Balanced (Recommended):** `1.5 s` look-away delay and medium behind-you range.
- **Relaxed:** `2.5 s` look-away delay to minimize interruptions during frequent head turns.
- **Strict:** `0.8 s` rapid look-away delay and extended behind-you detection range.

### Step 8: Finish
Choose whether to enable protection immediately and whether to start GAZE automatically when signing in, then click **Finish**.

---

## 3. Daily Usage & Controls

Once setup completes, GAZE runs quietly from the Windows notification area (system tray).

### System Tray Icon
GAZE displays a monochrome optical-eye tray icon that adapts automatically to Windows Light and Dark taskbar themes, with a subtle indicator dot for active protection, paused states, or incomplete setup.

### Tray Menu Options
Right-click the GAZE tray icon to:
- **Enable / Turn Off Protection:** Toggle active monitoring and camera release.
- **Manual Privacy (`Ctrl+Alt+G`):** Cover or reveal your screen immediately.
- **Pause Monitoring:** Suspend protection temporarily (10 minutes, 30 minutes, 1 hour, or indefinitely).
- **Open Settings:** Adjust detection thresholds, overlay blur, hotkeys, and recalibration.
- **Exit:** Shut down GAZE and terminate the child vision process cleanly.

### Keyboard Shortcuts

| Shortcut | Action | Description |
|---|---|---|
| **`Ctrl+Alt+Shift+G`** | **Emergency Reveal** | Immediately uncovers all displays and pauses monitoring (works even if camera fails). |
| **`Ctrl+Alt+G`** | **Manual Privacy** | Toggles the privacy overlay on or off anytime. |

---

## 4. Settings & Data Control

- **Detection:** Toggle Look-away, Head-turn, Absence, and Nearby people rules, switch sensitivity presets, or fine-tune millisecond delays.
- **Overlay:** Adjust blur intensity, darkening tint, activation/reveal GPU animations, Reduced Motion, and multi-monitor coverage.
- **Privacy:** Inspect `%LOCALAPPDATA%\GAZE`, export non-biometric configuration JSON, or click **Delete All Data** at any time.
- **Calibration:** Click **Recalibrate** whenever you change desk height, external monitors, or seating distance.

---

## 5. Troubleshooting

**Q: Windows says "Camera access is turned off" when GAZE launches.**  
A: Open Windows **Settings → Privacy & security → Camera** and turn on **"Camera access"** and **"Let desktop apps access your camera"**. GAZE re-checks automatically when you return to the window.

**Q: The screen covers while glancing toward a monitor corner.**  
A: Open **Settings → Calibration** and run guided posture calibration again, or switch preset from **Strict** to **Balanced** / **Relaxed**.

**Q: I am joining a video call in Zoom or Microsoft Teams.**  
A: GAZE supports `SharedReadOnly` fallback when another app locks the webcam, or you can right-click the tray icon and pause monitoring during your call.
