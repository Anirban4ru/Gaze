using System.Text.Json;
using System.Text.Json.Serialization;
using Gaze.Core.Observations;

namespace Gaze.Ipc.Messages;

/// <summary>
/// Base class for all IPC messages (protocolVersion = 1, Appendix B).
/// Polymorphic source-generated STJ serialization; unknown fields ignored.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(HelloMessage), "Hello")]
[JsonDerivedType(typeof(ObservationMessage), "Observation")]
[JsonDerivedType(typeof(HeartbeatMessage), "Heartbeat")]
[JsonDerivedType(typeof(FaultMessage), "Fault")]
[JsonDerivedType(typeof(CalibrationProgressMessage), "CalibrationProgress")]
[JsonDerivedType(typeof(CalibrationResultMessage), "CalibrationResult")]
[JsonDerivedType(typeof(SetModeMessage), "SetMode")]
[JsonDerivedType(typeof(SetConfigMessage), "SetConfig")]
[JsonDerivedType(typeof(StartCalibrationMessage), "StartCalibration")]
[JsonDerivedType(typeof(StopCalibrationMessage), "StopCalibration")]
[JsonDerivedType(typeof(StartPreviewMessage), "StartPreview")]
[JsonDerivedType(typeof(StopPreviewMessage), "StopPreview")]
[JsonDerivedType(typeof(SelectCameraMessage), "SelectCamera")]
[JsonDerivedType(typeof(ReleaseCameraMessage), "ReleaseCamera")]
[JsonDerivedType(typeof(ShutdownMessage), "Shutdown")]
[JsonDerivedType(typeof(GetStatusMessage), "GetStatus")]
[JsonDerivedType(typeof(SubscribeMessage), "Subscribe")]
[JsonDerivedType(typeof(UiCommandMessage), "Command")]
[JsonDerivedType(typeof(UpdateConfigMessage), "UpdateConfig")]
[JsonDerivedType(typeof(StatusMessage), "Status")]
[JsonDerivedType(typeof(UiEventMessage), "Event")]
public abstract class IpcMessage
{
    public int ProtocolVersion { get; init; } = 1;
}

// ─── Vision → Agent ──────────────────────────────────────────────────────────

public sealed class HelloMessage : IpcMessage
{
    public int Pid { get; init; }
    public string? ModelManifestHash { get; init; }
    public string[] Capabilities { get; init; } = [];
}

public sealed class ObservationMessage : IpcMessage
{
    public Observation? Observation { get; init; }
}

public sealed class HeartbeatMessage : IpcMessage
{
    public long Seq { get; init; }
    public long MonotonicTicks { get; init; }
    public CameraState CameraState { get; init; }
    public VisionMode Mode { get; init; }
    public int DroppedFrames { get; init; }
    public string? CameraName { get; init; }
}

public sealed class FaultMessage : IpcMessage
{
    public string Component { get; init; } = "";
    public string ErrorClass { get; init; } = "";
    public bool Recoverable { get; init; }
    public string? Detail { get; init; } // sanitized — never pixels
}

public sealed class CalibrationProgressMessage : IpcMessage
{
    public string StepId { get; init; } = "";
    public float Progress { get; init; }
    public string? StatusText { get; init; }
    public string? StepState { get; init; }
    public int GoodFrames { get; init; }
    public int TargetFrames { get; init; }
    public bool CanSkipStep { get; init; }
    public float Yaw { get; init; }
    public float Pitch { get; init; }
    public float Quality { get; init; }
    public int FaceCount { get; init; }
    public float FaceX { get; init; }
    public float FaceY { get; init; }
    public float FaceW { get; init; }
    public float FaceH { get; init; }
}

public sealed class CalibrationResultMessage : IpcMessage
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public float NeutralYaw { get; init; }
    public float NeutralPitch { get; init; }
    public float NeutralRoll { get; init; }
    public float YawMin { get; init; }
    public float YawMax { get; init; }
    public float PitchMin { get; init; }
    public float PitchMax { get; init; }
    public float SeatCx { get; init; }
    public float SeatCy { get; init; }
    public float SeatW { get; init; }
    public float SeatH { get; init; }
    public float FaceScaleMin { get; init; }
    public float FaceScaleMax { get; init; }
    public float BaseBrightness { get; init; }
    public float BaseSharpness { get; init; }
    public bool KeyboardCalibrated { get; init; } = true;
}

