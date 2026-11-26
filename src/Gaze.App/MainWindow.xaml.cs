using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Gaze.App.Controls;
using Gaze.App.DesignSystem;
using Gaze.App.Services;
using Gaze.App.Views.Pages;
using Gaze.Core.Config;

namespace Gaze.App;

public partial class MainWindow : Window
{
    private readonly AppController _controller;
    private readonly HomePage _homePage;
    private readonly SettingsPage _settingsPage;
    private readonly PrivacyPage _privacyPage;
    private readonly AboutPage _aboutPage;
    private string? _currentPage;
    private int _navTransitionGen;

    public MainWindow(AppController controller, bool startInSettings = false)
    {
        _controller = controller;
        InitializeComponent();

        _homePage = new HomePage(controller);
        _settingsPage = new SettingsPage(controller);
        _privacyPage = new PrivacyPage(controller);
        _aboutPage = new AboutPage();

        NavigateTo(startInSettings ? "Settings" : "Home");

        _controller.StateUpdated += (_, _) => SyncRailBadge();
        Loaded += (_, _) =>
        {
            ThemeManager.ApplyWindowChrome(this, ThemeManager.CurrentIsDark);
            SyncRailBadge();
        };
        Closing += OnWindowClosing;
    }

    public AppController Controller => _controller;

    public void NavigateTo(string pageName, string? settingsCategory = null)
    {
        bool changed = !string.Equals(_currentPage, pageName, StringComparison.Ordinal);
        bool firstLoad = _currentPage == null;
        _currentPage = pageName;

        PageHost.Content = pageName switch
        {
            "Settings" => _settingsPage,
            "Privacy" => _privacyPage,
            "About" => _aboutPage,
            _ => _homePage,
        };

        if (pageName == "Settings")
        {
            _settingsPage.LoadFromController();
            if (!string.IsNullOrEmpty(settingsCategory))
                _settingsPage.SelectCategory(settingsCategory);
        }

        MarkActiveNav(BtnNavHome, pageName == "Home");
        MarkActiveNav(BtnNavSettings, pageName == "Settings");
        MarkActiveNav(BtnNavPrivacy, pageName == "Privacy");
        MarkActiveNav(BtnNavAbout, pageName == "About");

        // 120 Hz GPU-composited quintic ease-out slide + fade transition between pages
        bool reduceMotion = ThemeManager.IsReducedMotion(_controller.Settings.Overlay.ReduceMotion);
        int gen = ++_navTransitionGen;
        if (changed && !firstLoad && !reduceMotion)
        {
            const double startX = 14.0;
            PageHost.CacheMode = new BitmapCache { EnableClearType = true };
            PageHostSlide.X = startX;

            var slideAnim = new DoubleAnimation(startX, 0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            };
            slideAnim.Completed += (_, _) =>
            {
                if (_navTransitionGen == gen)
                    PageHost.CacheMode = null;
            };
            PageHostSlide.BeginAnimation(TranslateTransform.XProperty, slideAnim);

            PageHost.Opacity = 0.25;
            var fadeAnim = new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(115))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            PageHost.BeginAnimation(OpacityProperty, fadeAnim);
        }
        else
        {
            PageHost.CacheMode = null;
            PageHostSlide.BeginAnimation(TranslateTransform.XProperty, null);
            PageHost.BeginAnimation(OpacityProperty, null);
            PageHostSlide.X = 0;
            PageHost.Opacity = 1.0;
        }
    }

    private static void MarkActiveNav(Button btn, bool active)
    {
        if (active)
        {
            btn.SetResourceReference(BackgroundProperty, "SurfaceControlBrush");
            btn.BorderBrush = Brushes.Transparent;
            btn.FontWeight = FontWeights.SemiBold;
        }
        else
        {
            btn.Background = Brushes.Transparent;
            btn.BorderBrush = Brushes.Transparent;
            btn.FontWeight = FontWeights.Normal;
        }
    }

    private void SyncRailBadge()
    {
        if (_controller.IsAgentConnected)
        {
            RailServicePill.Tone = PillTone.Ok;
            RailServicePill.Text = "Service connected";
        }
        else
        {
            RailServicePill.Tone = PillTone.Neutral;
            RailServicePill.Text = "Service offline";
        }
    }

    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string page)
            NavigateTo(page);
    }

    private async void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_controller.Settings.Monitoring.CloseBehavior == CloseBehavior.Exit)
        {
            await _controller.SendCommandAsync("Shutdown");
            Application.Current.Shutdown(0);
        }
    }

    public void ExportPageSnapshot(string pngPath, double dpi = 144.0)
    {
        _navTransitionGen++;
        PageHost.CacheMode = null;
        PageHostSlide.BeginAnimation(TranslateTransform.XProperty, null);
        PageHost.BeginAnimation(OpacityProperty, null);
        PageHostSlide.X = 0;
        PageHost.Opacity = 1.0;

        ThemeManager.PrepareSnapshotSurface(this, ThemeManager.CurrentIsDark);
        ShellRoot.Background = Background;
        try
        {
            UpdateLayout();
            double w = ActualWidth > 10 ? ActualWidth : Width;
            double h = ActualHeight > 10 ? ActualHeight : Height;
            double scale = dpi / 96.0;
            int pxW = Math.Max(1, (int)Math.Ceiling(w * scale));
            int pxH = Math.Max(1, (int)Math.Ceiling(h * scale));

            TextOptions.SetTextRenderingMode(ShellRoot, TextRenderingMode.Grayscale);
            ShellRoot.Measure(new Size(w, h));
            ShellRoot.Arrange(new Rect(0, 0, w, h));
            ShellRoot.UpdateLayout();

            var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            rtb.Render(ShellRoot);
            ShellRoot.ClearValue(TextOptions.TextRenderingModeProperty);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            Directory.CreateDirectory(Path.GetDirectoryName(pngPath)!);
            using var fs = File.Open(pngPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            encoder.Save(fs);
        }
        finally
        {
            ShellRoot.Background = Brushes.Transparent;
            ThemeManager.RestoreLiveSurface(this);
        }
    }
}
