using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gaze.Core.Config;
using Microsoft.Win32;
using Windows.UI.ViewManagement;

namespace Gaze.App.DesignSystem;

/// <summary>
/// Resolves and applies native Windows 11 Light/Dark theme dictionaries, reads the Windows
/// system accent color from UISettings/registry with automatic >= 4.5:1 WCAG contrast text,
/// configures hardware DWM Mica backdrop &amp; rounded corners, and applies the unified window icon (ADR-023, ADR-025).
/// </summary>
public static class ThemeManager
{
    private static readonly Uri s_darkUri = new("pack://application:,,,/GAZE;component/DesignSystem/ThemeTokens.Dark.xaml", UriKind.Absolute);
    private static readonly Uri s_lightUri = new("pack://application:,,,/GAZE;component/DesignSystem/ThemeTokens.Light.xaml", UriKind.Absolute);
    private static readonly Uri s_iconUri = new("pack://application:,,,/GAZE;component/Resources/gaze.ico", UriKind.Absolute);

    public static bool CurrentIsDark { get; private set; } = true;
    public static event Action<bool>? ThemeChanged;

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

    public static bool ResolveIsDark(AppTheme requested) => requested switch
    {
        AppTheme.Dark => true,
        AppTheme.Light => false,
        _ => IsWindowsAppsDarkMode(),
    };

