using System.Windows;
using System.Windows.Controls;
using Gaze.App.Controls;
using Gaze.App.DesignSystem;
using Gaze.App.Services;

namespace Gaze.App.Views.Pages;

public partial class HomePage : UserControl
{
    private readonly AppController _controller;
    private bool _suppressPauseCombo;
    private OrbVisualState? _lastOrbState;
    private bool? _lastReducedMotion;
    private string? _lastBannerSignature;

    public HomePage(AppController controller)
    {
        _controller = controller;
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        _controller.StateUpdated += (_, _) => Refresh();
    }

    public void Refresh()
    {
        var st = _controller.Status;
        var cfg = _controller.Settings;
        bool reducedMotion = ThemeManager.IsReducedMotion(cfg.Overlay.ReduceMotion);

        string state = st.EngineState;
        bool isPaused = state == "Paused";
        bool isPrivacyCovered = state is "ManualPrivacy" or "PrivacyActive";
        bool isEnabled = cfg.Monitoring.Enabled && state != "Disabled";

        (OrbVisualState orb, PillTone pillTone, string pillText, string headline, string subtitle) = state switch
        {
            "UserPresent" => (OrbVisualState.Ready, PillTone.Ok, "Protected", "You're protected",
                "Monitoring locally. Your screen covers automatically if you look away or someone approaches."),
            "UserLookingAway" => (OrbVisualState.LookingAway, PillTone.Attention, "Looking away", "Hold still — protection standing by",
                "GAZE noticed you looking away and will blur shortly unless you look back."),
            "UserAbsent" => (OrbVisualState.LookingAway, PillTone.Attention, "Away", "Seat appears empty",
                "About to protect your screen."),
            "SecondaryPersonDetected" => (OrbVisualState.LookingAway, PillTone.Attention, "Checking nearby", "Confirming activity nearby",
                "Raising detection rate while verifying whether someone else is looking."),
            "PrivacyActive" => (OrbVisualState.Protected, PillTone.Privacy, "Screen covered", "Privacy protection is active",
                $"Screen blurred ({st.TopReason}). Look back clearly or press {cfg.System.EmergencyHotkey} if needed."),
            "ManualPrivacy" => (OrbVisualState.Protected, PillTone.Privacy, "Manual privacy", "Privacy mode is active",
                $"Click Reveal below or press {cfg.System.PrivacyHotkey} anytime."),
            "CameraUnavailable" => (OrbVisualState.Error, PillTone.Error, "Camera unavailable", "Camera unavailable",
                "Your screen stays covered by fail-safe defaults until camera access recovers."),
            "DetectionUnreliable" => (OrbVisualState.Error, PillTone.Error, "Checking view", "Camera view too dark or blocked",
                "Check lighting or clear any webcam cover."),
            "Initializing" => (OrbVisualState.Ready, PillTone.Ok, "Starting…", "Starting camera check",
                "Confirming view before revealing or entering monitoring."),
            "Paused" => (OrbVisualState.Paused, PillTone.Neutral, "Paused", "Monitoring is paused",
                "Camera is released. Click Resume protection whenever ready."),
            "Offline" => (OrbVisualState.Paused, PillTone.Attention, "Service stopped", "Background service not running",
                "Start the GAZE background service to enable automatic monitoring and global hotkeys."),
            _ => (OrbVisualState.Disabled, PillTone.Neutral, "Off", "Protection is off",
                "Enable protection to automatically cover your screen when you look away or someone approaches."),
        };

        if (_lastReducedMotion != reducedMotion)
        {
            _lastReducedMotion = reducedMotion;
            HeroOrb.ReducedMotion = reducedMotion;
        }
        if (_lastOrbState != orb)
        {
            _lastOrbState = orb;
            HeroOrb.OrbState = orb;
        }

        HeroPill.Tone = pillTone;
        HeroPill.Text = pillText;
        HeroHeadline.Text = headline;
        HeroSubtext.Text = subtitle;

        PrimaryProtectBtn.Content = isPaused
            ? "Resume protection"
            : isEnabled ? "Turn off protection" : "Enable protection";
        ManualPrivacyBtn.Content = isPrivacyCovered ? "Reveal screen" : "Privacy now";
        PauseCombo.Visibility = isEnabled && !isPaused ? Visibility.Visible : Visibility.Collapsed;

        // Summary cards
        var enabledRules = new List<string>(4);
        if (cfg.Protection.LookAway) enabledRules.Add("Look-away");
        if (cfg.Protection.HeadTurn) enabledRules.Add("Head-turn");
        if (cfg.Protection.Absence) enabledRules.Add("Absence");
        if (cfg.Protection.SecondaryPerson) enabledRules.Add("Nearby people");
        RulesSummaryText.Text = enabledRules.Count > 0 ? string.Join(" • ", enabledRules) : "All automatic rules off";

        CameraSummaryText.Text = $"{st.Camera.Name} • {st.Camera.State}";
        ShortcutsSummaryText.Text = $"Privacy now: {cfg.System.PrivacyHotkey}\nEmergency reveal: {cfg.System.EmergencyHotkey}";

        // Rebuild BannersStack only when banner inputs change (prevents periodic heartbeat layout thrash)
        string bannerSig = $"{_controller.IsAgentConnected}|{st.NeedsCalibration}|{cfg.Monitoring.Enabled}|{cfg.System.OnboardingCompleted}|{string.Join("\n", st.Banners)}";
        if (string.Equals(_lastBannerSignature, bannerSig, StringComparison.Ordinal))
            return;

        _lastBannerSignature = bannerSig;
        BannersStack.Children.Clear();
        if (!_controller.IsAgentConnected)
        {
            var offline = new GazeBanner
            {
                Tone = BannerTone.Warning,
                Title = "Background protection service is not running",
                Message = "Settings changes are saved locally. Start the service to activate hotkeys and overlay protection.",
                ActionText = "Start service",
                Margin = new Thickness(0, 0, 0, 8),
            };
            offline.ActionClicked += (_, _) => _controller.LaunchBackgroundAgent();
            BannersStack.Children.Add(offline);
        }

        if (st.NeedsCalibration && (cfg.Monitoring.Enabled || !cfg.System.OnboardingCompleted))
        {
            var calBanner = new GazeBanner
            {
                Tone = BannerTone.Info,
                Title = cfg.System.OnboardingCompleted ? "Calibration recommended" : "Complete setup & calibration",
                Message = "Run posture calibration so GAZE accurately learns your desk viewing angles.",
                ActionText = "Calibrate now",
                Margin = new Thickness(0, 0, 0, 8),
            };
            calBanner.ActionClicked += (_, _) =>
            {
                var wizard = new OnboardingWizardWindow(_controller, startStep: cfg.System.OnboardingCompleted ? 2 : (int?)null)
                {
                    Owner = Window.GetWindow(this),
                };
                wizard.ShowDialog();
                _controller.ReloadLocalCalibration();
                Refresh();
            };
            BannersStack.Children.Add(calBanner);
        }

        foreach (string msg in st.Banners)
        {
            BannersStack.Children.Add(new GazeBanner
            {
                Tone = BannerTone.Warning,
                Title = "Notice",
                Message = msg,
                Margin = new Thickness(0, 0, 0, 8),
            });
        }
    }

    private async void OnPrimaryProtectClick(object sender, RoutedEventArgs e)
    {
        string state = _controller.Status.EngineState;
        if (state == "Paused")
            await _controller.SendCommandAsync("Resume");
        else if (_controller.Settings.Monitoring.Enabled && state != "Disabled")
            await _controller.SendCommandAsync("DisableMonitoring");
        else
            await _controller.SendCommandAsync("EnableMonitoring");
    }

    private async void OnManualPrivacyClick(object sender, RoutedEventArgs e)
    {
        string state = _controller.Status.EngineState;
        if (state is "ManualPrivacy" or "PrivacyActive")
            await _controller.SendCommandAsync(state == "ManualPrivacy" ? "ManualPrivacyOff" : "EmergencyReveal");
        else
            await _controller.SendCommandAsync("ManualPrivacyOn");
    }

    private async void OnPauseSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressPauseCombo || PauseCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string tag)
            return;

        _suppressPauseCombo = true;
        PauseCombo.SelectedIndex = 0;
        _suppressPauseCombo = false;

        await _controller.SendCommandAsync("Pause", tag);
    }
}
