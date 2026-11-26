using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Core.Privacy;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Gaze.Overlay;
using Gaze.Platform.Display;
using Gaze.Platform.Hotkeys;
using Gaze.Platform.Processes;
using Gaze.Platform.Shell;
using Microsoft.Extensions.Logging;

namespace Gaze.Agent;

/// <summary>
/// Orchestrates the STA Windows shell thread (tray, hotkeys, overlay, power/session/display hooks)
/// and the single-threaded event-driven privacy state machine loop (§3.3, §9, §12, §13).
/// </summary>
public sealed class EngineHost : IAsyncDisposable
{
    private const int HotkeyIdPrivacy = 1;
    private const int HotkeyIdEmergency = 2;

    private static readonly Guid s_guidConsoleDisplayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");
    private static readonly Guid s_guidAcDcPowerSource = new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

    private readonly IClock _clock;
    private readonly SettingsStore _settingsStore;
    private readonly GazeSettings _settings;
    private readonly SettingsLoadResult _loadResult;
    private CalibrationProfile? _calibration;
    private readonly VisionSupervisor _supervisor;
    private readonly GazePipeServer _visionServer;
    private readonly GazePipeServer _uiServer;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<EngineHost> _logger;
    private readonly string _appExePath;
    private readonly Action<bool> _setProtectedFlag;
    private readonly Action? _onShutdownRequested;
    private readonly bool _excludeFromCapture;

    private readonly PrivacyStateMachine _sm;
    private readonly Channel<(PrivacyEvent Event, TaskCompletionSource? Done)> _events =
        Channel.CreateUnbounded<(PrivacyEvent, TaskCompletionSource?)>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly List<string> _banners = new();

    private CancellationTokenSource? _runCts;
    private Thread? _shellThread;
    private AgentShellWindow? _shell;
    private GlobalHotkeyManager? _hotkeys;
    private TrayIconService? _tray;
    private OverlayManager? _overlay;
    private Task? _engineTask;

    private CameraState _lastCameraState = CameraState.Released;
    private VisionMode _lastVisionMode = VisionMode.Released;
    private VisionMode _desiredVisionMode = VisionMode.Released;
    private float _lastInferenceFps;
    private string _activeCameraName = "";
    private bool _isOnBattery;
    private bool _isPausedIndefinite;
    private string? _pendingCalibrationStep;
    private StartPreviewMessage? _pendingPreviewStart;
    private CancellationTokenSource? _onboardingOverlayTimeoutCts;
    private volatile bool _onboardingTestActive;
    private volatile bool _onboardingTestSawCover;
    private bool _disposed;