// ─── Agent → Vision ──────────────────────────────────────────────────────────

public sealed class SetModeMessage : IpcMessage
{
    public VisionMode Mode { get; init; }
}

public sealed class SetConfigMessage : IpcMessage
{
    public float SecondaryMinScore { get; init; } = 0.6f;
    public string DetectionRange { get; init; } = "medium";
    public string GazeMode { get; init; } = "off";
    public int FpsLimit { get; init; } = 15;
    public bool BatterySaver { get; init; }
    public bool ReloadCalibration { get; init; }
}

public sealed class StartCalibrationMessage : IpcMessage
{
    public string StepId { get; init; } = "";
}

public sealed class StopCalibrationMessage : IpcMessage;

public sealed class StartPreviewMessage : IpcMessage
{
    public string RingName { get; init; } = "";
    public int Width { get; init; } = 320;
    public int Height { get; init; } = 240;
    public int FpsCap { get; init; } = 10;
    public string Requester { get; init; } = "";
}

public sealed class StopPreviewMessage : IpcMessage;

public sealed class SelectCameraMessage : IpcMessage
{
    public string CameraId { get; init; } = "";
}

public sealed class ReleaseCameraMessage : IpcMessage;

public sealed class ShutdownMessage : IpcMessage;

// ─── UI → Agent ──────────────────────────────────────────────────────────────

public sealed class GetStatusMessage : IpcMessage;

public sealed class SubscribeMessage : IpcMessage;

public sealed class UiCommandMessage : IpcMessage
{
    public string Command { get; init; } = "";
    public string? Arg { get; init; }
}

public sealed class UpdateConfigMessage : IpcMessage
{
    public JsonElement Config { get; init; }
}

// ─── Agent → UI ──────────────────────────────────────────────────────────────

public sealed class StatusMessage : IpcMessage
{
    public string EngineState { get; init; } = "";
    public string TopReason { get; init; } = "";
    public string[] Reasons { get; init; } = [];
    public CameraStatus Camera { get; init; } = new();
    public string VisionMode { get; init; } = "";
    public float InferenceFps { get; init; }
    public bool NeedsCalibration { get; init; }
    public string[] Banners { get; init; } = [];
}

public sealed class CameraStatus
{
    public string Name { get; init; } = "";
    public string State { get; init; } = "";
}

public sealed class UiEventMessage : IpcMessage
{
    public string EventType { get; init; } = "";
    public string? Detail { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(IpcMessage))]
[JsonSerializable(typeof(HelloMessage))]
[JsonSerializable(typeof(ObservationMessage))]
[JsonSerializable(typeof(HeartbeatMessage))]
[JsonSerializable(typeof(FaultMessage))]
[JsonSerializable(typeof(CalibrationProgressMessage))]
[JsonSerializable(typeof(CalibrationResultMessage))]
[JsonSerializable(typeof(SetModeMessage))]
[JsonSerializable(typeof(SetConfigMessage))]
[JsonSerializable(typeof(StartCalibrationMessage))]
[JsonSerializable(typeof(StopCalibrationMessage))]
[JsonSerializable(typeof(StartPreviewMessage))]
[JsonSerializable(typeof(StopPreviewMessage))]
[JsonSerializable(typeof(SelectCameraMessage))]
[JsonSerializable(typeof(ReleaseCameraMessage))]
[JsonSerializable(typeof(ShutdownMessage))]
[JsonSerializable(typeof(GetStatusMessage))]
[JsonSerializable(typeof(SubscribeMessage))]
[JsonSerializable(typeof(UiCommandMessage))]
[JsonSerializable(typeof(UpdateConfigMessage))]
[JsonSerializable(typeof(StatusMessage))]
[JsonSerializable(typeof(UiEventMessage))]
public partial class GazeIpcJsonContext : JsonSerializerContext;
