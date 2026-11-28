<div align="center">

  <a href="https://github.com/Anirban4ru/Gaze">
    <img src="src/Gaze.App/Assets/gaze-brand.svg" alt="GAZE" width="84" height="84" />
  </a>

  <h1>GAZE</h1>

  <p>
    <strong>Automatic screen privacy for Windows &mdash; blurs your display the instant you look away or someone steps behind you, running 100% offline.</strong>
  </p>

  <p>
    <a href="https://github.com/Anirban4ru/Gaze/releases/latest">
      <img src="https://img.shields.io/badge/Download_for_Windows-Latest_Installer-2F6FED?style=for-the-badge&logo=data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0id2hpdGUiPjxwYXRoIGQ9Ik0zIDNoOC41djguNUgzVjN6bTkuNSAwSDIxdjguNWgtOC41VjN6TTMgMTIuNWg4LjVWMjFIM3YtOC41em05LjUgMEgyMVYyMWgtOC41di04LjV6Ii8%2BPC9zdmc%2B" alt="Download GAZE for Windows" />
    </a>
    <a href="#download--quick-start">
      <img src="https://img.shields.io/badge/SHA--256_%26_Setup-Quick_Start-1F2328?style=for-the-badge" alt="SHA-256 and Quick Start" />
    </a>
  </p>

  <p>
    <img src="https://img.shields.io/badge/C%23_13-.NET_10-512BD4?style=flat-square&labelColor=1B1D20&logo=dotnet&logoColor=white" alt="C# 13 and .NET 10" />
    <img src="https://img.shields.io/badge/UI-WPF_%26_Mica-0078D4?style=flat-square&labelColor=1B1D20" alt="WPF and Mica" />
    <img src="https://img.shields.io/badge/Graphics-Direct3D_11_%2F_DComp-2B5B84?style=flat-square&labelColor=1B1D20" alt="Direct3D 11 and DirectComposition" />
    <img src="https://img.shields.io/badge/Vision-ONNX_Runtime_(Offline)-3B4252?style=flat-square&labelColor=1B1D20&logo=onnx&logoColor=white" alt="ONNX Runtime Offline" />
    <img src="https://img.shields.io/badge/License-MIT-2E7D32?style=flat-square&labelColor=1B1D20" alt="MIT License" />
  </p>

  <p>
    <a href="#what-gaze-does">Overview</a> &nbsp;&middot;&nbsp;
    <a href="#engineering-highlights">Engineering Highlights</a> &nbsp;&middot;&nbsp;
    <a href="#download--quick-start">Download &amp; Setup</a> &nbsp;&middot;&nbsp;
    <a href="#screenshots">Screenshots</a> &nbsp;&middot;&nbsp;
    <a href="#architecture">Architecture</a> &nbsp;&middot;&nbsp;
    <a href="#privacy--limitations">Privacy</a> &nbsp;&middot;&nbsp;
    <a href="#documentation">Docs</a>
  </p>

  <p>
    <sub>Supports <strong>Windows 11</strong> &amp; <strong>Windows 10 (22H2+, x64)</strong> &nbsp;&middot;&nbsp; No accounts, no cloud APIs, no saved video &nbsp;&middot;&nbsp; macOS not available (<a href="ROADMAP.md">Roadmap</a>)</sub>
  </p>

  <br />

  <img src="docs/assets/frost-overlay.png" alt="GAZE frosted privacy overlay active over a Windows desktop session" width="760" />
  <br />
  <sub>DirectComposition frosted privacy shield engaging in under 2 ms &mdash; 0.0% readable text via OCR while keeping Zoom and Teams screen shares unaffected.</sub>

</div>

---

## What GAZE Does

Working in open offices, coffee shops, flights, or shared spaces often exposes sensitive code, client budgets, or credentials the moment you turn your head or someone walks past. **GAZE** runs quietly in your Windows system tray, watches lightweight posture cues from your webcam strictly in volatile RAM, and covers your screens before wandering eyes can read them.