    private static readonly Action<ILogger, string, Exception?> s_logInfo =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(5001, nameof(EngineHost)), "{Message}");

    private static readonly Action<ILogger, string, Exception?> s_logWarn =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(5002, nameof(EngineHost)), "{Message}");

    private static readonly Action<ILogger, string, Exception?> s_logErr =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(5003, nameof(EngineHost)), "{Message}");

    public EngineHost(
        IClock clock,
        SettingsStore settingsStore,
        SettingsLoadResult loadResult,
        VisionSupervisor supervisor,
        GazePipeServer visionServer,
        GazePipeServer uiServer,
        ILoggerFactory loggerFactory,
        string appExePath,
        Action<bool> setProtectedFlag,
        Action? onShutdownRequested = null,
        bool excludeFromCapture = true)
    {
        _clock = clock;
        _settingsStore = settingsStore;
        _loadResult = loadResult;
        _settings = loadResult.Settings;
        _calibration = settingsStore.LoadCalibration();
        _supervisor = supervisor;
        _visionServer = visionServer;
        _uiServer = uiServer;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<EngineHost>();
        _appExePath = appExePath;
        _setProtectedFlag = setProtectedFlag;
        _onShutdownRequested = onShutdownRequested;
        _excludeFromCapture = excludeFromCapture;

        if (loadResult.WasCorrupt)
            _banners.Add("Your settings file was corrupted and restored to defaults. Review your preferences.");

        _sm = new PrivacyStateMachine(_clock, _settings, _calibration);
    }

    public PrivacyState CurrentState => _sm.CurrentState;
    public PrivacyReason CurrentReasons => _sm.CurrentReasons;
    public OverlayManager? Overlay => _overlay;

    public void Start(CancellationToken externalStopToken)
    {
        _runCts = CancellationTokenSource.CreateLinkedTokenSource(externalStopToken);

        using var shellReady = new ManualResetEventSlim(false);
        Exception? shellInitEx = null;

        _shellThread = new Thread(() =>
        {
            try
            {
                RunShellThread(shellReady, _runCts.Token);
            }
            catch (Exception ex)
            {
                shellInitEx = ex;
                shellReady.Set();
                s_logErr(_logger, $"Shell thread crashed: {ex.Message}", ex);
            }
        })
        {
            Name = "GAZE.ShellThread",
            IsBackground = false,
        };
        _shellThread.SetApartmentState(ApartmentState.STA);
        _shellThread.Start();

        shellReady.Wait(externalStopToken);
        if (shellInitEx != null)
            throw new InvalidOperationException("Failed to initialize GAZE shell thread.", shellInitEx);

        _engineTask = Task.Run(() => RunEngineLoopAsync(_runCts.Token), CancellationToken.None);

        if (_settings.Monitoring.Enabled)
            Enqueue(new EnableMonitoringCommand());
    }

    public void Enqueue(PrivacyEvent evt)
    {
        if (_disposed) return;
        _events.Writer.TryWrite((evt, null));
    }

    public Task EnqueueAndWaitAsync(PrivacyEvent evt)
    {
        if (_disposed) return Task.CompletedTask;
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_events.Writer.TryWrite((evt, tcs)))
            tcs.TrySetResult();
        return tcs.Task;
    }

    public void RequestShutdown()
    {
        _setProtectedFlag(false);
        _runCts?.Cancel();
        _onShutdownRequested?.Invoke();
    }

    public void HandleVisionMessage(IpcMessage msg)
        => _ = HandleVisionMessageAsync(msg);

    public async Task HandleVisionMessageAsync(IpcMessage msg)
    {
        switch (msg)
        {
            case HelloMessage:
                Enqueue(new VisionHealthChangedEvent(VisionHealth.Starting));
                await PushConfigAndModeToVisionAsync(reloadCalibration: true).ConfigureAwait(false);
                break;

            case HeartbeatMessage hb:
                _supervisor.RecordHeartbeat();
                var prevCamState = _lastCameraState;
                _lastCameraState = hb.CameraState;
                _lastVisionMode = hb.Mode;
                if (!string.IsNullOrWhiteSpace(hb.CameraName))
                    _activeCameraName = hb.CameraName;

                if (hb.CameraState != prevCamState && _desiredVisionMode != VisionMode.Released)
                {
                    if (hb.CameraState is CameraState.Denied or CameraState.Busy or CameraState.Lost)
                    {
                        var reason = hb.CameraState switch
                        {
                            CameraState.Denied => CameraUnavailableReason.Denied,
                            CameraState.Busy => CameraUnavailableReason.Busy,
                            _ => CameraUnavailableReason.Lost,
                        };
                        Enqueue(new VisionHealthChangedEvent(VisionHealth.Unavailable, reason));
                    }
                    else if (hb.CameraState is CameraState.Streaming or CameraState.Degraded)
                    {
                        Enqueue(new VisionHealthChangedEvent(VisionHealth.Ok));
                    }
                }
                break;

            case ObservationMessage { Observation: { } obs }:
                _supervisor.RecordHeartbeat();
                _lastCameraState = obs.CameraState;
                _lastVisionMode = obs.Mode;
                if (obs.InferenceMs > 0.1f)
                    _lastInferenceFps = MathF.Min(60f, 1000f / obs.InferenceMs);
                Enqueue(new ObservationEvent(obs));
                break;

            case FaultMessage fault:
                s_logWarn(_logger, $"VisionHost fault ({fault.Component}/{fault.ErrorClass}): {fault.Detail}", null);
                if (!fault.Recoverable)
                    Enqueue(new VisionHealthChangedEvent(VisionHealth.Unavailable, CameraUnavailableReason.InitFailure));
                break;

            case CalibrationProgressMessage calProg:
                await _uiServer.TrySendAsync(calProg).ConfigureAwait(false);
                break;

            case CalibrationResultMessage calRes:
                if (calRes.Success)
                {
                    _calibration = _settingsStore.LoadCalibration();
                    _sm.UpdateCalibration(_calibration);
                    _banners.RemoveAll(b => b.StartsWith("Camera changed:", StringComparison.Ordinal));
                }
                await _uiServer.TrySendAsync(calRes).ConfigureAwait(false);
                await _uiServer.TrySendAsync(BuildStatusMessage()).ConfigureAwait(false);
                break;
        }
    }

    public async Task HandleUiMessageAsync(IpcMessage msg)
    {
        switch (msg)
        {
            case GetStatusMessage:
            case SubscribeMessage:
                await _uiServer.TrySendAsync(BuildStatusMessage()).ConfigureAwait(false);
                break;

            case UiCommandMessage cmd:
                await HandleUiCommandAsync(cmd).ConfigureAwait(false);
                break;

            case UpdateConfigMessage upd:
                await ApplyUpdatedConfigAsync(upd.Config).ConfigureAwait(false);
                break;
        }
    }

    public StatusMessage BuildStatusMessage()
    {
        var reasonsList = new List<string>(4);
        var r = _sm.CurrentReasons;
        if (r.HasFlag(PrivacyReason.Manual)) reasonsList.Add(nameof(PrivacyReason.Manual));
        if (r.HasFlag(PrivacyReason.SecondaryPerson)) reasonsList.Add(nameof(PrivacyReason.SecondaryPerson));
        if (r.HasFlag(PrivacyReason.CameraUnavailable)) reasonsList.Add(nameof(PrivacyReason.CameraUnavailable));
        if (r.HasFlag(PrivacyReason.DetectionUnreliable)) reasonsList.Add(nameof(PrivacyReason.DetectionUnreliable));
        if (r.HasFlag(PrivacyReason.Absent)) reasonsList.Add(nameof(PrivacyReason.Absent));
        if (r.HasFlag(PrivacyReason.LookAway)) reasonsList.Add(nameof(PrivacyReason.LookAway));

        return new StatusMessage
        {
            EngineState = _sm.CurrentState.ToString(),
            TopReason = r.TopReason().ToString(),
            Reasons = reasonsList.ToArray(),
            Camera = new CameraStatus
            {
                Name = string.IsNullOrEmpty(_activeCameraName) ? "Default camera" : _activeCameraName,
                State = _lastCameraState.ToString(),
            },
            VisionMode = _lastVisionMode.ToString(),
            InferenceFps = _lastInferenceFps,
            NeedsCalibration = _calibration is not { IsValid: true },
            Banners = _banners.ToArray(),
        };
    }

    public Action<bool>? OnShowUiRequested { get; set; }
    public Action? OnReopenWizardRequested { get; set; }

    public void LaunchUi(bool openSettings)
    {
        if (OnShowUiRequested != null)
        {
            OnShowUiRequested.Invoke(openSettings);
            return;
        }

        if (!File.Exists(_appExePath))
        {
            s_logWarn(_logger, $"UI executable not found at {_appExePath}", null);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _appExePath,
                Arguments = openSettings ? "--settings" : "",
                UseShellExecute = false,
            });
        }
        catch (Exception ex)
        {
            s_logWarn(_logger, $"Could not launch GAZE UI: {ex.Message}", null);
        }
    }

    private void RunShellThread(ManualResetEventSlim shellReady, CancellationToken ct)
    {
        _shell = new AgentShellWindow();
        _hotkeys = new GlobalHotkeyManager(_shell.Handle);
        _tray = new TrayIconService(_shell.Handle, AgentShellWindow.WmTrayCallback);

        var overlayLogger = _loggerFactory.CreateLogger<OverlayManager>();
        _overlay = new OverlayManager(
            new Win32MonitorProvider(),
            _settings,
            _shell.PostToShellThread,
            overlayLogger,
            _excludeFromCapture);

        _overlay.OverlayFault += kind => Enqueue(new OverlayFaultEvent(kind));
        _overlay.InitializeOnShellThread(onRevealCompleted: () => Enqueue(new RevealCompletedEvent()));

        RegisterHotkeysOnShell();

        _shell.HotkeyPressed += id =>
        {
            if (id == HotkeyIdEmergency)
            {
                Enqueue(new EmergencyRevealCommand());
            }
            else if (id == HotkeyIdPrivacy)
            {
                ToggleManualPrivacy();
            }
        };

        _shell.DisplayChanged += () =>
        {
            _overlay.OnDisplayChanged();
            Enqueue(new DisplayConfigChangedEvent());
        };

        _shell.SessionChanged += evtCode =>
        {
            const uint WTS_SESSION_LOCK = 0x7;
            const uint WTS_SESSION_UNLOCK = 0x8;
            if (evtCode == WTS_SESSION_LOCK) Enqueue(new SessionLockedEvent());
            else if (evtCode == WTS_SESSION_UNLOCK) Enqueue(new SessionUnlockedEvent());
        };

        _shell.PowerBroadcast += OnPowerBroadcast;
        _shell.TaskbarCreated += () => _tray.EnsureAdded();
        _shell.ThemeSettingChanged += () => _tray.RefreshTheme();
        _shell.TrayEvent += OnTrayMouseEvent;

        UpdateTrayOnShell(_sm.CurrentState, _sm.CurrentReasons.TopReason());
        shellReady.Set();

        _shell.RunMessageLoop(ct);

        _overlay.Dispose();
        _tray.Dispose();
        _hotkeys.Dispose();
        _shell.Dispose();
    }

    private void RegisterHotkeysOnShell()
    {
        if (_hotkeys == null) return;
        _banners.RemoveAll(b => b.StartsWith("Hotkey conflict:", StringComparison.Ordinal));

        var privRes = _hotkeys.Register(HotkeyIdPrivacy, _settings.System.PrivacyHotkey);
        if (!privRes.Success && privRes.ConflictMessage != null)
        {
            s_logWarn(_logger, privRes.ConflictMessage, null);
            _banners.Add($"Hotkey conflict: {privRes.ConflictMessage}");
        }

        var emRes = _hotkeys.Register(HotkeyIdEmergency, _settings.System.EmergencyHotkey);
        if (!emRes.Success && emRes.ConflictMessage != null)
        {
            s_logWarn(_logger, emRes.ConflictMessage, null);
            _banners.Add($"Hotkey conflict: {emRes.ConflictMessage}");
        }
    }

    private void OnPowerBroadcast(uint wParam, nint lParam)
    {
        const uint PBT_APMSUSPEND = 0x4;
        const uint PBT_APMRESUMESUSPEND = 0x7;
        const uint PBT_APMRESUMEAUTOMATIC = 0x12;
        const uint PBT_POWERSETTINGCHANGE = 0x8013;

        switch (wParam)
        {
            case PBT_APMSUSPEND:
                Enqueue(new SuspendEvent());
                break;

            case PBT_APMRESUMESUSPEND:
            case PBT_APMRESUMEAUTOMATIC:
                Enqueue(new ResumeFromSuspendEvent());
                break;

            case PBT_POWERSETTINGCHANGE when lParam != 0:
                Guid setting = Marshal.PtrToStructure<Guid>(lParam);
                byte data = Marshal.ReadByte(lParam, 20);
                if (setting == s_guidConsoleDisplayState)
                    Enqueue(data == 0 ? new DisplayOffEvent() : new DisplayOnEvent());
                else if (setting == s_guidAcDcPowerSource)
                {
                    bool onBattery = data != 0;
                    _isOnBattery = onBattery;
                    Enqueue(new PowerSourceChangedEvent(onBattery));
                    _ = PushConfigToVisionAsync(reloadCalibration: false);
                }
                break;
        }
    }

    private void OnTrayMouseEvent(uint lParamMsg)
    {
        const uint WM_LBUTTONUP = 0x0202;
        const uint WM_LBUTTONDBLCLK = 0x0203;
        const uint WM_RBUTTONUP = 0x0205;
        const uint WM_CONTEXTMENU = 0x007B;
        const uint NIN_SELECT = 0x0400;

        if (lParamMsg is WM_LBUTTONUP or WM_LBUTTONDBLCLK or NIN_SELECT)
        {
            if (!_settings.System.OnboardingCompleted && OnReopenWizardRequested != null)
                OnReopenWizardRequested.Invoke();
            else
                LaunchUi(openSettings: false);
            return;
        }

        if (lParamMsg is WM_RBUTTONUP or WM_CONTEXTMENU && _tray != null)
        {
            var state = _sm.CurrentState;
            bool isPriv = state is PrivacyState.ManualPrivacy or PrivacyState.PrivacyActive or PrivacyState.SecondaryPersonDetected;
            bool isPaused = state == PrivacyState.Paused;
            uint cmd = _tray.ShowContextMenu(
                FormatStatusLine(state, _sm.CurrentReasons.TopReason()),
                _settings.Monitoring.Enabled,
                isPaused,
                isPriv,
                _settings.System.PrivacyHotkey);

            HandleTrayMenuCommand(cmd);
        }
    }

    private void HandleTrayMenuCommand(uint cmd)
    {
        switch (cmd)
        {
            case TrayIconService.CmdPrivacyNow:
                ToggleManualPrivacy();
                break;

            case TrayIconService.CmdPause5m:
                _isPausedIndefinite = false;
                Enqueue(new PauseCommand(TimeSpan.FromMinutes(5)));
                break;

            case TrayIconService.CmdPause15m:
                _isPausedIndefinite = false;
                Enqueue(new PauseCommand(TimeSpan.FromMinutes(15)));
                break;

            case TrayIconService.CmdPause1h:
                _isPausedIndefinite = false;
                Enqueue(new PauseCommand(TimeSpan.FromHours(1)));
                break;

            case TrayIconService.CmdPauseIndef:
                _isPausedIndefinite = true;
                Enqueue(new PauseCommand(null));
                break;

            case TrayIconService.CmdResume:
                _isPausedIndefinite = false;
                Enqueue(new ResumeCommand());
                break;

            case TrayIconService.CmdToggleEnable:
                if (!_settings.System.OnboardingCompleted)
                {
                    if (OnReopenWizardRequested != null)
                        OnReopenWizardRequested.Invoke();
                    else
                        LaunchUi(openSettings: false);
                    break;
                }
                if (_settings.Monitoring.Enabled)
                {
                    _settings.Monitoring.Enabled = false;
                    _settingsStore.SaveSettings(_settings);
                    Enqueue(new DisableMonitoringCommand());
                }
                else
                {
                    _settings.Monitoring.Enabled = true;
                    _settingsStore.SaveSettings(_settings);
                    Enqueue(new EnableMonitoringCommand());
                }
                break;

            case TrayIconService.CmdOpenGaze:
                if (!_settings.System.OnboardingCompleted && OnReopenWizardRequested != null)
                    OnReopenWizardRequested.Invoke();
                else
                    LaunchUi(openSettings: false);
                break;

            case TrayIconService.CmdSettings:
                LaunchUi(openSettings: true);
                break;

            case TrayIconService.CmdExit:
                RequestShutdown();
                break;
        }
    }

    private async Task HandleUiCommandAsync(UiCommandMessage cmd)
    {
        switch (cmd.Command)
        {
            case "Show":
                LaunchUi(openSettings: false);
                break;

            case "ShowSettings":
                LaunchUi(openSettings: true);
                break;

            case "ManualPrivacyOn":
                await EnqueueAndWaitAsync(new ManualPrivacyOnCommand()).ConfigureAwait(false);
                break;

            case "ManualPrivacyOff":
                await EnqueueAndWaitAsync(new ManualPrivacyOffCommand()).ConfigureAwait(false);
                break;

            case "ToggleManualPrivacy":
                await EnqueueAndWaitAsync(_sm.CurrentState == PrivacyState.ManualPrivacy
                    ? new ManualPrivacyOffCommand()
                    : new ManualPrivacyOnCommand()).ConfigureAwait(false);
                break;

            case "EmergencyReveal":
                await EnqueueAndWaitAsync(new EmergencyRevealCommand()).ConfigureAwait(false);
                break;

            case "EnableMonitoring":
                _settings.Monitoring.Enabled = true;
                _settingsStore.SaveSettings(_settings);
                await EnqueueAndWaitAsync(new EnableMonitoringCommand()).ConfigureAwait(false);
                break;

            case "DisableMonitoring":
                _settings.Monitoring.Enabled = false;
                _settingsStore.SaveSettings(_settings);
                await EnqueueAndWaitAsync(new DisableMonitoringCommand()).ConfigureAwait(false);
                break;

            case "Pause":
                if (int.TryParse(cmd.Arg, out int mins) && mins > 0)
                {
                    _isPausedIndefinite = false;
                    await EnqueueAndWaitAsync(new PauseCommand(TimeSpan.FromMinutes(mins))).ConfigureAwait(false);
                }
                else
                {
                    _isPausedIndefinite = true;
                    await EnqueueAndWaitAsync(new PauseCommand(null)).ConfigureAwait(false);
                }
                break;

            case "Resume":
                _isPausedIndefinite = false;
                await EnqueueAndWaitAsync(new ResumeCommand()).ConfigureAwait(false);
                break;

            case "ReloadCalibration":
                _calibration = _settingsStore.LoadCalibration();
                _sm.UpdateCalibration(_calibration);
                _banners.RemoveAll(b => b.StartsWith("Camera changed:", StringComparison.Ordinal));
                await PushConfigToVisionAsync(reloadCalibration: true).ConfigureAwait(false);
                break;

            case "ClearCalibration":
                _settingsStore.DeleteCalibration();
                _calibration = null;
                _sm.UpdateCalibration(null);
                await PushConfigToVisionAsync(reloadCalibration: true).ConfigureAwait(false);
                break;

            case "StartCalibration":
                _pendingCalibrationStep = string.IsNullOrWhiteSpace(cmd.Arg) ? "Position" : cmd.Arg;
                TryStartVisionWorker();
                if (_visionServer.IsClientConnected)
                    await _visionServer.TrySendAsync(new StartCalibrationMessage { StepId = _pendingCalibrationStep }).ConfigureAwait(false);
                break;

            case "StopCalibration":
                _pendingCalibrationStep = null;
                if (_visionServer.IsClientConnected)
                    await _visionServer.TrySendAsync(new StopCalibrationMessage()).ConfigureAwait(false);
                break;

            case "TestOnboardingOverlay":
                await StartSafeOnboardingOverlayTestAsync().ConfigureAwait(false);
                break;

            case "CancelOnboardingTest":
                if (_onboardingTestActive)
                {
                    _onboardingTestActive = false;
                    _onboardingOverlayTimeoutCts?.Cancel();
                    await EnqueueAndWaitAsync(new DisableMonitoringCommand()).ConfigureAwait(false);
                }
                break;

            case "StartPreview":
                _pendingPreviewStart = new StartPreviewMessage
                {
                    RingName = string.IsNullOrWhiteSpace(cmd.Arg) ? PipeNames.GetPreviewRingName() : cmd.Arg,
                    Width = 320,
                    Height = 240,
                    FpsCap = 30,
                    Requester = "UI",
                };
                TryStartVisionWorker();
                if (_visionServer.IsClientConnected)
                    await _visionServer.TrySendAsync(_pendingPreviewStart).ConfigureAwait(false);
                break;

            case "StopPreview":
                _pendingPreviewStart = null;
                if (_visionServer.IsClientConnected)
                    await _visionServer.TrySendAsync(new StopPreviewMessage()).ConfigureAwait(false);
                break;

            case "Shutdown":
            case "Exit":
                RequestShutdown();
                break;
        }

        await _uiServer.TrySendAsync(BuildStatusMessage()).ConfigureAwait(false);
    }

    private void ToggleManualPrivacy()
    {
        if (_sm.CurrentState == PrivacyState.ManualPrivacy)
            Enqueue(new ManualPrivacyOffCommand());
        else
            Enqueue(new ManualPrivacyOnCommand());
    }

    private static readonly JsonSerializerOptions s_configDeserializeOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private async Task ApplyUpdatedConfigAsync(JsonElement json)
    {
        try
        {
            var next = json.Deserialize<GazeSettings>(s_configDeserializeOpts);
            if (next == null) return;

            bool hotkeysChanged =
                !string.Equals(next.System.PrivacyHotkey, _settings.System.PrivacyHotkey, StringComparison.Ordinal) ||
                !string.Equals(next.System.EmergencyHotkey, _settings.System.EmergencyHotkey, StringComparison.Ordinal);

            bool cameraChanged = !string.Equals(next.System.CameraId, _settings.System.CameraId, StringComparison.OrdinalIgnoreCase);
            bool monitoringToggled = next.Monitoring.Enabled != _settings.Monitoring.Enabled;

            CopySettings(next, _settings);
            _settingsStore.SaveSettings(_settings);

            _shell?.PostToShellThread(() =>
            {
                if (hotkeysChanged)
                    RegisterHotkeysOnShell();
                _overlay?.UpdateSettings(_settings);
            });

            Enqueue(new ConfigChangedEvent());
            if (monitoringToggled)
            {
                Enqueue(_settings.Monitoring.Enabled
                    ? new EnableMonitoringCommand()
                    : new DisableMonitoringCommand());
            }

            if (cameraChanged && _calibration is { IsValid: true } &&
                !string.IsNullOrEmpty(_calibration.CameraId) &&
                !string.IsNullOrEmpty(_settings.System.CameraId) &&
                !string.Equals(_settings.System.CameraId, _calibration.CameraId, StringComparison.OrdinalIgnoreCase))
            {
                _banners.RemoveAll(b => b.StartsWith("Camera changed:", StringComparison.Ordinal));
                _banners.Add("Camera changed: your saved posture calibration used a different camera. Recalibration recommended.");
                Enqueue(new CalibrationInvalidatedEvent());
            }

            if (_visionServer.IsClientConnected)
            {
                await PushConfigToVisionAsync(reloadCalibration: false).ConfigureAwait(false);
                if (cameraChanged)
                    await _visionServer.TrySendAsync(new SelectCameraMessage { CameraId = _settings.System.CameraId ?? "" }).ConfigureAwait(false);
            }

            await _uiServer.TrySendAsync(BuildStatusMessage()).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            s_logWarn(_logger, $"Rejected invalid UpdateConfig payload: {ex.Message}", null);
        }
    }

    private async Task RunEngineLoopAsync(CancellationToken ct)
    {
        using var tickTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        Task<bool>? tickTask = null;
        Task<bool> readTask = _events.Reader.WaitToReadAsync(ct).AsTask();

        try
        {
            while (!ct.IsCancellationRequested)
            {
                bool shouldTick = ShouldRunPeriodicTick(_sm.CurrentState, _isPausedIndefinite);
                if (shouldTick && tickTask == null)
                    tickTask = tickTimer.WaitForNextTickAsync(ct).AsTask();
                else if (!shouldTick)
                    tickTask = null;

                Task completed = tickTask != null
                    ? await Task.WhenAny(readTask, tickTask).ConfigureAwait(false)
                    : readTask;

                if (completed == tickTask)
                {
                    _ = await tickTask.ConfigureAwait(false);
                    tickTask = null;

                    if (_settings.Monitoring.Enabled && _supervisor.ShouldBeRunning)
                    {
                        if (!_supervisor.CheckHealth())
                        {
                            await ExecuteEffectsAsync(_sm.Process(
                                new VisionHealthChangedEvent(VisionHealth.Stalled))).ConfigureAwait(false);
                        }
                        else if (!_supervisor.IsRunning && _supervisor.TryRestartIfDue())
                        {
                            s_logInfo(_logger, "Restarted VisionHost after bounded backoff", null);
                        }
                    }

                    await ExecuteEffectsAsync(_sm.Process(new TickEvent(_clock.MonotonicTicks))).ConfigureAwait(false);
                    await CheckOnboardingTestProgressAsync().ConfigureAwait(false);
                }

                if (completed == readTask || _events.Reader.TryPeek(out _))
                {
                    while (_events.Reader.TryRead(out var item))
                    {
                        try
                        {
                            var effects = _sm.Process(item.Event);
                            await ExecuteEffectsAsync(effects).ConfigureAwait(false);
                            await CheckOnboardingTestProgressAsync().ConfigureAwait(false);
                            item.Done?.TrySetResult();
                        }
                        catch (Exception ex)
                        {
                            item.Done?.TrySetException(ex);
                            throw;
                        }
                    }
                    readTask = _events.Reader.WaitToReadAsync(ct).AsTask();
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static bool ShouldRunPeriodicTick(PrivacyState state, bool pausedIndefinite) => state switch
    {
        PrivacyState.Disabled => false,
        PrivacyState.ManualPrivacy => false,
        PrivacyState.Suspended => false,
        PrivacyState.Paused => !pausedIndefinite,
        _ => true,
    };

    private async Task ExecuteEffectsAsync(IReadOnlyList<PrivacyEffect> effects)
    {
        foreach (var eff in effects)
        {
            switch (eff)
            {
                case ShowCoverEffect show:
                    _setProtectedFlag(true);
                    await InvokeOnShellAsync(() =>
                    {
                        _overlay?.ShowCover(show.Reason);
                    }).ConfigureAwait(false);
                    Enqueue(new CoverShownEvent());
                    break;

                case BeginRevealEffect:
                    _shell?.PostToShellThread(() => _overlay?.BeginReveal());
                    break;

                case AbortRevealEffect:
                    _shell?.PostToShellThread(() => _overlay?.AbortReveal());
                    break;

                case HideOverlayEffect hide:
                    _setProtectedFlag(false);
                    _shell?.PostToShellThread(() => _overlay?.HideImmediate(hide.Animated));
                    break;

                case UpdateOverlayMessageEffect msg:
                    _shell?.PostToShellThread(() => _overlay?.UpdateMessage(msg.Reason));
                    break;

                case UpdateTrayEffect tray:
                    _shell?.PostToShellThread(() => UpdateTrayOnShell(tray.State, tray.TopReason));
                    break;

                case UpdateUiEffect:
                    await _uiServer.TrySendAsync(BuildStatusMessage()).ConfigureAwait(false);
                    break;

                case SetVisionModeEffect mode:
                    _lastVisionMode = mode.Mode;
                    _desiredVisionMode = mode.Mode;
                    await _visionServer.TrySendAsync(new SetModeMessage { Mode = mode.Mode }).ConfigureAwait(false);
                    break;

                case StartVisionEffect:
                    TryStartVisionWorker();
                    break;

                case StopVisionEffect:
                    _desiredVisionMode = VisionMode.Released;
                    await _visionServer.TrySendAsync(new ShutdownMessage()).ConfigureAwait(false);
                    await _supervisor.StopWorkerAsync().ConfigureAwait(false);
                    _lastCameraState = CameraState.Released;
                    _lastVisionMode = VisionMode.Released;
                    break;

                case RetryCameraEffect:
                    if (_supervisor.IsRunning && _visionServer.IsClientConnected)
                    {
                        await _visionServer.TrySendAsync(new SelectCameraMessage { CameraId = _settings.System.CameraId ?? "" }).ConfigureAwait(false);
                        if (_desiredVisionMode != VisionMode.Released)
                            await _visionServer.TrySendAsync(new SetModeMessage { Mode = _desiredVisionMode }).ConfigureAwait(false);
                    }
                    else
                    {
                        TryStartVisionWorker();
                    }
                    break;

                case LogEffect log:
                    LogFromStateMachine(log);
                    break;

                case LockWorkstationEffect lockEff:
                    s_logWarn(_logger, $"Fail-safe workstation lock triggered: {lockEff.Reason}", null);
                    WorkstationLock.TryLockWorkstation();
                    break;
            }
        }
    }

    private async Task PushConfigAndModeToVisionAsync(bool reloadCalibration)
    {
        await PushConfigToVisionAsync(reloadCalibration).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(_settings.System.CameraId))
            await _visionServer.TrySendAsync(new SelectCameraMessage { CameraId = _settings.System.CameraId }).ConfigureAwait(false);
        if (_desiredVisionMode != VisionMode.Released)
            await _visionServer.TrySendAsync(new SetModeMessage { Mode = _desiredVisionMode }).ConfigureAwait(false);
        if (_pendingPreviewStart != null)
            await _visionServer.TrySendAsync(_pendingPreviewStart).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(_pendingCalibrationStep))
            await _visionServer.TrySendAsync(new StartCalibrationMessage { StepId = _pendingCalibrationStep }).ConfigureAwait(false);
    }

    private async Task StartSafeOnboardingOverlayTestAsync()
    {
        _onboardingOverlayTimeoutCts?.Cancel();
        _onboardingOverlayTimeoutCts?.Dispose();
        var cts = new CancellationTokenSource();
        _onboardingOverlayTimeoutCts = cts;

        _calibration = _settingsStore.LoadCalibration();
        _sm.UpdateCalibration(_calibration);
        _onboardingTestActive = true;
        _onboardingTestSawCover = false;

        if (_calibration is { IsValid: true })
        {
            await EnqueueAndWaitAsync(new EnableMonitoringCommand()).ConfigureAwait(false);
        }
        else
        {
            await EnqueueAndWaitAsync(new ManualPrivacyOnCommand()).ConfigureAwait(false);
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(10000, cts.Token).ConfigureAwait(false);
                if (!cts.IsCancellationRequested && _onboardingTestActive)
                {
                    _onboardingTestActive = false;
                    await EnqueueAndWaitAsync(new ManualPrivacyOffCommand()).ConfigureAwait(false);
                    await EnqueueAndWaitAsync(new DisableMonitoringCommand()).ConfigureAwait(false);
                    await _uiServer.TrySendAsync(new UiEventMessage
                    {
                        EventType = "OnboardingTestState",
                        Detail = "TimeoutCleared",
                    }, CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);
    }

    private async Task CheckOnboardingTestProgressAsync()
    {
        if (!_onboardingTestActive) return;

        var st = _sm.CurrentState;
        if (!_onboardingTestSawCover && st is PrivacyState.PrivacyActive or PrivacyState.ManualPrivacy)
        {
            _onboardingTestSawCover = true;
            await _uiServer.TrySendAsync(new UiEventMessage
            {
                EventType = "OnboardingTestState",
                Detail = "Covered",
            }).ConfigureAwait(false);
        }
        else if (_onboardingTestSawCover && st == PrivacyState.UserPresent)
        {
            _onboardingTestActive = false;
            _onboardingOverlayTimeoutCts?.Cancel();
            Enqueue(new DisableMonitoringCommand());
            await _uiServer.TrySendAsync(new UiEventMessage
            {
                EventType = "OnboardingTestState",
                Detail = "Revealed",
            }).ConfigureAwait(false);
        }
        else if (st == PrivacyState.Paused)
        {
            _onboardingTestActive = false;
            _onboardingOverlayTimeoutCts?.Cancel();
            Enqueue(new DisableMonitoringCommand());
            await _uiServer.TrySendAsync(new UiEventMessage
            {
                EventType = "OnboardingTestState",
                Detail = "EmergencyCleared",
            }).ConfigureAwait(false);
        }
    }

    private async Task PushConfigToVisionAsync(bool reloadCalibration)
    {
        if (!_visionServer.IsClientConnected) return;
        bool batterySaver = _settings.Performance.BatterySaver switch
        {
            BatterySaverMode.Always => true,
            BatterySaverMode.Auto => _isOnBattery,
            _ => false,
        };
        await _visionServer.TrySendAsync(new SetConfigMessage
        {
            SecondaryMinScore = _settings.Sensitivity.Secondary.MinScore,
            DetectionRange = _settings.Sensitivity.Secondary.DetectionRange.ToString().ToLowerInvariant(),
            GazeMode = _settings.Protection.GazeMode.ToString().ToLowerInvariant(),
            FpsLimit = _settings.Performance.DetectionFrequency switch
            {
                DetectionFrequency.Low => 8,
                DetectionFrequency.Medium => 14,
                DetectionFrequency.High => 30,
                _ => 24,
            },
            BatterySaver = batterySaver,
            ReloadCalibration = reloadCalibration,
        }).ConfigureAwait(false);
    }

    private void TryStartVisionWorker()
    {
        if (_visionServer.IsClientConnected)
            return;
        try
        {
            if (!_supervisor.IsRunning)
                _supervisor.StartWorker();
        }
        catch (Exception ex)
        {
            s_logWarn(_logger, $"Unable to start VisionHost: {ex.Message}", null);
            Enqueue(new VisionHealthChangedEvent(VisionHealth.Unavailable, CameraUnavailableReason.InitFailure));
        }
    }

    private Task InvokeOnShellAsync(Action action)
    {
        if (_shell == null) return Task.CompletedTask;
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _shell.PostToShellThread(() =>
        {
            try
            {
                action();
                tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        return tcs.Task;
    }

    private void UpdateTrayOnShell(PrivacyState state, PrivacyReason topReason)
    {
        if (_tray == null) return;
        if (!_settings.System.OnboardingCompleted)
        {
            _tray.Update(TrayVisualState.Disabled, "GAZE — Setup not finished");
            return;
        }

        var visual = state switch
        {
            PrivacyState.Disabled => TrayVisualState.Disabled,
            PrivacyState.Paused or PrivacyState.Suspended => TrayVisualState.Paused,
            PrivacyState.ManualPrivacy or PrivacyState.PrivacyActive or PrivacyState.SecondaryPersonDetected or PrivacyState.ReturningConfirming or PrivacyState.ReturningRevealing => TrayVisualState.PrivacyActive,
            PrivacyState.CameraUnavailable or PrivacyState.DetectionUnreliable => TrayVisualState.Error,
            PrivacyState.UserLookingAway or PrivacyState.UserAbsent => TrayVisualState.Attention,
            _ => TrayVisualState.Normal,
        };
        _tray.Update(visual, FormatStatusLine(state, topReason));
    }

    private static string FormatStatusLine(PrivacyState state, PrivacyReason topReason) => state switch
    {
        PrivacyState.Disabled => "GAZE — Protection is off",
        PrivacyState.Paused => "GAZE — Paused",
        PrivacyState.Suspended => "GAZE — Suspended",
        PrivacyState.ManualPrivacy => "GAZE — Privacy mode active",
        PrivacyState.PrivacyActive => $"GAZE — {topReason.ToDescriptiveMessage()}",
        PrivacyState.SecondaryPersonDetected => "GAZE — Someone else nearby",
        PrivacyState.CameraUnavailable => "GAZE — Camera unavailable",
        PrivacyState.DetectionUnreliable => "GAZE — Checking camera view",
        PrivacyState.Initializing => "GAZE — Starting camera…",
        PrivacyState.UserPresent => "GAZE — Monitoring (protected)",
        _ => "GAZE — Active",
    };

    private void LogFromStateMachine(LogEffect log)
    {
        switch (log.Severity)
        {
            case LogSeverity.Error: s_logErr(_logger, log.Message, null); break;
            case LogSeverity.Warning: s_logWarn(_logger, log.Message, null); break;
            default: s_logInfo(_logger, log.Message, null); break;
        }
    }

    private static void CopySettings(GazeSettings src, GazeSettings dst)
    {
        dst.SchemaVersion = src.SchemaVersion;
        dst.Monitoring = src.Monitoring;
        dst.Protection = src.Protection;
        dst.Sensitivity = src.Sensitivity;
        dst.Overlay = src.Overlay;
        dst.Performance = src.Performance;
        dst.System = src.System;
        dst.FailSafe = src.FailSafe;
        dst.IgnoreZones = src.IgnoreZones;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _events.Writer.TryComplete();
        _runCts?.Cancel();

        if (_engineTask != null)
        {
            try { await _engineTask.ConfigureAwait(false); } catch { /* ignore */ }
        }

        _shellThread?.Join(timeout: TimeSpan.FromSeconds(3));
        _runCts?.Dispose();
    }
}
