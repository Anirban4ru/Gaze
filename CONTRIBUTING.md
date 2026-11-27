# Contributing to GAZE

Thank you for helping improve **GAZE**. Every contribution should preserve GAZE's core promises: strictly offline execution, zero stored camera frames, fail-safe protection, and honest documentation.

---

## 1. Development Environment & Prerequisites

GAZE targets **Windows 11** and **Windows 10 (22H2+, x64)**.

| Tool | Required Version / Purpose |
|---|---|
| **Windows OS** | Windows 10 (Build `19041` / 22H2+) or Windows 11 (`x64`) |
| **.NET SDK** | `.NET 10 SDK` (`10.0.100+` with `latestFeature` roll-forward, `global.json`) |
| **PowerShell** | PowerShell 7+ (`pwsh`) for repository build, test, and validation scripts |
| **Python / uv** | Python `3.12` + `onnx`, `tf2onnx`, `tensorflow` (or `uv`) — needed only when converting MediaPipe models via `tools/fetch-models.ps1` |
| **Inno Setup 6** | Needed only when packaging the Windows installer via `tools/package.ps1` |
| **Node.js (Website only)** | Node.js `22+` and `npm` inside `website/` (completely separate from `GAZE.slnx`) |

No maintainer credentials, signing certificates, or private API tokens are needed to build, test, or contribute.

---

## 2. Building, Model Verification, and Running Tests

All repository workflows live under `tools/`:

```powershell
# 1. Fetch & verify pinned ONNX models into ./models/ (excluded from Git via .gitignore)
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/fetch-models.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/verify-models.ps1

# 2. Run static privacy, quality, and accessibility gates
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/check-no-network.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/check-no-placeholders.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/contrast-check.ps1

# 3. Build solution in Release configuration
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/build.ps1 -Configuration Release

# 4. Run full automated test suite
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/test.ps1 -Configuration Release
```

Optional packaging check (requires Inno Setup 6 installed locally):

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/package.ps1 -Version "1.0.0"
```

---

## 3. Code Style & Architectural Expectations

- **Formatting & Nullability:** Follow `.editorconfig` and `Directory.Build.props`. Nullable reference types are enabled across all projects, with `CS8600`, `CS8601`, `CS8602`, `CS8603`, `CS8604`, `CS8618`, and `CS8625` promoted to build errors.
- **Process & Layer Boundaries:**
  - `src/Gaze.Core` targets pure `net10.0` with **zero Windows dependencies**. Keep state machine logic deterministic via `IClock`.
  - Camera capture and ONNX inference stay isolated inside `Gaze.Vision` / `Gaze.VisionHost` (`GAZE.Vision.exe`).
  - Only numeric pose/state telemetry and opt-in bounded onboarding preview frames (`PreviewRingBuffer`) cross IPC boundaries (`Gaze.Ipc`).
  - Never reference `tests/Gaze.Testing` from any `src/` project (`tools/check-no-placeholders.ps1` fails the build if referenced).
- **WPF UI & Contrast:** Keep Dark and Light token parity across `ThemeTokens.Dark.xaml` and `ThemeTokens.Light.xaml`, and verify `>= 4.5:1` text contrast via `tools/contrast-check.ps1`.
- **Keep Dependencies Clean:** Central package versions are managed in `Directory.Packages.props` with NuGet lock files enabled (`RestorePackagesWithLockFile=true`). Keep website npm dependencies strictly inside `website/`.

---

## 4. Privacy & Security Rules for Contributions

Pull requests must preserve GAZE's security invariants (`docs/governance/PRIVACY.md`):

1. **Zero network code in `src/`:** Do not introduce `HttpClient`, `Socket`, crash reporters, auto-updaters, or telemetry SDKs. `tools/check-no-network.ps1` must pass cleanly.
2. **Zero persistent frames (`INV-3`):** Never write webcam images, crops, or facial frames to disk or logs.
3. **Never weaken fail-safe behavior (`INV-1`, `INV-2`):** Keep emergency reveal (`Ctrl+Alt+Shift+G`) immediate and keep overlay failure coverage strict.
4. **No secrets or personal paths:** Never commit tokens, certificates, local paths, or unapproved binaries.

---

## 5. Reporting Bugs Safely

> [!WARNING]
> **Protect your privacy when filing issues.** Do **not** attach raw webcam photos/videos, unredacted desktop screenshots containing sensitive windows, or logs containing personal filenames/paths.

Use [`.github/ISSUE_TEMPLATE/bug_report.yml`](.github/ISSUE_TEMPLATE/bug_report.yml) and include:
- GAZE version (e.g., `v1.0.0`) and Windows edition/build (e.g., Windows 11 Build `26300`).
- General webcam type (e.g., built-in laptop 720p UVC or USB camera) and monitor/DPI setup.
- Reproduction steps, actual behavior, and redacted log excerpts (`%LOCALAPPDATA%\GAZE\logs\`) if helpful.

---

## 6. Pull Request Process

1. Keep pull requests focused on a single bug fix, documentation update, or scoped improvement.
2. Explain **what** changed, **why**, and any privacy or UX trade-offs.
3. Ensure `.NET` build, automated tests, and static gates pass cleanly on Windows before requesting review.
4. Update relevant documentation (`docs/`, `CHANGELOG.md`, or `website/`) when user-facing behavior changes.