| Capability | What It Means Day-to-Day |
|---|---|
| **Look-Away & Walk-Away Shield** | Automatically blurs all attached monitors when you turn away or step back from your desk, then clears smoothly once your gaze returns. |
| **Shoulder-Surfing Protection** | Detects a second person stepping behind or beside you and engages frosted protection conservatively until your view is clear. |
| **Posture-Calibrated to Your Desk** | An 8-step onboarding wizard with 6-pose calibration maps your display edges and downward keyboard glances so normal typing and dual-monitor work avoid false triggers. |
| **100% On-Device & Offline** | Inference runs inside a sandboxed child process (`GAZE.Vision.exe`) with zero outbound network sockets, zero accounts, and zero saved frames or biometric profiles. |
| **Instant Manual & Escape Hotkeys** | Press **`Ctrl+Alt+G`** to cover manually anytime, or **`Ctrl+Alt+Shift+G`** to reveal immediately and pause protection. |

---

## Engineering Highlights

> **Built as a multi-process native Windows systems project:** combines real-time computer vision, hardware-accelerated Direct3D 11 / DirectComposition rendering, OS Job Object sandboxing, deterministic memory discipline, and static CI privacy verification.

| Benchmark / Engineering Metric | Measured Result | Verification Source |
|---|---|---|
| **Layer-0 Safety Cover Latency** | **`< 2 ms`** to full opaque screen cover | [`PERFORMANCE_REPORT.md`](docs/architecture/PERFORMANCE_REPORT.md) |
| **Blurred Text Recovery (OCR)** | **`0.0%`** readable characters across `100%–200%` DPI | [`DECISIONS.md`](docs/architecture/DECISIONS.md) |
| **Vision Pipeline Cycle (`Stable`)** | **`9.05 ms`** mean (`0.05 ms` motion gate, `0.01 ms` SVD pose) | [`PERFORMANCE_REPORT.md`](docs/architecture/PERFORMANCE_REPORT.md) |
| **3D Head-Pose Accuracy (SVD)** | **`0.0000°`** synthetic exact / **`0.3683°`** perturbed MAE (`125` poses) | [`CV_EVALUATION.md`](docs/architecture/CV_EVALUATION.md) |
| **Steady-State Resource Usage** | **`1.8% – 2.9%` CPU**, **`0.0%` idle GPU** (`35.60 MB` + `70.17 MB` WS) | [`PERFORMANCE_REPORT.md`](docs/architecture/PERFORMANCE_REPORT.md) |
| **Hot-Path GC Allocations** | **`0 Gen0 / 0 Gen1 / 0 Gen2`** over `1,000` frames | [`PERFORMANCE_REPORT.md`](docs/architecture/PERFORMANCE_REPORT.md) |
| **Automated Test Coverage** | **`94 / 94`** unit, IPC, CV & integration tests passing (`6` suites) | [`tests/`](tests) |

**Core architectural design choices:**

- **OS Process Isolation (`Job Objects` + `User-SID ACL` Pipes):** Raw MediaFoundation camera frames stay confined inside the supervised `GAZE.Vision.exe` worker process under `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`. Only numeric head-pose metrics cross to the UI/agent host over a user-SID restricted named pipe.
- **Zero-Leak Dual-Layer Overlay:** On trigger, a Win32 GDI topmost safety shield locks the screen in `< 2 ms` while Direct3D 11 / Direct2D `GaussianBlur` + `DirectComposition` renders an anti-banding frosted overlay (`WDA_EXCLUDEFROMCAPTURE` keeps video calls unaffected).
- **Deterministic CI & Static Privacy Gates:** GitHub Actions runs locked NuGet restore (`--locked-mode`), checks that zero networking APIs (`HttpClient`, sockets) exist in `src/`, audits dark/light theme contrast ratios (`WCAG >= 4.5:1`), and verifies SHA-256 ONNX model integrity.

---