    public static bool IsWindowsAppsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int v)
                return v == 0;
        }
        catch { /* fallback dark */ }
        return true;
    }

    public static bool IsReducedMotion(ReduceMotion pref) => pref switch
    {
        ReduceMotion.Always => true,
        ReduceMotion.Never => false,
        _ => !SystemParameters.ClientAreaAnimation,
    };

    public static void ApplyTheme(Application app, AppTheme requested)
    {
        bool isDark = ResolveIsDark(requested);
        CurrentIsDark = isDark;

        var targetUri = isDark ? s_darkUri : s_lightUri;
        var dictionaries = app.Resources.MergedDictionaries;

        ResourceDictionary? existing = null;
        int insertIndex = 0;
        for (int i = 0; i < dictionaries.Count; i++)
        {
            var src = dictionaries[i].Source?.ToString() ?? "";
            if (src.Contains("ThemeTokens.", StringComparison.OrdinalIgnoreCase))
            {
                existing = dictionaries[i];
                insertIndex = i;
                break;
            }
        }

        var next = new ResourceDictionary { Source = targetUri };
        ApplySystemAccentTokens(next, isDark);

        if (existing != null)
            dictionaries[insertIndex] = next;
        else
            dictionaries.Insert(0, next);

        foreach (Window win in app.Windows)
            ApplyWindowChrome(win, isDark);

        ThemeChanged?.Invoke(isDark);
    }

    public static void ApplyTitleBarTheme(Window window, bool isDark) => ApplyWindowChrome(window, isDark);

    public static void ApplyWindowChrome(Window window, bool isDark)
    {
        EnsureWindowIcon(window);

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            window.SourceInitialized -= OnSourceInitialized;
            window.SourceInitialized += OnSourceInitialized;
            return;
        }

        int useDark = isDark ? 1 : 0;
        // DWMWA_USE_IMMUTABLE_DARK_MODE (20)
        _ = DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int));

        // DWMWA_WINDOW_CORNER_PREFERENCE (33) -> DWMWCP_ROUND (2)
        int round = 2;
        _ = DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));

        // Native Windows 11 Mica backdrop on build >= 22621 (Win11 22H2+)
        if (Environment.OSVersion.Version.Build >= 22621)
        {
            try
            {
                if (HwndSource.FromHwnd(handle)?.CompositionTarget is { } target)
                {
                    target.BackgroundColor = Colors.Transparent;
                }
                var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
                _ = DwmExtendFrameIntoClientArea(handle, ref margins);

                // DWMWA_SYSTEMBACKDROP_TYPE (38) -> DWMSBT_MAINWINDOW (2 = Mica)
                int mica = 2;
                int hr = DwmSetWindowAttribute(handle, 38, ref mica, sizeof(int));
                if (hr == 0)
                {
                    window.Background = Brushes.Transparent;
                    return;
                }
            }
            catch { /* graceful fallback to solid SurfaceBgBrush */ }
        }

        window.SetResourceReference(Control.BackgroundProperty, "SurfaceBgBrush");

        static void OnSourceInitialized(object? s, EventArgs e)
        {
            if (s is Window w)
            {
                w.SourceInitialized -= OnSourceInitialized;
                ApplyWindowChrome(w, CurrentIsDark);
            }
        }
    }

    public static void EnsureWindowIcon(Window window)
    {
        if (window.Icon != null) return;
        try
        {
            window.Icon = BitmapFrame.Create(s_iconUri);
        }
        catch { /* best effort in isolated test hosts */ }
    }

    /// <summary>
    /// Temporarily sets an explicit opaque neutral background when rendering offscreen RenderTargetBitmap
    /// screenshots (since DWM Mica is composited below the WPF visual tree by Windows desktop compositor).
    /// </summary>
    public static void PrepareSnapshotSurface(Window window, bool isDark)
    {
        ApplyTheme(Application.Current, isDark ? AppTheme.Dark : AppTheme.Light);
        window.Background = isDark
            ? new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20))
            : new SolidColorBrush(Color.FromRgb(0xF3, 0xF3, 0xF3));
    }

    public static void RestoreLiveSurface(Window window)
    {
        if (Environment.OSVersion.Version.Build >= 22621)
            window.Background = Brushes.Transparent;
    }

    private static void ApplySystemAccentTokens(ResourceDictionary dict, bool isDark)
    {
        if (!TryGetWindowsAccent(out var baseAccent, out var light2, out var dark1))
            return;

        // Match Win11 Settings button contrast:
        // Dark mode uses AccentLight2/lightened accent; Light mode uses AccentDark1/darkened accent
        Color fill = isDark ? light2 : dark1;
        Color hover = isDark ? Blend(fill, Colors.White, 0.08) : Blend(fill, Colors.Black, 0.08);
        Color pressed = isDark ? Blend(fill, Colors.Black, 0.14) : Blend(fill, Colors.Black, 0.18);

        // Compute guaranteed >= 4.5:1 foreground on primary button (black or white)
        Color bgSurface = isDark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF3, 0xF3, 0xF3);
        Color onAccent = ContrastRatio(Colors.White, fill) >= ContrastRatio(Colors.Black, fill)
            ? Colors.White
            : Color.FromRgb(0x11, 0x11, 0x11);

        // Ensure accent text contrast against SurfaceBg/Card is also >= 4.5:1
        Color accentText = isDark ? light2 : dark1;
        for (int step = 0; step < 12 && ContrastRatio(accentText, bgSurface) < 4.5; step++)
        {
            accentText = isDark ? Blend(accentText, Colors.White, 0.12) : Blend(accentText, Colors.Black, 0.12);
        }

        dict["AccentFillColor"] = fill;
        dict["AccentFillHoverColor"] = hover;
        dict["AccentFillPressedColor"] = pressed;
        dict["AccentTextColor"] = accentText;
        dict["TextOnAccentColor"] = onAccent;

        dict["AccentFillBrush"] = new SolidColorBrush(fill);
        dict["AccentFillHoverBrush"] = new SolidColorBrush(hover);
        dict["AccentFillPressedBrush"] = new SolidColorBrush(pressed);
        dict["AccentTextBrush"] = new SolidColorBrush(accentText);
        dict["TextOnAccentBrush"] = new SolidColorBrush(onAccent);
        _ = baseAccent;
    }

    private static bool TryGetWindowsAccent(out Color accent, out Color light2, out Color dark1)
    {
        try
        {
            var ui = new UISettings();
            var a = ui.GetColorValue(UIColorType.Accent);
            var l2 = ui.GetColorValue(UIColorType.AccentLight2);
            var d1 = ui.GetColorValue(UIColorType.AccentDark1);
            accent = Color.FromRgb(a.R, a.G, a.B);
            light2 = Color.FromRgb(l2.R, l2.G, l2.B);
            dark1 = Color.FromRgb(d1.R, d1.G, d1.B);
            return true;
        }
        catch
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
                if (key?.GetValue("AccentColor") is int abgr)
                {
                    byte r = (byte)(abgr & 0xFF);
                    byte g = (byte)((abgr >> 8) & 0xFF);
                    byte b = (byte)((abgr >> 16) & 0xFF);
                    accent = Color.FromRgb(r, g, b);
                    light2 = Blend(accent, Colors.White, 0.35);
                    dark1 = Blend(accent, Colors.Black, 0.18);
                    return true;
                }
            }
            catch { }
        }
        accent = light2 = dark1 = default;
        return false;
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Clamp(a.R + (b.R - a.R) * t, 0, 255),
        (byte)Math.Clamp(a.G + (b.G - a.G) * t, 0, 255),
        (byte)Math.Clamp(a.B + (b.B - a.B) * t, 0, 255));

    private static double ContrastRatio(Color c1, Color c2)
    {
        double l1 = RelLum(c1), l2 = RelLum(c2);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static double RelLum(Color c)
    {
        static double Lin(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
}
