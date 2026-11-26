using System.Security.Principal;

namespace Gaze.Platform.Processes;

/// <summary>
/// Enforces single-instance Agent per user session via named mutex (§3.7).
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex _mutex;
    private bool _disposed;

    public bool IsOwner { get; }

    public SingleInstanceGuard(string appName = "GAZE_Agent")
    {
        using var id = WindowsIdentity.GetCurrent();
        string sid = id.User?.Value ?? Environment.UserName;
        int session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        string mutexName = $@"Local\{appName}_{sid}_{session}";

        _mutex = new Mutex(initiallyOwned: true, name: mutexName, createdNew: out bool createdNew);
        IsOwner = createdNew;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (IsOwner)
        {
            try { _mutex.ReleaseMutex(); } catch { /* ignore if abandoned */ }
        }
        _mutex.Dispose();
    }
}
