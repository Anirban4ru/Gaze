using System.Diagnostics;
using Gaze.Core;
using Gaze.Platform.Processes;
using Microsoft.Extensions.Logging;

namespace Gaze.Agent;

/// <summary>
/// Supervises the hidden GAZE.Vision.exe child process inside a KILL_ON_JOB_CLOSE Job Object,
/// tracks exponential restart backoff, and detects crashes and heartbeat stalls (§3.2, §3.6, §13.2).
/// </summary>
public sealed class VisionSupervisor : IAsyncDisposable
{
    private readonly string _visionExePath;
    private readonly string _pipeName;
    private readonly IClock _clock;
    private readonly ILogger<VisionSupervisor> _logger;
    private readonly string? _dataDir;
    private JobObjectSupervisor? _job;
    private Process? _process;
    private long _lastHeartbeatMs;
    private long _nextRestartAllowedMs;
    private int _consecutiveFailures;
    private bool _shouldRun;
    private bool _awaitingRestart;
    private bool _disposed;

    public const int HeartbeatTimeoutMs = 1500; // max(3 * 500ms, 1500ms) per §3.6

    public static string ResolveVisionExe(string baseDir)
    {
        string direct = Path.Combine(baseDir, "GAZE.Vision.exe");
        if (File.Exists(direct)) return direct;
        direct = Path.Combine(baseDir, "GAZE.VisionHost.exe");
        if (File.Exists(direct)) return direct;

        var dir = new DirectoryInfo(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string tfm = dir.Name;
        string cfg = dir.Parent?.Name ?? "Debug";
        string? srcRoot = dir.Parent?.Parent?.Parent?.Parent?.FullName;
        if (srcRoot != null)
        {
            string sibling = Path.Combine(srcRoot, "Gaze.VisionHost", "bin", cfg, tfm, "GAZE.Vision.exe");
            if (File.Exists(sibling)) return sibling;
            sibling = Path.Combine(srcRoot, "Gaze.VisionHost", "bin", cfg, tfm, "GAZE.VisionHost.exe");
            if (File.Exists(sibling)) return sibling;
        }
        return Path.Combine(baseDir, "GAZE.Vision.exe");
    }

    private static readonly Action<ILogger, int, string, Exception?> s_logSpawned =
        LoggerMessage.Define<int, string>(LogLevel.Information, new EventId(3001, nameof(StartWorker)),
            "Launched VisionHost PID {Pid} connecting to pipe {Pipe}");

    private static readonly Action<ILogger, int, int, Exception?> s_logDied =
        LoggerMessage.Define<int, int>(LogLevel.Warning, new EventId(3002, nameof(CheckHealth)),
            "VisionHost unhealthy or exited (failures={Failures}, backoffMs={BackoffMs})");

    public VisionSupervisor(
        string visionExePath,
        string pipeName,
        IClock clock,
        ILogger<VisionSupervisor> logger,
        string? dataDir = null)
    {
        _visionExePath = visionExePath;
        _pipeName = pipeName;
        _clock = clock;
        _logger = logger;
        _dataDir = dataDir;
    }

    public bool ShouldBeRunning => _shouldRun;
    public bool IsRunning => _process is { HasExited: false };

    public void RecordHeartbeat()
    {
        _lastHeartbeatMs = IClock.TicksToMs(_clock.MonotonicTicks);
        _consecutiveFailures = 0;
        _awaitingRestart = false;
    }

    public bool IsStalled()
    {
        if (!_shouldRun || _awaitingRestart) return false;
        long nowMs = IClock.TicksToMs(_clock.MonotonicTicks);
        return _lastHeartbeatMs > 0 && (nowMs - _lastHeartbeatMs) > HeartbeatTimeoutMs;
    }

    public void StartWorker()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _shouldRun = true;
        _awaitingRestart = false;
        if (IsRunning) return;
        if (!File.Exists(_visionExePath))
            throw new FileNotFoundException("VisionHost executable not found", _visionExePath);

        _job ??= new JobObjectSupervisor(maxProcessMemoryBytes: 768UL * 1024 * 1024);

        int myPid = Environment.ProcessId;
        string dataArg = string.IsNullOrWhiteSpace(_dataDir) ? "" : $" --data-dir \"{_dataDir}\"";
        var psi = new ProcessStartInfo
        {
            FileName = _visionExePath,
            Arguments = $"--parent-pid {myPid} --pipe \"{_pipeName}\"{dataArg}",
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

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start VisionHost process.");
        _job.AssignProcess(proc);
        _process?.Dispose();
        _process = proc;
        _lastHeartbeatMs = IClock.TicksToMs(_clock.MonotonicTicks);
        s_logSpawned(_logger, proc.Id, _pipeName, null);
    }

    public TimeSpan NextBackoffDelay()
    {
        double sec = Math.Min(30.0, Math.Pow(2, Math.Min(5, _consecutiveFailures)) * 0.5);
        return TimeSpan.FromSeconds(sec);
    }

    /// <summary>
    /// Returns false once per crash/stall episode, cleaning up hung process and scheduling bounded restart backoff.
    /// </summary>
    public bool CheckHealth()
    {
        if (!_shouldRun || _awaitingRestart) return true;

        bool exited = _process is null || _process.HasExited;
        bool stalled = !exited && IsStalled();
        if (!exited && !stalled)
            return true;

        if (stalled && _process != null)
        {
            try { _process.Kill(entireProcessTree: true); } catch { /* ignore */ }
        }

        int backoffMs = (int)NextBackoffDelay().TotalMilliseconds;
        _consecutiveFailures++;
        _awaitingRestart = true;
        _nextRestartAllowedMs = IClock.TicksToMs(_clock.MonotonicTicks) + backoffMs;
        s_logDied(_logger, _consecutiveFailures, backoffMs, null);
        return false;
    }

    public bool TryRestartIfDue()
    {
        if (!_shouldRun || !_awaitingRestart || IsRunning) return false;
        long nowMs = IClock.TicksToMs(_clock.MonotonicTicks);
        if (nowMs < _nextRestartAllowedMs) return false;

        try
        {
            StartWorker();
            return true;
        }
        catch (Exception ex)
        {
            int backoffMs = (int)NextBackoffDelay().TotalMilliseconds;
            _consecutiveFailures++;
            _nextRestartAllowedMs = nowMs + backoffMs;
            s_logDied(_logger, _consecutiveFailures, backoffMs, ex);
            return false;
        }
    }

    public async Task StopWorkerAsync()
    {
        _shouldRun = false;
        _awaitingRestart = false;
        var proc = _process;
        _process = null;
        if (proc != null)
        {
            try
            {
                if (!proc.HasExited)
                    await proc.WaitForExitAsync(new CancellationTokenSource(1500).Token).ConfigureAwait(false);
            }
            catch
            {
                try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await StopWorkerAsync().ConfigureAwait(false);
        _job?.Dispose();
    }
}
