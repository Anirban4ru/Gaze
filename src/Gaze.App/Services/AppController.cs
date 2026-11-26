using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Gaze.App.DesignSystem;
using Gaze.Core.Config;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaze.App.Services;

/// <summary>
/// Owns UI state, live named-pipe communication with GAZE Agent, settings persistence,
/// and theme synchronization across all pages (§3.1, §6.1-§6.3).
/// </summary>
public sealed class AppController : IAsyncDisposable
{
    private static readonly JsonSerializerOptions s_ipcJsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonSerializerOptions s_exportJsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly SettingsStore _store;
    private readonly string _pipeName;
    private readonly string? _dataDirOverride;
    private readonly string? _pipeSuffix;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _cts = new();

    private GazePipeClient? _client;
    private Task? _loopTask;
    private bool _disposed;

    public GazeSettings Settings { get; private set; }
    public CalibrationProfile? Calibration { get; private set; }
    public StatusMessage Status { get; private set; }
    public CalibrationProgressMessage? LatestCalibProgress { get; private set; }
    public CalibrationResultMessage? LatestCalibResult { get; private set; }
    public bool IsAgentConnected { get; private set; }
    public bool SettingsWereCorrupt { get; private set; }
    public string DataDirectory => _store.BaseDirectory;
    public string? PipeSuffix => _pipeSuffix;

    public event EventHandler? StateUpdated;
    public event EventHandler<CalibrationProgressMessage>? CalibrationProgressReceived;
    public event EventHandler<CalibrationResultMessage>? CalibrationResultReceived;
    public event EventHandler<UiEventMessage>? UiEventReceived;

    public AppController(string? dataDir = null, string? pipeSuffix = null)
    {
        _dataDirOverride = dataDir;
        _pipeSuffix = pipeSuffix;
        _logger = NullLogger.Instance;
        _store = new SettingsStore(NullLogger<SettingsStore>.Instance, dataDir);
        _pipeName = PipeNames.GetUiPipeName(string.IsNullOrWhiteSpace(pipeSuffix) ? null : pipeSuffix);

        var load = _store.LoadSettingsWithStatus();
        Settings = load.Settings;
        SettingsWereCorrupt = load.WasCorrupt;
        Calibration = _store.LoadCalibration();
        Status = BuildOfflineStatus();
    }

    public void StartPipeLoop()
    {
        if (_loopTask != null) return;
        _loopTask = Task.Run(() => ConnectionLoopAsync(_cts.Token), CancellationToken.None);
    }

    public async Task SendCommandAsync(string command, string? arg = null)
    {
        if (command == "EnableMonitoring")
        {
            Settings.Monitoring.Enabled = true;
            _store.SaveSettings(Settings);
        }
        else if (command == "DisableMonitoring")
        {
            Settings.Monitoring.Enabled = false;
            _store.SaveSettings(Settings);
        }

        if (_client is { IsConnected: true })
        {
            try
            {
                await _client.SendAsync(new UiCommandMessage { Command = command, Arg = arg }, _cts.Token)
                    .ConfigureAwait(false);
                return;
            }
            catch { /* fallback handled by loop */ }
        }

        if (!IsAgentConnected)
        {
            Status = BuildOfflineStatus();
            RaiseStateUpdatedOnUi();
        }
    }

    public async Task SaveAndPublishSettingsAsync()
    {
        _store.SaveSettings(Settings);
        ApplyThemeNow();

        if (_client is { IsConnected: true })
        {
            try
            {
                var elem = JsonSerializer.SerializeToElement(Settings, s_ipcJsonOpts);
                await _client.SendAsync(new UpdateConfigMessage { Config = elem }, _cts.Token)
                    .ConfigureAwait(false);
            }
            catch { /* Agent will pick up latest on reconnect/restart */ }
        }

        if (!IsAgentConnected)
            Status = BuildOfflineStatus();

        RaiseStateUpdatedOnUi();
    }

    public void ApplyThemeNow()
    {
        var app = Application.Current;
        if (app != null)
        {
            app.Dispatcher.Invoke(() => ThemeManager.ApplyTheme(app, Settings.System.Theme));
        }
    }

