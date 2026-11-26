using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Gaze.App.DesignSystem;
using Gaze.App.Services;
using Gaze.Core.Config;

namespace Gaze.App.Views.Pages;

public partial class SettingsPage : UserControl
{
    private readonly AppController _controller;
    private readonly DispatcherTimer _sliderDebounceTimer;
    private bool _loading;
    private bool _pendingSliderCommit;
    private string _currentCategory = "Detection";
    private int _tabTransitionGen;

    public SettingsPage(AppController controller)
    {
        _controller = controller;
        InitializeComponent();
        _sliderDebounceTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(40),
            DispatcherPriority.Background,
            async (_, _) =>
            {
                _sliderDebounceTimer!.Stop();
                if (_pendingSliderCommit)
                {
                    _pendingSliderCommit = false;
                    await CommitSettingsAsync();
                }
            },
            Dispatcher);

        Loaded += (_, _) => LoadFromController();
        Unloaded += async (_, _) =>
        {
            if (_pendingSliderCommit)
            {
                _sliderDebounceTimer.Stop();
                _pendingSliderCommit = false;
                await CommitSettingsAsync();
            }
        };
        _controller.StateUpdated += (_, _) => UpdateTelemetryAndCalib();
    }

    public void SelectCategory(string categoryName)
    {
        bool changed = !string.Equals(_currentCategory, categoryName, StringComparison.Ordinal);
        _currentCategory = categoryName;

        PanelDetection.Visibility = categoryName == "Detection" ? Visibility.Visible : Visibility.Collapsed;
        PanelOverlay.Visibility = categoryName == "Overlay" ? Visibility.Visible : Visibility.Collapsed;
        PanelPerformance.Visibility = categoryName == "Performance" ? Visibility.Visible : Visibility.Collapsed;
        PanelSystem.Visibility = categoryName == "System" ? Visibility.Visible : Visibility.Collapsed;
        PanelFailSafe.Visibility = categoryName == "FailSafe" ? Visibility.Visible : Visibility.Collapsed;
        PanelCalibration.Visibility = categoryName == "Calibration" ? Visibility.Visible : Visibility.Collapsed;

        HighlightTab(BtnTabDetection, categoryName == "Detection");
        HighlightTab(BtnTabOverlay, categoryName == "Overlay");
        HighlightTab(BtnTabPerformance, categoryName == "Performance");
        HighlightTab(BtnTabSystem, categoryName == "System");
        HighlightTab(BtnTabFailSafe, categoryName == "FailSafe");
        HighlightTab(BtnTabCalibration, categoryName == "Calibration");

        int gen = ++_tabTransitionGen;
        if (changed && IsLoaded && !ThemeManager.IsReducedMotion(_controller.Settings.Overlay.ReduceMotion))
        {
            CategoryStage.CacheMode = new BitmapCache { EnableClearType = true };
            CategorySlide.X = 12.0;
            var slide = new DoubleAnimation(12.0, 0.0, TimeSpan.FromMilliseconds(135))
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            };
            slide.Completed += (_, _) =>
            {
                if (_tabTransitionGen == gen)
                    CategoryStage.CacheMode = null;
            };
            CategorySlide.BeginAnimation(TranslateTransform.XProperty, slide);

            CategoryStage.Opacity = 0.25;
            var fade = new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            CategoryStage.BeginAnimation(OpacityProperty, fade);
        }
        else
        {
            CategoryStage.CacheMode = null;
            CategorySlide.BeginAnimation(TranslateTransform.XProperty, null);
            CategoryStage.BeginAnimation(OpacityProperty, null);
            CategorySlide.X = 0.0;
            CategoryStage.Opacity = 1.0;
        }
    }

    private static void HighlightTab(Button btn, bool active)
    {
        if (active)
        {
            btn.SetResourceReference(BorderBrushProperty, "FocusRingBrush");
            btn.FontWeight = FontWeights.SemiBold;
        }
        else
        {
            btn.SetResourceReference(BorderBrushProperty, "BorderDefaultBrush");
            btn.FontWeight = FontWeights.Normal;
        }
    }

    public void LoadFromController()
    {
        _loading = true;
        try
        {
            var s = _controller.Settings;

            // Detection
            SelectComboTag(PresetCombo, s.Sensitivity.Preset.ToString());
            LookAwayToggle.IsChecked = s.Protection.LookAway;
            HeadTurnToggle.IsChecked = s.Protection.HeadTurn;
            AbsenceToggle.IsChecked = s.Protection.Absence;
            SecondaryToggle.IsChecked = s.Protection.SecondaryPerson;
            SelectComboTag(GazeModeCombo, s.Protection.GazeMode.ToString());
            SelectComboTag(RangeCombo, s.Sensitivity.Secondary.DetectionRange.ToString());
            LookDelaySlider.Value = s.Sensitivity.LookAwayDelayMs;
            AbsentDelaySlider.Value = s.Sensitivity.AbsentDelayMs;
            LookDelayValue.Text = $"{s.Sensitivity.LookAwayDelayMs} ms";
            AbsentDelayValue.Text = $"{s.Sensitivity.AbsentDelayMs} ms";
            IgnoreZoneCountText.Text = $"{s.IgnoreZones.Count} zone(s)";

            // Overlay
            BlurSlider.Value = s.Overlay.BlurIntensity;
            DarkeningSlider.Value = s.Overlay.Darkening;
            BlurValueText.Text = $"{(int)Math.Round(s.Overlay.BlurIntensity * 100)}%";
            DarkeningValueText.Text = $"{(int)Math.Round(s.Overlay.Darkening * 100)}%";
            IndicatorToggle.IsChecked = s.Overlay.ShowIndicator;
            SelectComboTag(MessageStyleCombo, s.Overlay.MessageStyle.ToString());
            ActAnimToggle.IsChecked = s.Overlay.ActivationAnimation;
            RevealAnimToggle.IsChecked = s.Overlay.RevealAnimation;
            SelectComboTag(ReduceMotionCombo, s.Overlay.ReduceMotion.ToString());
            SelectComboTag(MultiMonCombo, s.Overlay.MultiMonitor.ToString());
            SelectComboTag(CaptureTierCombo, s.Overlay.CaptureTier.ToString());
            SyncPreviewCard();

            // Performance
            SelectComboTag(CamResCombo, s.Performance.CameraResolution.ToString());
            SelectComboTag(DetFreqCombo, s.Performance.DetectionFrequency.ToString());
            SelectComboTag(BatteryCombo, s.Performance.BatterySaver.ToString());
            SelectComboTag(DeviceCombo, s.Performance.InferenceDevice.ToString());
            AdaptiveToggle.IsChecked = s.Performance.AdaptiveMonitoring;

            // System
            SelectComboTag(ThemeCombo, s.System.Theme.ToString());
            StartWinToggle.IsChecked = s.Monitoring.StartWithWindows;
            SelectComboTag(CloseBehaviorCombo, s.Monitoring.CloseBehavior.ToString());
            ProtectResumeToggle.IsChecked = s.System.ProtectOnResume;
            PrivacyHotkeyRec.HotkeyText = s.System.PrivacyHotkey;
            EmergencyHotkeyRec.HotkeyText = s.System.EmergencyHotkey;
            EmPauseSlider.Value = s.System.EmergencyPauseMinutes;
            EmPauseValue.Text = $"{s.System.EmergencyPauseMinutes} min";

            // Fail-safe
            SelectComboTag(CamUnavailCombo, s.FailSafe.CameraUnavailableAction.ToString());
            SelectComboTag(OnOvlFailCombo, s.FailSafe.OnOverlayCannotCover.ToString());
            SelectComboTag(OnFatalCombo, s.FailSafe.OnAgentFatalWhileProtected.ToString());

            UpdateTelemetryAndCalib();
        }
        finally
        {
            _loading = false;
        }
    }

    private void UpdateTelemetryAndCalib()
    {
        var st = _controller.Status;
        TelemetrySummary.Text = $"Vision mode: {st.VisionMode} • Measured rate: {st.InferenceFps:F1} FPS";

        var cal = _controller.Calibration;
        CalibSummaryText.Text = cal is { IsValid: true }
            ? $"Calibrated on {cal.CreatedUtc.ToLocalTime():g}\nNeutral pose: Yaw {cal.Neutral.Yaw:F1}°, Pitch {cal.Neutral.Pitch:F1}° • Envelope Yaw [{cal.Envelope.YawMin:F0}°, {cal.Envelope.YawMax:F0}°]"
            : "No valid posture calibration profile saved yet. Calibration improves head-turn tolerance across desks and external monitors.";
    }

    private async Task CommitSettingsAsync()
    {
        if (_loading) return;
        var s = _controller.Settings;

        s.Protection.LookAway = LookAwayToggle.IsChecked == true;
        s.Protection.HeadTurn = HeadTurnToggle.IsChecked == true;
        s.Protection.Absence = AbsenceToggle.IsChecked == true;
        s.Protection.SecondaryPerson = SecondaryToggle.IsChecked == true;
        s.Protection.GazeMode = ReadEnumTag(GazeModeCombo, GazeMode.Off);
        s.Sensitivity.Secondary.DetectionRange = ReadEnumTag(RangeCombo, DetectionRange.Medium);
        s.Sensitivity.LookAwayDelayMs = (int)LookDelaySlider.Value;
        s.Sensitivity.AbsentDelayMs = (int)AbsentDelaySlider.Value;

        s.Overlay.BlurIntensity = (float)BlurSlider.Value;
        s.Overlay.Darkening = (float)DarkeningSlider.Value;
        s.Overlay.ShowIndicator = IndicatorToggle.IsChecked == true;
        s.Overlay.MessageStyle = ReadEnumTag(MessageStyleCombo, MessageStyle.Descriptive);
        s.Overlay.ActivationAnimation = ActAnimToggle.IsChecked == true;
        s.Overlay.RevealAnimation = RevealAnimToggle.IsChecked == true;
        s.Overlay.ReduceMotion = ReadEnumTag(ReduceMotionCombo, ReduceMotion.System);
        s.Overlay.MultiMonitor = ReadEnumTag(MultiMonCombo, MultiMonitorBehavior.AllDisplays);
        s.Overlay.CaptureTier = ReadEnumTag(CaptureTierCombo, CaptureTier.Auto);

        s.Performance.CameraResolution = ReadEnumTag(CamResCombo, CameraResolution.Auto);
        s.Performance.DetectionFrequency = ReadEnumTag(DetFreqCombo, DetectionFrequency.Auto);
        s.Performance.BatterySaver = ReadEnumTag(BatteryCombo, BatterySaverMode.Auto);
        s.Performance.InferenceDevice = ReadEnumTag(DeviceCombo, InferenceDevice.Cpu);
        s.Performance.AdaptiveMonitoring = AdaptiveToggle.IsChecked == true;

        s.Monitoring.StartWithWindows = StartWinToggle.IsChecked == true;
        try { Gaze.Platform.Processes.StartupRegistration.SetEnabled(s.Monitoring.StartWithWindows); } catch { }
        s.Monitoring.CloseBehavior = ReadEnumTag(CloseBehaviorCombo, CloseBehavior.MinimizeToTray);
        s.System.ProtectOnResume = ProtectResumeToggle.IsChecked == true;
        s.System.Theme = ReadEnumTag(ThemeCombo, AppTheme.System);
        s.System.PrivacyHotkey = PrivacyHotkeyRec.HotkeyText;
        s.System.EmergencyHotkey = EmergencyHotkeyRec.HotkeyText;
        s.System.EmergencyPauseMinutes = (int)EmPauseSlider.Value;

        s.FailSafe.CameraUnavailableAction = ReadEnumTag(CamUnavailCombo, CameraUnavailableAction.Protect);
        s.FailSafe.OnOverlayCannotCover = ReadEnumTag(OnOvlFailCombo, FailSafeAction.LockWorkstation);
        s.FailSafe.OnAgentFatalWhileProtected = ReadEnumTag(OnFatalCombo, FailSafeAction.LockWorkstation);

        SyncPreviewCard();
        await _controller.SaveAndPublishSettingsAsync();
    }

    private void SyncPreviewCard()
    {
        if (OverlayPreview == null) return;
        OverlayPreview.BlurIntensity = BlurSlider.Value;
        OverlayPreview.Darkening = DarkeningSlider.Value;
        OverlayPreview.ShowIndicator = IndicatorToggle.IsChecked == true;
        OverlayPreview.UseDiscreetText = ReadEnumTag(MessageStyleCombo, MessageStyle.Descriptive) == MessageStyle.Discreet;
    }

    private void OnCategoryClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string name)
            SelectCategory(name);
    }

    private async void OnPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var preset = ReadEnumTag(PresetCombo, SensitivityPreset.Balanced);
        if (preset != SensitivityPreset.Custom)
        {
            SensitivityPresets.ApplyPreset(_controller.Settings.Sensitivity, preset);
            _loading = true;
            LookDelaySlider.Value = _controller.Settings.Sensitivity.LookAwayDelayMs;
            AbsentDelaySlider.Value = _controller.Settings.Sensitivity.AbsentDelayMs;
            LookDelayValue.Text = $"{_controller.Settings.Sensitivity.LookAwayDelayMs} ms";
            AbsentDelayValue.Text = $"{_controller.Settings.Sensitivity.AbsentDelayMs} ms";
            SelectComboTag(RangeCombo, _controller.Settings.Sensitivity.Secondary.DetectionRange.ToString());
            _loading = false;
        }
        await CommitSettingsAsync();
    }

    private void ScheduleDebouncedSliderCommit()
    {
        _pendingSliderCommit = true;
        _sliderDebounceTimer.Stop();
        _sliderDebounceTimer.Start();
    }

    private void OnCustomDelaySliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || LookDelayValue == null || AbsentDelayValue == null) return;
        LookDelayValue.Text = $"{(int)LookDelaySlider.Value} ms";
        AbsentDelayValue.Text = $"{(int)AbsentDelaySlider.Value} ms";

        _loading = true;
        _controller.Settings.Sensitivity.Preset = SensitivityPreset.Custom;
        SelectComboTag(PresetCombo, nameof(SensitivityPreset.Custom));
        _loading = false;

        ScheduleDebouncedSliderCommit();
    }

    private void OnOverlaySliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || BlurValueText == null || DarkeningValueText == null) return;
        BlurValueText.Text = $"{(int)Math.Round(BlurSlider.Value * 100)}%";
        DarkeningValueText.Text = $"{(int)Math.Round(DarkeningSlider.Value * 100)}%";
        SyncPreviewCard();
        ScheduleDebouncedSliderCommit();
    }

    private void OnEmPauseChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || EmPauseValue == null) return;
        EmPauseValue.Text = $"{(int)EmPauseSlider.Value} min";
        ScheduleDebouncedSliderCommit();
    }

    private async void OnThemeComboChanged(object sender, SelectionChangedEventArgs e) => await CommitSettingsAsync();
    private async void OnAnySettingChanged(object sender, RoutedEventArgs e) => await CommitSettingsAsync();
    private async void OnAnyComboChanged(object sender, SelectionChangedEventArgs e) => await CommitSettingsAsync();
    private async void OnHotkeyChanged(object? sender, string chord) => await CommitSettingsAsync();

    private async void OnAddSampleIgnoreZoneClick(object sender, RoutedEventArgs e)
    {
        _controller.Settings.IgnoreZones.Add(new IgnoreZone { X = 0.02f, Y = 0.02f, Width = 0.18f, Height = 0.25f, Label = $"Zone {_controller.Settings.IgnoreZones.Count + 1}" });
        IgnoreZoneCountText.Text = $"{_controller.Settings.IgnoreZones.Count} zone(s)";
        await CommitSettingsAsync();
    }

    private async void OnClearIgnoreZonesClick(object sender, RoutedEventArgs e)
    {
        _controller.Settings.IgnoreZones.Clear();
        IgnoreZoneCountText.Text = "0 zone(s)";
        await CommitSettingsAsync();
    }

    private void OnRunCalibrationWizardClick(object sender, RoutedEventArgs e)
    {
        var wizard = new OnboardingWizardWindow(_controller, startStep: 2)
        {
            Owner = Window.GetWindow(this),
        };
        wizard.ShowDialog();
        _controller.ReloadLocalCalibration();
        LoadFromController();
    }

    private async void OnClearCalibrationClick(object sender, RoutedEventArgs e)
    {
        await _controller.SendCommandAsync("ClearCalibration");
        _controller.ReloadLocalCalibration();
        UpdateTelemetryAndCalib();
        CalibSummaryText.Text = "Saved calibration cleared. Defaults remain active.";
    }

    private static void SelectComboTag(ComboBox combo, string tag)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }

    private static T ReadEnumTag<T>(ComboBox combo, T fallback) where T : struct, Enum
    {
        if (combo.SelectedItem is ComboBoxItem item && item.Tag is string tag && Enum.TryParse<T>(tag, out var parsed))
            return parsed;
        return fallback;
    }
}
