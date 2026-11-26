using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Gaze.Platform.Shell;

/// <summary>
/// Dedicated hidden top-level STA message-pump window for Agent shell responsibilities (§3.3, §12):
/// hotkeys, tray notifications, WM_DISPLAYCHANGE, WM_POWERBROADCAST, WM_WTSSESSION_CHANGE,
/// and cross-thread fast-path invoke via PostMessage.
/// Note: Intentionally a top-level (not HWND_MESSAGE) window so Windows broadcasts reach it.
/// </summary>
public sealed unsafe class AgentShellWindow : IDisposable
{
    public const uint WmInvokeAction = 0x8001; // WM_APP + 1
    public const uint WmTrayCallback = 0x8002; // WM_APP + 2
    public const uint WmQuitShellLoop = 0x8003; // WM_APP + 3

    private readonly string _className;
    private readonly WNDPROC _wndProcDelegate;
    private readonly uint _taskbarCreatedMsg;
    private System.Collections.Concurrent.ConcurrentQueue<Action> _pendingActions = new();
    private HWND _hwnd;
    private nint _powerNotifyDisplay;
    private nint _powerNotifyAcDc;
    private bool _disposed;

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSRegisterSessionNotification(IntPtr hWnd, uint dwFlags);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSUnRegisterSessionNotification(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint RegisterPowerSettingNotification(nint hRecipient, in Guid PowerSettingGuid, uint Flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(nint Handle);

    [DllImport("uxtheme.dll", EntryPoint = "#135")]
    private static extern int SetPreferredAppMode(int preferredAppMode);

    public event Action<int>? HotkeyPressed;
    public event Action? DisplayChanged;
    public event Action<uint, nint>? PowerBroadcast;
    public event Action<uint>? SessionChanged;
    public event Action? TaskbarCreated;
    public event Action? ThemeSettingChanged;
    public event Action<uint>? TrayEvent;
    public event Action<uint>? TrayMenuCommand;

    public nint Handle => (nint)_hwnd.Value;

    public AgentShellWindow()
    {
        try { _ = SetPreferredAppMode(1 /* AllowDark */); } catch { /* Win10 older fallback */ }

        _className = "GAZE_AgentShell_" + Guid.NewGuid().ToString("N");
        _wndProcDelegate = WndProc;
        _taskbarCreatedMsg = PInvoke.RegisterWindowMessage("TaskbarCreated");

        fixed (char* clsPtr = _className)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = _wndProcDelegate,
                lpszClassName = new PCWSTR(clsPtr),
            };
            PInvoke.RegisterClassEx(in wc);

            _hwnd = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                _className,
                "GAZE Agent Shell",
                WINDOW_STYLE.WS_POPUP,
                -32000, -32000, 1, 1,
                HWND.Null,
                null,
                null,
                null);
        }

        if (_hwnd.IsNull)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Failed to create AgentShellWindow.");

        // Register session lock/unlock & display power state notifications
        WTSRegisterSessionNotification((nint)_hwnd.Value, 0 /* NOTIFY_FOR_THIS_SESSION */);
        _powerNotifyDisplay = RegisterPowerSettingNotification((nint)_hwnd.Value, PInvoke.GUID_CONSOLE_DISPLAY_STATE, 0);
        _powerNotifyAcDc = RegisterPowerSettingNotification((nint)_hwnd.Value, PInvoke.GUID_ACDC_POWER_SOURCE, 0);
    }

    /// <summary>Posts an action to execute on the STA shell thread without waiting (§3.3 hot path).</summary>
    public void PostToShellThread(Action action)
    {
        if (_disposed || _hwnd.IsNull) return;
        _pendingActions.Enqueue(action);
        PInvoke.PostMessage(_hwnd, WmInvokeAction, default, default);
    }

    public void RunMessageLoop(CancellationToken ct)
    {
        using var reg = ct.Register(() =>
        {
            if (!_disposed && !_hwnd.IsNull)
                PInvoke.PostMessage(_hwnd, WmQuitShellLoop, default, default);
        });
        while (!ct.IsCancellationRequested)
        {
            int res = PInvoke.GetMessage(out MSG msg, HWND.Null, 0, 0);
            if (res <= 0) break;
            PInvoke.TranslateMessage(in msg);
            PInvoke.DispatchMessage(in msg);
        }
    }

    private LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == _taskbarCreatedMsg && _taskbarCreatedMsg != 0)
        {
            TaskbarCreated?.Invoke();
            return (LRESULT)0;
        }

        switch (msg)
        {
            case WmQuitShellLoop:
                PInvoke.PostQuitMessage(0);
                return (LRESULT)0;

            case WmInvokeAction:
                while (_pendingActions.TryDequeue(out var act))
                {
                    try { act(); } catch { /* handlers own error boundaries */ }
                }
                return (LRESULT)0;

            case WmTrayCallback:
                TrayEvent?.Invoke((uint)(lParam.Value & 0xFFFF));
                return (LRESULT)0;

            case PInvoke.WM_COMMAND:
                TrayMenuCommand?.Invoke((uint)(wParam.Value & 0xFFFF));
                return (LRESULT)0;

            case PInvoke.WM_HOTKEY:
                HotkeyPressed?.Invoke((int)wParam.Value);
                return (LRESULT)0;

            case PInvoke.WM_DISPLAYCHANGE:
                DisplayChanged?.Invoke();
                return (LRESULT)0;

            case PInvoke.WM_POWERBROADCAST:
                PowerBroadcast?.Invoke((uint)wParam.Value, lParam.Value);
                return (LRESULT)1;

            case PInvoke.WM_WTSSESSION_CHANGE:
                SessionChanged?.Invoke((uint)wParam.Value);
                return (LRESULT)0;

            case 0x001A: // WM_SETTINGCHANGE
                ThemeSettingChanged?.Invoke();
                return (LRESULT)0;
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_powerNotifyDisplay != 0)
        {
            UnregisterPowerSettingNotification(_powerNotifyDisplay);
            _powerNotifyDisplay = 0;
        }
        if (_powerNotifyAcDc != 0)
        {
            UnregisterPowerSettingNotification(_powerNotifyAcDc);
            _powerNotifyAcDc = 0;
        }
        if (!_hwnd.IsNull)
        {
            WTSUnRegisterSessionNotification((nint)_hwnd.Value);
            PInvoke.DestroyWindow(_hwnd);
            _hwnd = HWND.Null;
        }
        GC.KeepAlive(_wndProcDelegate);
    }
}
