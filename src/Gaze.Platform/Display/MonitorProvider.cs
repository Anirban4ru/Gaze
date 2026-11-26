using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace Gaze.Platform.Display;

public readonly record struct MonitorBounds(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
}

public sealed record MonitorDisplayInfo(
    string DeviceName,
    nint HMonitor,
    MonitorBounds BoundsPhysical,
    uint DpiX,
    uint DpiY,
    bool IsPrimary)
{
    public float ScaleFactor => DpiX / 96.0f;
}

public interface IMonitorProvider
{
    IReadOnlyList<MonitorDisplayInfo> GetMonitors();
}

/// <summary>
/// Enumerates physical monitor rectangles and per-monitor DPI via Win32 (§8.6).
/// Requires PerMonitorV2 manifest.
/// </summary>
public sealed unsafe class Win32MonitorProvider : IMonitorProvider
{
    public IReadOnlyList<MonitorDisplayInfo> GetMonitors()
    {
        var list = new List<MonitorDisplayInfo>();
        PInvoke.EnumDisplayMonitors(
            HDC.Null,
            (RECT*)null,
            (hMon, _, _, _) =>
            {
                var mi = new MONITORINFOEXW();
                mi.monitorInfo.cbSize = (uint)Marshal.SizeOf<MONITORINFOEXW>();
                if (PInvoke.GetMonitorInfo(hMon, (MONITORINFO*)&mi))
                {
                    var rc = mi.monitorInfo.rcMonitor;
                    bool isPrimary = (mi.monitorInfo.dwFlags & 1 /* MONITORINFOF_PRIMARY */) != 0;

                    uint dpiX = 96, dpiY = 96;
                    if (PInvoke.GetDpiForMonitor(hMon, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dx, out uint dy).Succeeded)
                    {
                        dpiX = dx;
                        dpiY = dy;
                    }

                    string name = mi.szDevice.ToString();
                    list.Add(new MonitorDisplayInfo(
                        name,
                        (nint)hMon.Value,
                        new MonitorBounds(rc.left, rc.top, rc.right - rc.left, rc.bottom - rc.top),
                        dpiX,
                        dpiY,
                        isPrimary));
                }
                return true;
            },
            default);
        return list;
    }
}
