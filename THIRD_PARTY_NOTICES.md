# Third-Party Notices — GAZE

This file lists third-party software and models shipped or used in building/testing GAZE.

---

## Runtime and framework

- **Microsoft .NET 10 (10.0.15)** — MIT License — https://github.com/dotnet/runtime
- **Microsoft.Extensions.Hosting / DI / Logging / Configuration / Options (10.0.15)** — MIT License — https://github.com/dotnet/runtime

## Windows platform

- **Microsoft.Windows.CsWin32 (0.3.371)** — MIT License — https://github.com/microsoft/CsWin32

## Graphics and overlay

- **Vortice.Direct3D11 / Direct2D1 / DirectComposition / DXGI (3.8.3)** — MIT License — https://github.com/amerkoleci/Vortice.Windows

## Inference

- **Microsoft.ML.OnnxRuntime (1.32.0)** — MIT License — https://github.com/microsoft/onnxruntime

## Testing (dev/test assemblies only — not shipped)

- **xUnit (2.9.3)** / **xunit.runner.visualstudio (2.8.2)** — Apache-2.0 — https://github.com/xunit/xunit
- **FluentAssertions (7.2.2)** — Apache-2.0 — https://github.com/fluentassertions/fluentassertions
- **FsCheck (3.6.0)** / **FsCheck.Xunit (3.6.0)** — BSD-3-Clause — https://github.com/fscheck/FsCheck
- **FlaUI.Core / FlaUI.UIA3 (5.0.0)** — MIT License — https://github.com/FlaUI/FlaUI
- **Moq (4.21.0)** — BSD-3-Clause — https://github.com/devlooped/moq
- **coverlet.collector (10.1.1)** — MIT License — https://github.com/coverlet-coverage/coverlet

## Computer vision models

- **YuNet Face Detector (`face_detection_yunet_2026may.onnx`)** — MIT License
  - Source: https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet
  - Licence: https://raw.githubusercontent.com/opencv/opencv_zoo/main/models/face_detection_yunet/LICENSE
  - Version: `2026may` (229,738 bytes)
  - SHA-256: `EBAFCE4E3C118D6554634BE5C27AB333B4C047A9A8C3FAF1D7CF93101C22F0F0`

- **MediaPipe Face Landmarker (`face_landmarks_detector.onnx`)** — Apache-2.0 License
  - Source: https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/latest/face_landmarker.task (converted from `face_landmarks_detector.tflite` via `tf2onnx --opset 15`)
  - Licence: https://raw.githubusercontent.com/google-ai-edge/mediapipe/master/LICENSE
  - Version: `float16-latest` (task SHA-256 `64184E229B263107BC2B804C6625DB1341FF2BB731874B0BCC2FE6544E0BC9FF`, ONNX 4,920,995 bytes)
  - SHA-256: `75E1BE4F900C809594FCEF555F670E91D5F782FF5EE5D841FF54A77C74FCCA3C`

---

*Full dependency rationale and alternatives rejected are documented in `docs/architecture/DEPENDENCIES.md`.*
