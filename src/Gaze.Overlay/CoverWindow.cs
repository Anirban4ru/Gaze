using System.Runtime.InteropServices;
using Gaze.Platform.Display;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Gaze.Overlay;

/// <summary>
/// Layer-0 guaranteed privacy cover window (§8.2).
/// Plain Win32 GDI WS_POPUP window with zero GPU/capture dependency.
/// Guarantees immediate unreadable screen coverage within ~1 ms.
/// </summary>
public sealed unsafe class CoverWindow : IDisposable
{
    private readonly string _className;
    private readonly WNDPROC _wndProcDelegate;
    private readonly bool _excludeFromCapture;
    private HWND _hwnd;
    private MonitorBounds _bounds;
    private bool _isPrimary;
    private string? _fallbackTitle;
    private string? _fallbackSubtitle;
    private bool _showFallbackText;
    private bool _visible;
    private bool _disposed;

    private static readonly uint s_bgColorRef = 0x0016110E; // BGR for #0E1116

    public CoverWindow(MonitorBounds bounds, bool isPrimary, bool excludeFromCapture = true)
    {
        _bounds = bounds;
        _isPrimary = isPrimary;
        _excludeFromCapture = excludeFromCapture;
        _className = "GAZE_Cover_" + Guid.NewGuid().ToString("N");
        _wndProcDelegate = WndProc;

        fixed (char* clsPtr = _className)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = _wndProcDelegate,
                lpszClassName = new PCWSTR(clsPtr),
                hbrBackground = PInvoke.CreateSolidBrush(new COLORREF(s_bgColorRef)),
            };
            PInvoke.RegisterClassEx(in wc);

            _hwnd = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                _className,
                "GAZE Privacy Cover",
                WINDOW_STYLE.WS_POPUP,
                bounds.Left, bounds.Top, bounds.Width, bounds.Height,
                HWND.Null, null, null, null);
        }

        if (_hwnd.IsNull)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Failed to create CoverWindow.");

        if (_excludeFromCapture)
            ApplyCaptureExclusion();
    }

    public nint Handle => (nint)_hwnd.Value;
    public MonitorBounds Bounds => _bounds;
    public bool IsVisible => _visible;

    /// <summary>Hot-path immediate show: no await, no GPU, no allocation (§3.3, §8.2, INV-4).</summary>
    public void ShowImmediate()
    {
        if (_disposed || _hwnd.IsNull) return;
        _visible = true;
        PInvoke.SetWindowPos(
            _hwnd,
            HWND.HWND_TOPMOST,
            _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
        PInvoke.InvalidateRect(_hwnd, (RECT*)null, true);
    }

    public void HideImmediate()
    {
        if (_disposed || _hwnd.IsNull || !_visible) return;
        _visible = false;
        PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_HIDE);
    }

    public void AssertTopmost()
    {
        if (_disposed || _hwnd.IsNull || !_visible) return;
        PInvoke.SetWindowPos(
            _hwnd,
            HWND.HWND_TOPMOST,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public void UpdateBounds(MonitorBounds bounds, bool isPrimary)
    {
        _bounds = bounds;
        _isPrimary = isPrimary;
        if (_disposed || _hwnd.IsNull) return;

        var flags = SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE |
            (_visible ? SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW : SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
        PInvoke.SetWindowPos(_hwnd, HWND.HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, flags);
        if (_visible) PInvoke.InvalidateRect(_hwnd, (RECT*)null, true);
    }

    public void SetFallbackText(bool showText, string? title, string? subtitle)
    {
        _showFallbackText = showText;
        _fallbackTitle = title;
        _fallbackSubtitle = subtitle;
        if (_visible && !_hwnd.IsNull)
            PInvoke.InvalidateRect(_hwnd, (RECT*)null, true);
    }

    private void ApplyCaptureExclusion()
    {
        if (!PInvoke.SetWindowDisplayAffinity(_hwnd, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE))
        {
            // Windows 10 pre-2004 fallback (§8.4)
            PInvoke.SetWindowDisplayAffinity(_hwnd, WINDOW_DISPLAY_AFFINITY.WDA_MONITOR);
        }
    }

    private LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_MOUSEACTIVATE:
                // Swallow click without stealing keyboard focus (§8.5)
                return (LRESULT)(nint)PInvoke.MA_NOACTIVATE;

            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_PAINT:
                Paint(hwnd);
                return (LRESULT)0;
        }
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    [DllImport("user32.dll")]
    private static extern int FillRect(nint hDC, in RECT lprc, nint hbr);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawTextW(nint hdc, string lpchText, int cchText, ref RECT lprc, uint format);

    private void Paint(HWND hwnd)
    {
        PAINTSTRUCT ps;
        HDC hdc = PInvoke.BeginPaint(hwnd, &ps);
        try
        {
            var rect = new RECT { left = 0, top = 0, right = _bounds.Width, bottom = _bounds.Height };
            HBRUSH brush = PInvoke.CreateSolidBrush(new COLORREF(s_bgColorRef));
            try { _ = FillRect((nint)hdc.Value, in rect, (nint)brush.Value); }
            finally { PInvoke.DeleteObject(brush); }

            if (_showFallbackText && _isPrimary && !string.IsNullOrEmpty(_fallbackTitle))
            {
                PInvoke.SetBkMode(hdc, BACKGROUND_MODE.TRANSPARENT);
                PInvoke.SetTextColor(hdc, new COLORREF(0x00F5F1EE)); // #EEF1F5 BGR

                var textRect = new RECT
                {
                    left = _bounds.Width / 8,
                    top = _bounds.Height / 2 - 40,
                    right = _bounds.Width * 7 / 8,
                    bottom = _bounds.Height / 2 + 40,
                };
                _ = DrawTextW((nint)hdc.Value, _fallbackTitle, _fallbackTitle.Length, ref textRect,
                    (uint)(DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_SINGLELINE));

                if (!string.IsNullOrEmpty(_fallbackSubtitle))
                {
                    PInvoke.SetTextColor(hdc, new COLORREF(0x00BCAFA5)); // #A5AFBC BGR
                    var subRect = new RECT
                    {
                        left = _bounds.Width / 8,
                        top = _bounds.Height / 2 + 44,
                        right = _bounds.Width * 7 / 8,
                        bottom = _bounds.Height / 2 + 90,
                    };
                    _ = DrawTextW((nint)hdc.Value, _fallbackSubtitle, _fallbackSubtitle.Length, ref subRect,
                        (uint)(DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_SINGLELINE));
                }
            }
        }
        finally
        {
            PInvoke.EndPaint(hwnd, in ps);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_hwnd.IsNull)
        {
            PInvoke.DestroyWindow(_hwnd);
            _hwnd = HWND.Null;
        }
        GC.KeepAlive(_wndProcDelegate);
    }
}
