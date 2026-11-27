# Security Policy

## Supported Versions

Only the latest tagged release on the `v1.0.x` branch is actively maintained with security and reliability updates.

| Version | Supported | Notes |
|---|---|---|
| `1.0.x` (Windows x64) | Yes | Windows 11 and Windows 10 (22H2+) |

---

## Reporting a Vulnerability

Please **do not** report security vulnerabilities, IPC privilege bypasses, or overlay-leak issues in public GitHub issues or Discussions before a fix is prepared.

1. Use **GitHub Private Vulnerability Reporting** on this repository (`Security` tab &rarr; `Advisories` &rarr; `Report a vulnerability`, once enabled by the maintainer).
2. Include a clear description of the affected module (`Gaze.Overlay`, `Gaze.Ipc`, `Gaze.Platform`, `Gaze.VisionHost`, etc.), reproduction steps, and affected Windows version/build.
3. **Protect your privacy:** Never upload webcam captures, personal desktop screenshots, or unredacted log files.

If Private Vulnerability Reporting is temporarily unavailable on GitHub, open a minimal issue asking the maintainer for a private contact channel without disclosing exploit details publicly.

---

## Security & Verification Scope

- Source-level offline guarantees are audited in [`docs/governance/PRIVACY.md`](docs/governance/PRIVACY.md) and enforced in CI by [`tools/check-no-network.ps1`](tools/check-no-network.ps1).
- Artifact integrity and code-signing provenance are documented in [`docs/governance/CODE_SIGNING_POLICY.md`](docs/governance/CODE_SIGNING_POLICY.md).
- GAZE is open-source software and has **not** undergone a third-party external security audit.