    public void LaunchBackgroundAgent()
    {
        if (IsAgentConnected) return;
        string agentExe = ResolveSiblingExe(AppContext.BaseDirectory, "Gaze.Agent", "GAZE.exe");
        if (!File.Exists(agentExe)) return;

        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(_pipeSuffix))
            args.Add($"--pipe-suffix \"{_pipeSuffix}\"");
        if (!string.IsNullOrWhiteSpace(_dataDirOverride))
            args.Add($"--data-dir \"{_dataDirOverride}\"");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = agentExe,
                Arguments = string.Join(" ", args),
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            string? dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            if (string.IsNullOrWhiteSpace(dotnetRoot))
            {
                string localDotnet10 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dotnet10");
                if (Directory.Exists(localDotnet10))
                {
                    dotnetRoot = localDotnet10;
                }
            }
            if (!string.IsNullOrWhiteSpace(dotnetRoot))
            {
                psi.Environment["DOTNET_ROOT"] = dotnetRoot;
                psi.EnvironmentVariables["DOTNET_ROOT"] = dotnetRoot;
            }
            Process.Start(psi);
        }
        catch { /* surface offline banner cleanly if launch fails */ }
    }

    public void ExportSettings(string destinationPath)
    {
        string json = JsonSerializer.Serialize(Settings, s_exportJsonOpts);
        File.WriteAllText(destinationPath, json);
    }

    public async Task DeleteAllDataAsync()
    {
        _store.DeleteAllData();
        Settings = new GazeSettings();
        Calibration = null;
        SettingsWereCorrupt = false;
        ApplyThemeNow();

        if (_client is { IsConnected: true })
        {
            try
            {
                await SendCommandAsync("DisableMonitoring").ConfigureAwait(false);
                var elem = JsonSerializer.SerializeToElement(Settings, s_ipcJsonOpts);
                await _client.SendAsync(new UpdateConfigMessage { Config = elem }, _cts.Token).ConfigureAwait(false);
            }
            catch { /* best effort */ }
        }

        Status = IsAgentConnected ? Status : BuildOfflineStatus();
        RaiseStateUpdatedOnUi();
    }

    private async Task ConnectionLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            GazePipeClient? cli = null;
            try
            {
                cli = new GazePipeClient(_pipeName, _logger);
                using var disconnectSig = new SemaphoreSlim(0, 1);

                await cli.ConnectAsync(
                    onMessage: msg =>
                    {
                        switch (msg)
                        {
                            case StatusMessage st:
                                Status = st;
                                IsAgentConnected = true;
                                if (!st.NeedsCalibration && Calibration is not { IsValid: true })
                                    Calibration = _store.LoadCalibration();
                                RaiseStateUpdatedOnUi();
                                break;

                            case CalibrationProgressMessage calProg:
                                LatestCalibProgress = calProg;
                                RaiseOnUi(() => CalibrationProgressReceived?.Invoke(this, calProg));
                                break;

                            case CalibrationResultMessage calRes:
                                LatestCalibResult = calRes;
                                if (calRes.Success)
                                    Calibration = _store.LoadCalibration();
                                RaiseOnUi(() => CalibrationResultReceived?.Invoke(this, calRes));
                                RaiseStateUpdatedOnUi();
                                break;

                            case UiEventMessage uiEvt:
                                RaiseOnUi(() => UiEventReceived?.Invoke(this, uiEvt));
                                break;
                        }
                        return Task.CompletedTask;
                    },
                    onDisconnected: () =>
                    {
                        IsAgentConnected = false;
                        Status = BuildOfflineStatus();
                        RaiseStateUpdatedOnUi();
                        try { disconnectSig.Release(); } catch { }
                    },
                    timeoutMs: 1200,
                    ct: ct).ConfigureAwait(false);

                _client = cli;
                IsAgentConnected = true;
                await cli.SendAsync(new SubscribeMessage(), ct).ConfigureAwait(false);
                await disconnectSig.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                IsAgentConnected = false;
                Status = BuildOfflineStatus();
                RaiseStateUpdatedOnUi();
            }
            finally
            {
                _client = null;
                if (cli != null)
                {
                    try { await cli.DisposeAsync().ConfigureAwait(false); } catch { }
                }
            }

            try { await Task.Delay(1500, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private StatusMessage BuildOfflineStatus() => new()
    {
        EngineState = Settings.Monitoring.Enabled ? "Offline" : "Disabled",
        TopReason = "None",
        Reasons = [],
        Camera = new CameraStatus
        {
            Name = string.IsNullOrEmpty(Settings.System.CameraId) ? "Default camera" : Settings.System.CameraId,
            State = "Released",
        },
        VisionMode = "Released",
        InferenceFps = 0,
        NeedsCalibration = Calibration is not { IsValid: true },
        Banners = SettingsWereCorrupt
            ? ["Your settings file was corrupted and restored to defaults."]
            : [],
    };

    public void ReloadLocalCalibration()
    {
        Calibration = _store.LoadCalibration();
        RaiseStateUpdatedOnUi();
    }

    public string CreateUniquePreviewRingName()
    {
        string baseName = PipeNames.GetPreviewRingName(string.IsNullOrWhiteSpace(_pipeSuffix) ? null : _pipeSuffix);
        return $"{baseName}_{Environment.ProcessId}";
    }

    private void RaiseStateUpdatedOnUi()
        => RaiseOnUi(() => StateUpdated?.Invoke(this, EventArgs.Empty));

    private static void RaiseOnUi(Action action)
    {
        var app = Application.Current;
        if (app?.Dispatcher != null)
        {
            _ = app.Dispatcher.InvokeAsync(action);
        }
    }

    private static string ResolveSiblingExe(string baseDir, string projectFolder, string exeName)
    {
        string direct = Path.Combine(baseDir, exeName);
        if (File.Exists(direct)) return direct;

        var dir = new DirectoryInfo(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string tfm = dir.Name;
        string cfg = dir.Parent?.Name ?? "Debug";
        string? srcRoot = dir.Parent?.Parent?.Parent?.Parent?.FullName;
        if (srcRoot != null)
        {
            string sibling = Path.Combine(srcRoot, projectFolder, "bin", cfg, tfm, exeName);
            if (File.Exists(sibling)) return sibling;
        }
        return direct;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_loopTask != null)
        {
            try { await _loopTask.ConfigureAwait(false); } catch { }
        }
        _cts.Dispose();
    }
}
