# GAZE — Dependencies

All dependency versions and licenses:

| Package | Version | License | Purpose |
|---|---|---|---|
| Microsoft.Windows.CsWin32 | 0.3.371 | MIT | Win32 P/Invoke source generation (tray, hotkeys, Job Object, DWM, power) |
| Vortice.Direct3D11 / Direct2D1 / DirectComposition / DXGI | 3.8.3 | MIT | Hardware D3D11/D2D/DirectComposition pipeline for Frost overlay & GPU transitions |
| Microsoft.ML.OnnxRuntime | 1.32.0 | MIT | Local CPU ONNX inference for face detection & facial landmarks |
| Microsoft.Extensions.* | 10.0.15 | MIT | Generic host, dependency injection, structured logging & config |
| Microsoft.CodeAnalysis.NetAnalyzers | 11.0.100 | MIT | Static code analysis & reliability analyzers |
| xunit | 2.9.3 | Apache-2.0 | Unit & integration test framework |
| xunit.runner.visualstudio | 2.8.2 | Apache-2.0 | VSTest test adapter |
| Microsoft.NET.Test.Sdk | 18.12.0 | MIT | .NET test host SDK |
| FluentAssertions | 7.2.2 | Apache-2.0 | Expressive test assertions |
| FsCheck + FsCheck.Xunit | 3.6.0 | BSD-3-Clause | Property-based testing for state machine invariants |
| FlaUI.Core + FlaUI.UIA3 | 5.0.0 | MIT | UI Automation end-to-end test driver |
| Moq | 4.21.0 | BSD-3-Clause | Test mocking (test assemblies only) |
| coverlet.collector | 10.1.1 | MIT | Coverage collector |

Geometric 3×3 SVD head pose estimation (`Gaze.Vision.Geometry`) is implemented in pure C# to keep binary distribution size small and hot-path allocation-free.
