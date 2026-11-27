## Summary

Describe the change and which problem or issue it addresses.

## Changes

-

## Privacy & Architecture Check

- [ ] No outbound network calls, telemetry, crash uploaders, or analytics added to `src/`.
- [ ] No webcam frames, facial crops, or biometric templates written to disk.
- [ ] `Gaze.Core` remains free of Windows-specific runtime dependencies.
- [ ] No secrets, tokens, certificates, or machine-specific local paths committed.
- [ ] No test doubles (`Gaze.Testing`) referenced by `src/`.

## Verification Run Locally

- [ ] `pwsh -NoProfile -ExecutionPolicy Bypass -File tools/check-no-network.ps1`
- [ ] `pwsh -NoProfile -ExecutionPolicy Bypass -File tools/check-no-placeholders.ps1`
- [ ] `pwsh -NoProfile -ExecutionPolicy Bypass -File tools/contrast-check.ps1`
- [ ] `pwsh -NoProfile -ExecutionPolicy Bypass -File tools/build.ps1 -Configuration Release`
- [ ] `pwsh -NoProfile -ExecutionPolicy Bypass -File tools/test.ps1 -Configuration Release`

If changing `website/`, confirm `npm run build` inside `website/` passes cleanly with zero console errors.
