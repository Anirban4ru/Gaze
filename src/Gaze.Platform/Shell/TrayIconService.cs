using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Gaze.Platform.Shell;

public enum TrayVisualState { Normal, Attention, PrivacyActive, Paused, Disabled, Error }

/// <summary>
/// Win32 Shell_NotifyIcon tray icon + native context menu (§2.6 FR-TRY-01, §5.7, §12).
/// Renders an abstract iris/aperture icon programmatically at 32x32 with state badge.
/// </summary>
public sealed unsafe class TrayIconService : IDisposable
{
    public const uint CmdOpenGaze = 1001;
    public const uint CmdToggleEnable = 1002;
    public const uint CmdPrivacyNow = 1003;
    public const uint CmdPause5m = 1004;
    public const uint CmdPause15m = 1005;
    public const uint CmdPause1h = 1006;
    public const uint CmdPauseIndef = 1007;
    public const uint CmdResume = 1008;
    public const uint CmdSettings = 1009;
    public const uint CmdExit = 1010;

    private static readonly Guid s_trayGuid = new("7F3A14D2-8C21-4E53-9B61-21A403C9F108");
    private readonly HWND _hwnd;
    private readonly uint _callbackMsg;
    private DestroyIconSafeHandle? _currentIcon;
    private bool _added;
    private bool _disposed;
    private string _tooltip = "GAZE — Protection is off";
    private TrayVisualState _state = TrayVisualState.Disabled;
    private bool _lastLightTaskbar;

    public TrayIconService(nint shellHwnd, uint callbackMsg)
    {
        _hwnd = new HWND(shellHwnd);
        _callbackMsg = callbackMsg;
        _lastLightTaskbar = IsLightTaskbar();
        EnsureAdded();
    }

