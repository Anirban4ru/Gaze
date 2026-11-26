using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Gaze.Overlay;

/// <summary>
/// Keeps overlay windows topmost while active via debounced WinEventHook + 350 ms safety timer (§8.5).
/// Zero CPU when overlay is hidden.
/// </summary>
public sealed class ZOrderGuard : IDisposable
{
    private readonly Action _reassertTopmost;
    private readonly WINEVENTPROC _hookDelegate;
    private HWINEVENTHOOK _fgHook;
    private HWINEVENTHOOK _reorderHook;
    private System.Threading.Timer? _safetyTimer;
    private long _lastAssertMs;
    private bool _active;
    private bool _disposed;

    public ZOrderGuard(Action reassertTopmost)
    {
        _reassertTopmost = reassertTopmost;
        _hookDelegate = OnWinEvent;
    }

    public void Start()
    {
        if (_disposed || _active) return;
        _active = true;

        _fgHook = PInvoke.SetWinEventHook(
            PInvoke.EVENT_SYSTEM_FOREGROUND,
            PInvoke.EVENT_SYSTEM_FOREGROUND,
            HMODULE.Null,
            _hookDelegate,
            0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT);

        _reorderHook = PInvoke.SetWinEventHook(
            PInvoke.EVENT_OBJECT_REORDER,
            PInvoke.EVENT_OBJECT_REORDER,
            HMODULE.Null,
            _hookDelegate,
            0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT);

        _safetyTimer = new System.Threading.Timer(_ => TriggerDebounced(), null, 350, 350);
    }

    public void Stop()
    {
        if (!_active) return;
        _active = false;
        _safetyTimer?.Dispose();
        _safetyTimer = null;

        if (!_fgHook.IsNull) { PInvoke.UnhookWinEvent(_fgHook); _fgHook = default; }
        if (!_reorderHook.IsNull) { PInvoke.UnhookWinEvent(_reorderHook); _reorderHook = default; }
    }

    private void OnWinEvent(HWINEVENTHOOK hWinEventHook, uint @event, HWND hwnd, int idObject, int idChild, uint idEventThread, uint dwmsEventTime)
    {
        if (_active)
            TriggerDebounced();
    }

    private void TriggerDebounced()
    {
        long now = Environment.TickCount64;
        long prev = Interlocked.Read(ref _lastAssertMs);
        if (now - prev < 100) return; // debounce rapid reorder bursts
        Interlocked.Exchange(ref _lastAssertMs, now);
        _reassertTopmost();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        GC.KeepAlive(_hookDelegate);
    }
}
