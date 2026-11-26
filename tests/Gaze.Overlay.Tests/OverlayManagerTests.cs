using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using FluentAssertions;
using Gaze.Core.Config;
using Gaze.Core.Privacy;
using Gaze.Platform.Display;
using Gaze.Platform.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Windows.Graphics.Imaging;
using Xunit.Abstractions;

namespace Gaze.Overlay.Tests;

[CollectionDefinition("OverlayDisplay", DisableParallelization = true)]
public sealed class OverlayDisplayFixture;

/// <summary>
/// Live Win32 + DirectComposition verification of <see cref="OverlayManager"/> (§16.4):
/// zero focus steal, zero bright edge pixel leakage, tier fallback, and multi-monitor hot-plug.
/// </summary>
[Collection("OverlayDisplay")]
public sealed class OverlayManagerTests
{
    private readonly ITestOutputHelper _output;

    public OverlayManagerTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void ShowCover_CoversSynchronouslyFast_WithoutErrors()
    {
        RunOnStaShell((shell, monitors) =>
        {
            var settings = new GazeSettings();
            settings.Overlay.ActivationAnimation = false;
            settings.Overlay.RevealAnimation = false;

            using var mgr = new OverlayManager(monitors, settings, shell.PostToShellThread, NullLogger<OverlayManager>.Instance);
            mgr.InitializeOnShellThread();

            double latencyMs = mgr.ShowCover(PrivacyReason.Manual);
            _output.WriteLine($"ShowCover latency={latencyMs:F2} ms, activeTier={mgr.ActiveTier}, monitors={mgr.MonitorWindowCount}");

            mgr.IsCovered.Should().BeTrue();
            mgr.MonitorWindowCount.Should().BeGreaterThanOrEqualTo(1);
            latencyMs.Should().BeLessThan(50.0);

            mgr.HideImmediate(animated: false);
            mgr.IsCovered.Should().BeFalse();
        });
    }

