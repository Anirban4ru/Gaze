# GAZE — Code Signing Policy

> **Current Status:** **Unsigned Releases Today (Initial SignPath Application Deferred).**  
> GAZE applied for free open-source code signing through the **[SignPath Foundation](https://signpath.org/terms)**. On **2026-11-27**, SignPath declined initial approval because the Foundation program requires stronger external public visibility and community adoption signals (GitHub stars, forks, contributors, independent external discussions/articles, and sustained project activity). **No release binaries distributed today are signed by SignPath Foundation certificates.** We plan to reapply once the project achieves broader community recognition.

---

## 1. Scope of Intended Signing (After Acceptance Only)

Once approved by the SignPath Foundation and configured cleanly in CI:

- **Intended Signed Artifacts:**
  - The per-user Windows installer (`Gaze-<version>.exe`) packaged via `tools/package.ps1` and `tools/installer/gaze-setup.iss`.
  - Application binaries bundled inside that release (`GAZE.exe` and `GAZE.Vision.exe`), where supported by the approved artifact configuration.
- **Excluded Artifacts:** Source archives, companion `.sha256` checksum text files, and static website builds (`website/`) are not code-signed Authenticode executables.

---

## 2. Source Repository & Build Provenance

- **Source Repository:** [`https://github.com/Anirban4ru/Gaze`](https://github.com/Anirban4ru/Gaze) (MIT License)
- **Trusted Build Origin:** Automated GitHub Actions release workflows on GitHub-hosted `windows-latest` runners ([`.github/workflows/release.yml`](../../.github/workflows/release.yml)), building from annotated release tags (`v*`) or explicit maintainer `workflow_dispatch` inputs on protected release refs.
- **Build Determinism & Verification:**
  - `.NET` builds enable `<Deterministic>true</Deterministic>` and `<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>` in [`Directory.Build.props`](../../Directory.Build.props).
  - Pre-package checks run model SHA-256 verification (`tools/verify-models.ps1`), network isolation enforcement (`tools/check-no-network.ps1`), placeholder checks (`tools/check-no-placeholders.ps1`), UI contrast checks (`tools/contrast-check.ps1`), release compilation (`tools/build.ps1`), and automated tests (`tools/test.ps1`).
  - Every published installer ships with a companion `Gaze-<version>.exe.sha256` verification digest.

---

## 3. Team Roles, Approvers & Current Constraint

Per open-source transparency and SignPath Foundation team-role principles:

- **Author / Committer:** **`Anirban4ru`** (current maintainer).
- **Reviewer / Approver Roles:** GAZE is currently maintained by a single maintainer (`Anirban4ru`) without an independent second reviewer in this repository. Prior to enabling automated SignPath Foundation signing in CI, role-separation and approval policy requirements will be aligned with the SignPath Foundation (either by adding a designated reviewer/approver or configuring an approved policy tier).
- **Mandatory Approval Gate:** Once signing is activated, every signed release build will require explicit approval through the configured signing policy before publication. Signing is never triggered from forked or unreviewed pull requests.

---

## 4. Account Security (MFA Requirement)

Multi-factor authentication (**MFA**) is mandatory for:
- All GitHub accounts with write, maintain, admin, or release-tag privileges on `Anirban4ru/Gaze`.
- All SignPath.io organization users, reviewers, and approvers associated with the GAZE project.

---

## 5. Privacy Policy Statement

In accordance with SignPath Foundation eligibility requirements and [`PRIVACY.md`](PRIVACY.md):

- GAZE runs **100% offline** on the user's local Windows computer.
- GAZE collects **no telemetry, analytics, user accounts, crash dumps, or personal data**, and opens **no outbound network sockets** (`tools/check-no-network.ps1`).
- No webcam frames, images, videos, or biometric facial templates are ever stored on disk or transmitted off the device. Only local settings JSON, non-biometric viewing-angle bounds (`calibration.json`), and bounded local rotating text logs are stored inside `%LOCALAPPDATA%\GAZE`, all deletable from inside the app or uninstaller.

---

## 6. Planned Attribution (Inactive Until Acceptance & Activation)

The SignPath Foundation attribution notice below is **NOT active** today while builds remain unsigned and reapplication awaits broader public adoption. Only **after** future reapplication approval, written acceptance, CI integration activation, and verified signed binary publication (and after verifying the latest wording against [signpath.org/terms](https://signpath.org/terms)) should the following attribution be displayed cleanly on release/download pages:

> *Planned attribution (inactive until approval & activation):*  
> "Free code signing provided by SignPath.io, certificate by SignPath Foundation"