## Download & Quick Start

Prebuilt per-user installers (**Windows 11** and **Windows 10 22H2+, x64**) are published on [GitHub Releases](https://github.com/Anirban4ru/Gaze/releases/latest). macOS builds are not available.

| Artifact | Purpose | Link |
|---|---|---|
| **Latest Windows Installer** | Always points to the newest release (`GAZE.exe` + `GAZE.Vision.exe` + models) | [Download Latest Release](https://github.com/Anirban4ru/Gaze/releases/latest) |
| **`Gaze-1.0.0.exe`** | Direct `v1.0.0` per-user installer (`59.6 MB`, no admin UAC required) | [`Gaze-1.0.0.exe`](https://github.com/Anirban4ru/Gaze/releases/download/v1.0.0/Gaze-1.0.0.exe) |
| **`Gaze-1.0.0.exe.sha256`** | Companion SHA-256 integrity hash file | [`Gaze-1.0.0.exe.sha256`](https://github.com/Anirban4ru/Gaze/releases/download/v1.0.0/Gaze-1.0.0.exe.sha256) |
| **Release Notes & Policy** | Changelog highlights and code-signing provenance | [`v1.0.0.md`](docs/releases/v1.0.0.md) &middot; [`CODE_SIGNING_POLICY.md`](docs/governance/CODE_SIGNING_POLICY.md) |

### 4-Step Setup

1. Download **`Gaze-1.0.0.exe`** (or grab the [latest release](https://github.com/Anirban4ru/Gaze/releases/latest)).
2. Run the installer &mdash; installs per user into `%LOCALAPPDATA%\Programs\GAZE` without administrator elevation.
3. Walk through the onboarding wizard to grant camera consent, complete the 6-pose calibration, and verify the 10-second safety test.
4. Control protection anytime from the taskbar tray icon, **`Ctrl+Alt+G`** (toggle cover), or **`Ctrl+Alt+Shift+G`** (emergency reveal & pause).

<details>
<summary><strong>Verify SHA-256 checksum in PowerShell (optional)</strong></summary>

```powershell
(Get-FileHash .\Gaze-1.0.0.exe -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\Gaze-1.0.0.exe.sha256).Split(' ')[0].Trim()
```

</details>

> [!NOTE]
> **Windows SmartScreen (`Unsigned Today`):** Early `v1.0.0` releases are **unsigned** because initial open-source signing via the **[SignPath Foundation](https://signpath.org/)** awaits broader public project adoption. After checking the SHA-256 hash above, choose **More info &rarr; Run anyway** if SmartScreen prompts. See [`CODE_SIGNING_POLICY.md`](docs/governance/CODE_SIGNING_POLICY.md) for full details.

---

## Screenshots

<div align="center">
<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/assets/home-dark.png" alt="GAZE Control Center in Dark theme" width="400" />
      <br />
      <sub><strong>Control Center (Dark Theme)</strong> &mdash; Protection state, camera availability, and quick presets without an exposed camera preview</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/assets/home-light.png" alt="GAZE Control Center in Light theme" width="400" />
      <br />
      <sub><strong>Control Center (Light Theme)</strong> &mdash; Matches native Windows 11 Light/Dark Mica preferences</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="docs/assets/settings-overlay-dark.png" alt="Overlay settings and live preview in Dark theme" width="400" />
      <br />
      <sub><strong>Overlay &amp; Multi-Monitor Tuning</strong> &mdash; Custom blur strength, dark tint opacity, presets, and hotkeys</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/assets/onboarding-calibrate-dark.png" alt="Guided 6-pose calibration wizard" width="368" />
      <br />
      <sub><strong>Guided 6-Pose Calibration</strong> &mdash; Learns monitor edges and keyboard glances to minimize false blurs</sub>
    </td>
  </tr>
</table>
</div>

<details>
<summary><strong>Preview: Interactive 10-second onboarding safety test</strong></summary>

<p align="center">
  <img src="docs/assets/onboarding-safety-dark.png" alt="Interactive safety test onboarding step" width="430" />
  <br />
  <sub>Guided first-run safety check showing the emergency reveal shortcut before enabling continuous tray protection.</sub>
</p>

</details>

---

## Architecture

GAZE isolates UI, privacy state policy, Direct3D rendering, and on-device computer vision into clear boundaries across two OS processes. Click any node in the diagram below to jump directly to its source file on GitHub:

```mermaid
flowchart TD

subgraph group_app["Desktop app"]
  node_app["WPF shell<br/>[MainWindow.xaml.cs]"]
  node_controller["App controller<br/>[AppController.cs]"]
  node_settings["Settings UI"]
  node_onboarding["Onboarding calibration"]
end

subgraph group_engine["Protection engine"]
  node_store[("Settings and calibration store<br/>[SettingsStore.cs]")]
  node_config["Settings and profiles<br/>[GazeSettings.cs]"]
  node_agent["Engine host<br/>[EngineHost.cs]"]
  node_supervisor["Vision supervisor"]
  node_state["Privacy state machine"]
  node_ipc["Named-pipe IPC<br/>[GazePipeServer.cs]"]
  node_observations["Numeric observations<br/>[Observation.cs]"]
end

subgraph group_vision["On-device vision"]
  node_worker["Vision worker"]
  node_camera["Camera capture"]
  node_pipeline["Vision pipeline<br/>[VisionPipeline.cs]"]
  node_yunet["Face detection"]
  node_landmarker["Face landmarks"]
  node_pose["Head-pose estimation"]
end

subgraph group_privacy["Privacy presentation"]
  node_overlay["Dual-layer overlay<br/>[OverlayManager.cs]"]
  node_blur["GPU blur pipeline<br/>[BlurPipeline.cs]"]
end

subgraph group_platform["Windows platform"]
  node_tray["Tray and agent shell<br/>[TrayIconService.cs]"]
  node_job["Worker process isolation"]
end

node_user(("User"))

node_user -->|"uses"| node_app
node_app -->|"delegates to"| node_controller
node_controller -->|"loads settings"| node_store
node_settings -.->|"updates settings"| node_controller
node_onboarding -.->|"requests calibration"| node_controller
node_store -->|"persists"| node_config
node_controller -->|"sends commands"| node_ipc
node_agent -->|"evaluates events"| node_state
node_agent -->|"applies effects"| node_overlay
node_agent -->|"manages worker"| node_supervisor
node_agent -->|"hosts pipe"| node_ipc
node_supervisor -->|"isolates process"| node_job
node_worker -->|"sends observations"| node_ipc
node_worker -->|"processes frames"| node_pipeline
node_worker -.->|"controls capture"| node_camera
node_pipeline -->|"detects faces"| node_yunet
node_pipeline -->|"estimates landmarks"| node_landmarker
node_pipeline -->|"estimates pose"| node_pose
node_pipeline -->|"produces"| node_observations
node_overlay -->|"renders frost"| node_blur
node_tray -.->|"controls protection"| node_agent

click node_app "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.App/MainWindow.xaml.cs"
click node_controller "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.App/Services/AppController.cs"
click node_settings "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.App/Views/Pages/SettingsPage.xaml.cs"
click node_onboarding "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.App/Views/OnboardingWizardWindow.xaml.cs"
click node_store "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Core/Config/SettingsStore.cs"
click node_config "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Core/Config/GazeSettings.cs"
click node_agent "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Agent/EngineHost.cs"
click node_supervisor "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Agent/VisionSupervisor.cs"
click node_state "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Core/Privacy/PrivacyStateMachine.cs"
click node_ipc "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Ipc/Transport/GazePipeServer.cs"
click node_worker "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.VisionHost/VisionWorkerHost.cs"
click node_camera "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Vision/Camera/MediaFrameCameraSource.cs"
click node_pipeline "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Vision/Pipeline/VisionPipeline.cs"
click node_yunet "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Vision/Inference/YuNetFaceDetector.cs"
click node_landmarker "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Vision/Inference/MediaPipeFaceLandmarker.cs"
click node_pose "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Vision/Geometry/SvdHeadPoseEstimator.cs"
click node_observations "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Core/Observations/Observation.cs"
click node_overlay "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Overlay/OverlayManager.cs"
click node_blur "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Overlay/BlurPipeline.cs"
click node_tray "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Platform/Shell/TrayIconService.cs"
click node_job "https://github.com/Anirban4ru/Gaze/blob/main/src/Gaze.Platform/Processes/JobObjectSupervisor.cs"

classDef toneNeutral fill:#f8fafc,stroke:#334155,stroke-width:1.5px,color:#0f172a
classDef toneBlue fill:#dbeafe,stroke:#2563eb,stroke-width:1.5px,color:#172554
classDef toneAmber fill:#fef3c7,stroke:#d97706,stroke-width:1.5px,color:#78350f
classDef toneMint fill:#dcfce7,stroke:#16a34a,stroke-width:1.5px,color:#14532d
classDef toneRose fill:#ffe4e6,stroke:#e11d48,stroke-width:1.5px,color:#881337
classDef toneIndigo fill:#e0e7ff,stroke:#4f46e5,stroke-width:1.5px,color:#312e81
classDef toneTeal fill:#ccfbf1,stroke:#0f766e,stroke-width:1.5px,color:#134e4a
class node_app,node_controller,node_settings,node_onboarding,node_user toneBlue
class node_store,node_config,node_agent,node_supervisor,node_state,node_ipc,node_observations toneAmber
class node_worker,node_camera,node_pipeline,node_yunet,node_landmarker,node_pose toneMint
class node_overlay,node_blur toneRose
class node_tray,node_job toneIndigo
```

### Module Breakdown

| Project | Responsibility | Key Entry Point |
|---|---|---|
| `Gaze.App` | Single-instance Windows 11 WPF Mica shell, onboarding wizard & settings | [`MainWindow.xaml.cs`](src/Gaze.App/MainWindow.xaml.cs) |
| `Gaze.Agent` | Protection orchestration, signal evaluators, preset timing & worker supervision | [`EngineHost.cs`](src/Gaze.Agent/EngineHost.cs) |
| `Gaze.Core` | Calibration geometry, settings schemas, atomic JSON persistence & privacy FSM | [`PrivacyStateMachine.cs`](src/Gaze.Core/Privacy/PrivacyStateMachine.cs) |
| `Gaze.Overlay` | Direct3D 11 / Direct2D `GaussianBlur`, `DirectComposition` animations & capture ladder | [`OverlayManager.cs`](src/Gaze.Overlay/OverlayManager.cs) |
| `Gaze.Platform` | Win32 interop, Job Object sandboxing, tray shell, power/lock hooks & hotkeys | [`JobObjectSupervisor.cs`](src/Gaze.Platform/Processes/JobObjectSupervisor.cs) |
| `Gaze.VisionHost` | Standalone hidden child process hosting camera lifecycle and inference | [`VisionWorkerHost.cs`](src/Gaze.VisionHost/VisionWorkerHost.cs) |
| `Gaze.Vision` | MediaFoundation RAM capture, unsafe NV12 conversion, YuNet + MediaPipe ONNX & SVD | [`VisionPipeline.cs`](src/Gaze.Vision/Pipeline/VisionPipeline.cs) |
| `Gaze.Vision.Abstractions` | Shared vision observation contracts and head-pose interfaces | [`src/Gaze.Vision.Abstractions`](src/Gaze.Vision.Abstractions) |
| `Gaze.Ipc` | User-SID ACL named-pipe server/client transport and framed control protocol | [`GazePipeServer.cs`](src/Gaze.Ipc/Transport/GazePipeServer.cs) |

<details>
<summary><strong>Repository structure</strong></summary>

```text
.
├── .github/
│   ├── ISSUE_TEMPLATE/        # Bug report & feature request templates
│   └── workflows/             # SHA-pinned CI checks & automated Inno Setup release pipeline
├── docs/
│   ├── architecture/          # System design, benchmarks, CV eval, ADRs & dependencies
│   ├── assets/                # Windows 11 screenshots & social preview banner
│   ├── governance/            # Privacy guarantee, code signing policy, limitations & triage guide
│   ├── releases/              # Version release notes
│   └── USER_GUIDE.md          # Installation, 6-pose calibration, hotkeys & troubleshooting
├── models/                    # ONNX model manifest & SHA-256 verification metadata
├── src/                       # 9 modular C# 13 / .NET 10 projects (GAZE.slnx)
├── tests/                     # 6 test suites + Gaze.Testing harness (94 automated tests)
├── tools/                     # Build, test, packaging & static quality/privacy scripts
├── website/                   # Next.js 16 + Tailwind CSS + Framer Motion product website (Vercel)
├── CHANGELOG.md
├── CONTRIBUTING.md
├── LICENSE                    # MIT License
├── ROADMAP.md
├── SECURITY.md
└── THIRD_PARTY_NOTICES.md
```

</details>

---

## Privacy & Limitations

GAZE is designed so even a compromised UI layer cannot silently exfiltrate video frames or keep the camera running without visible hardware feedback:

- **What it covers:** Look-away turns, stepping away from your desk, and bystanders entering your webcam's field of view under normal indoor lighting. Turning protection off or locking Windows stops `GAZE.Vision.exe` cleanly so the camera LED turns off.
- **Honest OS & optical limits:** Software overlays cannot block external phone cameras or Windows Secure Desktop prompts (`Ctrl+Alt+Del`, UAC elevation, Lock Screen), and heavy backlighting or extreme side angles reduce detection confidence cleanly toward conservative fail-safe behavior.
- **Screen sharing safe:** `WDA_EXCLUDEFROMCAPTURE` excludes the blur shield from Zoom, Microsoft Teams, and Google Meet screen shares.

Inspect audited source checks in [`PRIVACY.md`](docs/governance/PRIVACY.md) and platform limits in [`LIMITATIONS.md`](docs/governance/LIMITATIONS.md).

---

## Documentation

| Document | Scope |
|---|---|
| [**User Guide**](docs/USER_GUIDE.md) | Everyday setup, 6-pose posture calibration, system tray controls, hotkeys & FAQ |
| [**System Architecture**](docs/architecture/ARCHITECTURE.md) | Process isolation, privacy state machine, display capture ladder & IPC protocol |
| [**Privacy Guarantee**](docs/governance/PRIVACY.md) | RAM-only frame guarantees, static zero-network CI checks, pipe ACLs & uninstall |
| [**Performance Report**](docs/architecture/PERFORMANCE_REPORT.md) | Frame-time latency breakdown, memory working sets & zero-GC telemetry |
| [**CV Evaluation**](docs/architecture/CV_EVALUATION.md) | Synthetic 3D SVD head-pose error across 125 orientations & landmark sensitivity |
| [**Architectural Decisions**](docs/architecture/DECISIONS.md) | Decision log (`ADR-001` through `ADR-026`) and OCR blur recovery testing |
| [**Dependencies & Notices**](docs/architecture/DEPENDENCIES.md) | Library selection rationale and [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md) |
| [**Code Signing & Security**](docs/governance/CODE_SIGNING_POLICY.md) | Signing status, artifact integrity & [`SECURITY.md`](SECURITY.md) reporting policy |
| [**Roadmap & Contributing**](ROADMAP.md) | Maintenance boundaries in [`ROADMAP.md`](ROADMAP.md) and guidelines in [`CONTRIBUTING.md`](CONTRIBUTING.md) |

---

## License

Released under the [MIT License](LICENSE). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for runtime library and ONNX model attributions.
