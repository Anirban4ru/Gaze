# GAZE — Feedback & Issue Triage Guide

Feedback helps catch real-world webcam, driver, multi-monitor, and calibration edge cases across Windows 10 and Windows 11 hardware.

---

## 1. GitHub Discussions Categories

Discussions on this repository are organized into five categories:

| Category | Format | Purpose |
|---|---|---|
| **Announcements** | Announcement | New Windows releases, security notices, signing updates |
| **General** | Open-ended | General usage questions and workflow tips |
| **Ideas / feature requests** | Open-ended | Calibration ergonomics, overlay refinements, roadmap feedback |
| **Q&A** | Question / Answer | Troubleshooting webcam access, hotkeys, and preset behavior |
| **Show and tell** | Open-ended | Desk setups, multi-monitor DPI configurations, community feedback |

---

## 2. Information That Helps Reproduce Bugs

When filing a GitHub Issue using [`.github/ISSUE_TEMPLATE/bug_report.yml`](../../.github/ISSUE_TEMPLATE/bug_report.yml), include:

1. **GAZE version:** e.g., `v1.0.0`.
2. **Windows OS edition & build:** Run `winver` (e.g., `Windows 11 24H2 Build 26100` or `Windows 10 22H2`).
3. **Webcam & display layout:** Built-in laptop vs external USB webcam, monitor count, resolution, and DPI scaling (`100%`, `125%`, `150%`, etc.).
4. **Detection context (for false positives / false negatives):**
   - Which preset was selected (`Balanced`, `Relaxed`, `Strict`, `Custom`)?
   - Was lighting bright, dim, backlit (window behind you), or overhead?
   - Approximately how far were you or the second person from the webcam?
   - Did running 6-pose Calibration again resolve look-away triggers?

---

## 3. How to Share Local Logs Safely

GAZE writes rotating plain-text logs under:

```text
%LOCALAPPDATA%\GAZE\logs\
```

Before pasting any log snippet into a public GitHub issue:
- Read every line carefully.
- Redact your Windows username (`C:\Users\<redacted>`), computer hostname, camera friendly names if identifying, and any window titles if present.
- Note that GAZE never logs camera frames, images, or biometric landmarks (`INV-3`).

---

## 4. What Must Never Be Posted Publicly

> [!CAUTION]
> Never upload raw webcam videos, photographs of your face or desk, or unredacted desktop screenshots containing credentials, private emails, client work, tokens, or personal details to GitHub Issues or Discussions.
> For security vulnerabilities (`Gaze.Ipc`, overlay exposure, elevation interactions), follow [`SECURITY.md`](../../SECURITY.md) rather than opening a public issue.