    [Fact]
    public void LiveOverlay_CoversExactBounds_IsTopmost_OpaqueCoverPixels_AndNoFocusSteal()
    {
        RunOnStaShell((shell, monitors) =>
        {
            var primary = monitors.GetMonitors().First(m => m.IsPrimary);
            var b = primary.BoundsPhysical;

            using var brightWin = new BrightTestWindow(b);
            brightWin.ShowTopmostWithoutStealingTestRunnerFocus();
            PumpMessagesFor(100);

            nint fgBefore = GetForegroundWindow();

            var settings = new GazeSettings();
            settings.Overlay.ActivationAnimation = false;
            settings.Overlay.RevealAnimation = false;
            settings.Overlay.BlurIntensity = 0.8f;
            settings.Overlay.Darkening = 0.35f;

            // 1. Verify production default (excludeFromCapture: true) enforces WDA_EXCLUDEFROMCAPTURE
            using (var prodMgr = new OverlayManager(
                monitors, settings, shell.PostToShellThread, NullLogger<OverlayManager>.Instance,
                excludeFromCapture: true))
            {
                prodMgr.InitializeOnShellThread();
                double lat = prodMgr.ShowCover(PrivacyReason.Manual);
                PumpMessagesFor(80);

                var prodWin = prodMgr.GetOverlayWindowsSnapshot()[0];
                GetWindowDisplayAffinity(prodWin.CoverHandle, out uint aff).Should().BeTrue();
                aff.Should().Be(0x11 /* WDA_EXCLUDEFROMCAPTURE */);

                byte[] hiddenFromCapture = CaptureWindowPixelsViaPrintWindow(prodWin.CoverHandle, b.Width, b.Height);
                hiddenFromCapture[10 * b.Width * 4 + 10 * 4 + 2].Should().Be(0,
                    "WDA_EXCLUDEFROMCAPTURE must black out overlay capture readback");
                _output.WriteLine($"Prod CoverWindow latency={lat:F2}ms, WDA=0x{aff:X}");
                prodMgr.HideImmediate(animated: false);
            }

            // 2. Verify geometry, Z-order, focus preservation, and painted #0E1116 pixels (excludeFromCapture: false)
            using var mgr = new OverlayManager(
                monitors, settings, shell.PostToShellThread, NullLogger<OverlayManager>.Instance,
                excludeFromCapture: false);
            mgr.InitializeOnShellThread();

            double latencyMs = mgr.ShowCover(PrivacyReason.Manual);
            PumpMessagesFor(200);

            var windows = mgr.GetOverlayWindowsSnapshot();
            windows.Should().HaveCountGreaterThanOrEqualTo(1);

            var fgAfter = GetForegroundWindow();
            fgAfter.Should().Be(fgBefore, "overlay MUST NEVER steal keyboard focus (§8.5)");

            foreach (var win in windows)
            {
                fgAfter.Should().NotBe(win.CoverHandle);
                if (win.FrostHandle.HasValue) fgAfter.Should().NotBe(win.FrostHandle.Value);

                IsWindowVisible(win.CoverHandle).Should().BeTrue();
                GetWindowRect(win.CoverHandle, out var rect).Should().BeTrue();
                rect.Left.Should().Be(win.Bounds.Left);
                rect.Top.Should().Be(win.Bounds.Top);
                rect.Right.Should().Be(win.Bounds.Right);
                rect.Bottom.Should().Be(win.Bounds.Bottom);

                int coverExStyle = GetWindowLongW(win.CoverHandle, -20 /* GWL_EXSTYLE */);
                (coverExStyle & 0x8 /* WS_EX_TOPMOST */).Should().NotBe(0);

                if (win.FrostHandle.HasValue)
                {
                    IsWindowVisible(win.FrostHandle.Value).Should().BeTrue();
                    GetWindowRect(win.FrostHandle.Value, out var fRect).Should().BeTrue();
                    fRect.Should().Be(rect);
                    int frostExStyle = GetWindowLongW(win.FrostHandle.Value, -20);
                    (frostExStyle & 0x8).Should().NotBe(0);
                }
            }

            var primaryWin = windows[0];
            byte[] coverPixels = CaptureWindowPixelsViaPrintWindow(primaryWin.CoverHandle, b.Width, b.Height);
            int leaked = CountBrightEdgePixels(coverPixels, b.Width, b.Height);
            _output.WriteLine($"CoverWindow check ({b.Width}x{b.Height}, coverLatency={latencyMs:F2}ms, tier={mgr.ActiveTier}): leakedEdgePixels={leaked}, px(10,10)=({coverPixels[10*b.Width*4+10*4+2]},{coverPixels[10*b.Width*4+10*4+1]},{coverPixels[10*b.Width*4+10*4]})");
            leaked.Should().Be(0, "CoverWindow edges and corners must be solid #0E1116 with zero bright leakage");
            coverPixels[10 * b.Width * 4 + 10 * 4 + 2].Should().Be(0x0E);
            coverPixels[10 * b.Width * 4 + 10 * 4 + 1].Should().Be(0x11);
            coverPixels[10 * b.Width * 4 + 10 * 4 + 0].Should().Be(0x16);

            string outDir = Path.Combine(FindRepoRoot(), "tools", "screenshots");
            Directory.CreateDirectory(outDir);
            SavePngSync(Path.Combine(outDir, "cover-layer-preview.png"), coverPixels, b.Width, b.Height, primary.DpiX);

            mgr.HideImmediate(animated: false);
            PumpMessagesFor(50);
            IsWindowVisible(primaryWin.CoverHandle).Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(CaptureTier.Wgc)]
    [InlineData(CaptureTier.Dda)]
    [InlineData(CaptureTier.DwmAcrylic)]
    [InlineData(CaptureTier.Opaque)]
    public void CaptureLadder_ForcedTierStepDown_AlwaysCoversCleanly(CaptureTier tier)
    {
        RunOnStaShell((shell, monitors) =>
        {
            var settings = new GazeSettings();
            settings.Overlay.ActivationAnimation = false;
            settings.Overlay.CaptureTier = tier;

            using var mgr = new OverlayManager(monitors, settings, shell.PostToShellThread, NullLogger<OverlayManager>.Instance);
            mgr.SetForcedTierForTesting(tier);
            mgr.InitializeOnShellThread();

            mgr.ShowCover(PrivacyReason.Absent);
            PumpMessagesFor(120);

            mgr.IsCovered.Should().BeTrue();
            mgr.MonitorWindowCount.Should().BeGreaterThanOrEqualTo(1);
            _output.WriteLine($"Forced tier={tier} -> resolved ActiveTier={mgr.ActiveTier}");

            if (tier == CaptureTier.Opaque)
                mgr.ActiveTier.Should().Be(CaptureTier.Opaque);

            mgr.HideImmediate(animated: false);
        });
    }

    [Fact]
    public void MultiMonitorHotPlug_FakeMonitorProvider_CoversAddedAndMixedDpiMonitors()
    {
        RunOnStaShell((shell, _) =>
        {
            var fake = new FakeMonitorProvider([
                new MonitorDisplayInfo("DISPLAY1", 101, new MonitorBounds(0, 0, 240, 160), 96, 96, IsPrimary: true),
            ]);

            var settings = new GazeSettings();
            settings.Overlay.ActivationAnimation = false;
            settings.Overlay.MultiMonitor = MultiMonitorBehavior.AllDisplays;
            settings.Overlay.CaptureTier = CaptureTier.Opaque;

            using var mgr = new OverlayManager(fake, settings, shell.PostToShellThread, NullLogger<OverlayManager>.Instance);
            mgr.SetForcedTierForTesting(CaptureTier.Opaque);
            mgr.InitializeOnShellThread();

            mgr.MonitorWindowCount.Should().Be(1);
            mgr.ShowCover(PrivacyReason.Manual);
            mgr.IsCovered.Should().BeTrue();

            // Simulate attaching 2nd monitor (150% DPI) while covered (§8.6)
            fake.SetMonitors([
                new MonitorDisplayInfo("DISPLAY1", 101, new MonitorBounds(0, 0, 240, 160), 96, 96, IsPrimary: true),
                new MonitorDisplayInfo("DISPLAY2", 102, new MonitorBounds(240, 0, 240, 160), 144, 144, IsPrimary: false),
            ]);
            mgr.OnDisplayChanged();
            mgr.MonitorWindowCount.Should().Be(2);
            mgr.IsCovered.Should().BeTrue();

            // Simulate attaching 3rd monitor (200% DPI) while covered
            fake.SetMonitors([
                new MonitorDisplayInfo("DISPLAY1", 101, new MonitorBounds(0, 0, 240, 160), 96, 96, IsPrimary: true),
                new MonitorDisplayInfo("DISPLAY2", 102, new MonitorBounds(240, 0, 240, 160), 144, 144, IsPrimary: false),
                new MonitorDisplayInfo("DISPLAY3", 103, new MonitorBounds(480, 0, 240, 160), 192, 192, IsPrimary: false),
            ]);
            mgr.OnDisplayChanged();
            mgr.MonitorWindowCount.Should().Be(3);
            mgr.IsCovered.Should().BeTrue();

            // Switch to PrimaryOnly setting
            settings.Overlay.MultiMonitor = MultiMonitorBehavior.PrimaryOnly;
            mgr.UpdateSettings(settings);
            mgr.OnDisplayChanged();
            mgr.MonitorWindowCount.Should().Be(1);

            mgr.HideImmediate(animated: false);
        });
    }

    [Fact]
    public void BeginReveal_CompletesAndInvokesRevealCallback()
    {
        RunOnStaShell((shell, monitors) =>
        {
            var settings = new GazeSettings();
            settings.Overlay.ActivationAnimation = false;
            settings.Overlay.RevealAnimation = true;
            settings.Overlay.ReduceMotion = ReduceMotion.Always; // fast 90 ms reveal
            settings.Overlay.CaptureTier = CaptureTier.Opaque;

            bool revealed = false;
            using var mgr = new OverlayManager(monitors, settings, shell.PostToShellThread, NullLogger<OverlayManager>.Instance);
            mgr.SetForcedTierForTesting(CaptureTier.Opaque);
            mgr.InitializeOnShellThread(onRevealCompleted: () => revealed = true);

            mgr.ShowCover(PrivacyReason.LookAway);
            mgr.IsCovered.Should().BeTrue();

            mgr.BeginReveal();
            PumpMessagesFor(250);

            revealed.Should().BeTrue();
            mgr.IsCovered.Should().BeFalse();
        });
    }

    private static void RunOnStaShell(Action<AgentShellWindow, Win32MonitorProvider> action)
    {
        Exception? failure = null;
        using var done = new ManualResetEventSlim(false);

        var t = new Thread(() =>
        {
            SetThreadDpiAwarenessContext((nint)(-4)); // PER_MONITOR_AWARE_V2 matching GAZE.exe manifest
            try
            {
                using var shell = new AgentShellWindow();
                var monitors = new Win32MonitorProvider();
                action(shell, monitors);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                done.Set();
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        done.Wait();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }

    private static void PumpMessagesFor(int ms)
    {
        long end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end)
        {
            while (PeekMessageW(out MSG msg, 0, 0, 0, 1 /* PM_REMOVE */))
            {
                TranslateMessage(in msg);
                DispatchMessageW(in msg);
            }
            Thread.Sleep(10);
        }
    }

    private static int CountBrightEdgePixels(byte[] bgra, int width, int height)
    {
        int bright = 0;
        int stride = width * 4;

        void Check(int x, int y)
        {
            int idx = y * stride + x * 4;
            byte b = bgra[idx];
            byte g = bgra[idx + 1];
            byte r = bgra[idx + 2];
            if (r > 235 && g > 235 && b > 235)
                bright++;
        }

        // Top & bottom 2px border rows + left & right 2px border cols
        for (int x = 0; x < width; x++)
        {
            Check(x, 0);
            Check(x, 1);
            Check(x, height - 2);
            Check(x, height - 1);
        }
        for (int y = 0; y < height; y++)
        {
            Check(0, y);
            Check(1, y);
            Check(width - 2, y);
            Check(width - 1, y);
        }
        return bright;
    }

    private static byte[] CaptureWindowPixelsViaPrintWindow(nint hwnd, int width, int height)
    {
        nint screenDc = GetDC(0);
        nint memDc = CreateCompatibleDC(screenDc);
        nint bmp = CreateCompatibleBitmap(screenDc, width, height);
        nint prev = SelectObject(memDc, bmp);
        bool ok = PrintWindow(hwnd, memDc, 2 /* PW_RENDERFULLCONTENT */);
        SelectObject(memDc, prev);
        try
        {
            var bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            };
            byte[] pixels = new byte[width * height * 4];
            int scanlines = GetDIBits(memDc, bmp, 0, (uint)height, pixels, ref bmi, 0);
            if (!ok || scanlines == 0)
                throw new InvalidOperationException($"PrintWindow failed: ok={ok}, scanlines={scanlines}");
            for (int i = 3; i < pixels.Length; i += 4)
                pixels[i] = 255;
            return pixels;
        }
        finally
        {
            DeleteObject(bmp);
            DeleteDC(memDc);
            _ = ReleaseDC(0, screenDc);
        }
    }

    private static void SavePngSync(string path, byte[] bgra, int width, int height, uint dpi)
    {
        using var fs = File.Open(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        using var ras = fs.AsRandomAccessStream();
        var encoder = BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras).AsTask().GetAwaiter().GetResult();
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)width, (uint)height, dpi, dpi, bgra);
        encoder.FlushAsync().AsTask().GetAwaiter().GetResult();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GAZE.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }

    private sealed class FakeMonitorProvider(MonitorDisplayInfo[] initial) : IMonitorProvider
    {
        private MonitorDisplayInfo[] _list = initial;
        public void SetMonitors(MonitorDisplayInfo[] next) => _list = next;
        public IReadOnlyList<MonitorDisplayInfo> GetMonitors() => _list;
    }

    private sealed class BrightTestWindow : IDisposable
    {
        private delegate nint WndProcDelegate(nint hwnd, uint msg, nint wParam, nint lParam);
        private readonly WndProcDelegate _wndProc;
        private readonly nint _brush;
        public nint Handle { get; private set; }

        public BrightTestWindow(MonitorBounds b)
        {
            _wndProc = WndProc;
            _brush = CreateSolidBrush(0x00FFFFFF); // pure #FFFFFF white
            string cls = "GAZE_BrightTest_" + Guid.NewGuid().ToString("N");

            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hbrBackground = _brush,
                lpszClassName = cls,
            };
            RegisterClassExW(in wc);
            Handle = CreateWindowExW(
                0x00000088 /* WS_EX_TOOLWINDOW | WS_EX_TOPMOST */,
                cls, "Bright Reference",
                0x80000000 /* WS_POPUP */,
                b.Left, b.Top, b.Width, b.Height,
                0, 0, 0, 0);
        }

        public void ShowTopmostWithoutStealingTestRunnerFocus()
        {
            ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */);
        }

        private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
            => DefWindowProcW(hwnd, msg, wParam, lParam);

        public void Dispose()
        {
            if (Handle != 0) { DestroyWindow(Handle); Handle = 0; }
            if (_brush != 0) DeleteObject(_brush);
            GC.KeepAlive(_wndProc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint hwnd; public uint message; public nint wParam; public nint lParam; public uint time; public int ptX; public int ptY; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize; public uint style; public nint lpfnWndProc; public int cbClsExtra; public int cbWndExtra;
        public nint hInstance; public nint hIcon; public nint hCursor; public nint hbrBackground;
        public string? lpszMenuName; public string lpszClassName; public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount;
        public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
        public uint biClrUsed; public uint biClrImportant;
    }

    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint dpiContext);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint hWnd, out uint pdwAffinity);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(in WNDCLASSEXW lpwcx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [DllImport("user32.dll")] private static extern nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out MSG lpMsg, nint hWnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(in MSG lpMsg);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(in MSG lpMsg);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hWnd, nint hDC);
    [DllImport("gdi32.dll")] private static extern nint CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint hdc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint hdc, int cx, int cy);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint hdc, nint h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint ho);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint hdc, nint hbm, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFOHEADER lpbmi, uint usage);
}