    public static bool IsLightTaskbar()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int v)
                return v != 0;
        }
        catch { }
        return false;
    }

    public void RefreshTheme()
    {
        if (_disposed) return;
        bool light = IsLightTaskbar();
        if (light != _lastLightTaskbar || _currentIcon == null)
        {
            Update(_state, _tooltip);
        }
    }

    public void EnsureAdded()
    {
        if (_disposed) return;
        _added = false;
        Update(_state, _tooltip);
    }

    public void Update(TrayVisualState state, string tooltip)
    {
        if (_disposed) return;
        _state = state;
        _tooltip = tooltip.Length > 120 ? tooltip[..120] : tooltip;
        _lastLightTaskbar = IsLightTaskbar();

        var oldIcon = _currentIcon;
        _currentIcon = CreateIrisBadgeIcon(state, _lastLightTaskbar);

        var nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_GUID,
            uCallbackMessage = _callbackMsg,
            hIcon = _currentIcon is { IsInvalid: false } ? new HICON(_currentIcon.DangerousGetHandle()) : HICON.Null,
            guidItem = s_trayGuid,
        };
        nid.szTip = _tooltip;

        if (!_added)
        {
            _added = PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in nid);
            if (_added)
            {
                nid.Anonymous.uVersion = 4; // NOTIFYICON_VERSION_4
                PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, in nid);
            }
        }
        else
        {
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in nid);
        }

        oldIcon?.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool AppendMenuW(nint hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);

    public uint ShowContextMenu(
        string statusLine,
        bool monitoringEnabled,
        bool isPaused,
        bool isPrivacyActive,
        string privacyHotkey)
    {
        if (_disposed) return 0;

        HMENU root = PInvoke.CreatePopupMenu();
        HMENU pauseSub = PInvoke.CreatePopupMenu();
        bool pauseSubAttached = false;
        try
        {
            nint hRoot = (nint)root.Value;
            nint hPause = (nint)pauseSub.Value;

            AppendMenuW(hRoot, (uint)(MENU_ITEM_FLAGS.MF_STRING | MENU_ITEM_FLAGS.MF_GRAYED), 0, statusLine);
            AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);

            string privText = isPrivacyActive ? $"Reveal screen\t{privacyHotkey}" : $"Privacy now\t{privacyHotkey}";
            AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdPrivacyNow, privText);

            if (isPaused)
            {
                AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdResume, "Resume monitoring");
            }
            else if (monitoringEnabled)
            {
                AppendMenuW(hPause, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdPause5m, "For 5 minutes");
                AppendMenuW(hPause, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdPause15m, "For 15 minutes");
                AppendMenuW(hPause, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdPause1h, "For 1 hour");
                AppendMenuW(hPause, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdPauseIndef, "Until resumed");
                AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_POPUP, (nuint)hPause, "Pause monitoring");
                pauseSubAttached = true;
                AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdToggleEnable, "Turn off protection");
            }
            else
            {
                AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdToggleEnable, "Enable monitoring");
            }

            AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);
            AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdOpenGaze, "Open GAZE");
            AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdSettings, "Settings…");
            AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);
            AppendMenuW(hRoot, (uint)MENU_ITEM_FLAGS.MF_STRING, CmdExit, "Exit GAZE");

            PInvoke.SetMenuDefaultItem(root, CmdOpenGaze, 0);
            PInvoke.GetCursorPos(out var pt);
            PInvoke.SetForegroundWindow(_hwnd);

            var cmd = PInvoke.TrackPopupMenuEx(
                root,
                (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON | TRACK_POPUP_MENU_FLAGS.TPM_BOTTOMALIGN | TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD),
                pt.X, pt.Y, _hwnd, null);

            PInvoke.PostMessage(_hwnd, PInvoke.WM_NULL, default, default);
            return (uint)cmd.Value;
        }
        finally
        {
            if (!pauseSubAttached && !pauseSub.IsNull)
                PInvoke.DestroyMenu(pauseSub);
            if (!root.IsNull)
                PInvoke.DestroyMenu(root);
        }
    }

    public static uint[] RenderTrayPixels(TrayVisualState state, bool lightTaskbar, int size = 32)
    {
        // Monochrome aperture mark adapting to Windows taskbar polarity + restrained status dot (§5.7, ADR-025)
        uint[] pixels = new uint[size * size];

        uint glyphRgb = lightTaskbar ? 0x001A1A1Au : 0x00F4F4F4u;
        uint haloArgb = lightTaskbar ? 0xFFF3F3F3u : 0xFF202020u;
        uint accentRgb = lightTaskbar ? 0x000067C0u : 0x0060CDFFu;

        // Restrained status dot overlay for key non-idle states
        uint badgeArgb = state switch
        {
            TrayVisualState.PrivacyActive => 0xFF000000u | accentRgb,
            TrayVisualState.Paused => 0xFF8C8C8Cu,
            TrayVisualState.Attention => 0xFFD9902Cu,
            TrayVisualState.Error => 0xFFD64550u,
            _ => 0x00000000u,
        };

        // Crisp monochrome architectural eye-aperture glyph for 32x32 tray (a=13.4*scale, b=7.4*scale => d=8.43, R=15.83)
        float scale = size / 32.0f;
        float cx = 15.5f * scale, cy = 15.5f * scale;
        float cyOff = 8.43f * scale;
        float eyeR = 15.83f * scale;
        float eyeHalfStroke = 1.65f * scale;
        float irisR = 4.2f * scale;

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x - cx, dy = y - cy;
            float distTop = MathF.Sqrt(dx * dx + (dy - cyOff) * (dy - cyOff)) - eyeR;
            float distBot = MathF.Sqrt(dx * dx + (dy + cyOff) * (dy + cyOff)) - eyeR;
            float eyeSdf = MathF.Max(distTop, distBot);

            float contourDist = MathF.Abs(eyeSdf) - eyeHalfStroke;
            float pupilDist = MathF.Sqrt(dx * dx + dy * dy) - irisR;
            float bestDist = eyeSdf < 0.8f * scale ? MathF.Min(contourDist, pupilDist) : contourDist;
            float alpha = Math.Clamp(0.82f - bestDist * 0.72f, 0f, 1f);

            if (alpha > 0.02f)
            {
                byte a = (byte)(alpha * 255);
                pixels[y * size + x] = ((uint)a << 24) | glyphRgb;
            }

            if (badgeArgb != 0)
            {
                float bdx = x - 25.0f * scale, bdy = y - 25.0f * scale;
                float bDist = MathF.Sqrt(bdx * bdx + bdy * bdy);
                if (bDist <= 5.2f * scale)
                {
                    pixels[y * size + x] = bDist <= 3.7f * scale ? badgeArgb : haloArgb;
                }
            }
        }
        return pixels;
    }

    private static DestroyIconSafeHandle CreateIrisBadgeIcon(TrayVisualState state, bool lightTaskbar)
    {
        const int size = 32;
        uint[] pixels = RenderTrayPixels(state, lightTaskbar, size);

        var bmi = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = size,
                biHeight = -size, // top-down
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0, // BI_RGB
            }
        };

        void* bits = null;
        HDC hdc = PInvoke.GetDC(HWND.Null);
        HBITMAP hColor = PInvoke.CreateDIBSection(hdc, &bmi, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        _ = PInvoke.ReleaseDC(HWND.Null, hdc);

        if (!hColor.IsNull && bits != null)
        {
            fixed (uint* pSrc = pixels)
            {
                Buffer.MemoryCopy(pSrc, bits, size * size * 4, size * size * 4);
            }
        }

        HBITMAP hMask = PInvoke.CreateBitmap(size, size, 1, 1, null);
        var ii = new ICONINFO
        {
            fIcon = true,
            hbmColor = hColor,
            hbmMask = hMask,
        };
        var hIcon = PInvoke.CreateIconIndirect(in ii);
        if (!hColor.IsNull) PInvoke.DeleteObject(hColor);
        if (!hMask.IsNull) PInvoke.DeleteObject(hMask);
        return hIcon;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_added)
        {
            var nid = new NOTIFYICONDATAW
            {
                cbSize = (uint)sizeof(NOTIFYICONDATAW),
                hWnd = _hwnd,
                uID = 1,
                uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_GUID,
                guidItem = s_trayGuid,
            };
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in nid);
            _added = false;
        }
        _currentIcon?.Dispose();
        _currentIcon = null;
    }
}
