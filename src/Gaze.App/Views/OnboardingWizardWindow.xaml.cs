using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gaze.App.DesignSystem;
using Gaze.App.Services;
using Gaze.Core.Config;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Preview;
using Gaze.Ipc.Transport;
using Windows.Devices.Enumeration;
using Windows.Media.Capture.Frames;

namespace Gaze.App.Views;

public partial class OnboardingWizardWindow : Window
{
    private readonly AppController _controller;
    private readonly string[] _calibSteps = ["Neutral", "Left", "Right", "Up", "Down", "Keyboard"];
    private static readonly string[] s_stepLabels =
    [
        "Welcome",
        "Privacy",
        "Camera",
        "Alignment",
        "Calibration",
        "Safety test",
        "Sensitivity",
        "Ready",
    ];

    private int _step;
    private int _calibStageIdx;
    private bool _calibRunning;
    private bool _calibrationSucceeded;
    private bool _testCompleted;
    private bool _finishedCleanly;
    private bool _isExporting;

    private PreviewRingBuffer? _previewReader;
    private readonly byte[] _previewRgb = new byte[PreviewRingBuffer.MaxFrameBytes];
    private WriteableBitmap? _previewBmp;
    private long _lastPreviewSeq;
    private DispatcherTimer? _previewTimer;
    private string? _activeRingName;
    private bool _suppressCamCombo;
    private int _stepTransitionGen;

    private sealed record CamEntry(string Id, string Label, bool PureColor);

    public OnboardingWizardWindow(AppController controller, int? startStep = null)
    {
        _controller = controller;
        InitializeComponent();

        _step = Math.Clamp(startStep ?? controller.Settings.System.OnboardingLastStep, 0, 7);
        _controller.CalibrationProgressReceived += OnCalibProgressReceived;
        _controller.CalibrationResultReceived += OnCalibResultReceived;
        _controller.UiEventReceived += OnUiEventReceived;

        Loaded += (_, _) =>
        {
            ThemeManager.ApplyWindowChrome(this, ThemeManager.CurrentIsDark);
            if (CameraCombo.Items.Count == 0)
            {
                CameraCombo.Items.Add(new ComboBoxItem { Content = "Detecting cameras…", Tag = "" });
                CameraCombo.SelectedIndex = 0;
            }
            ApplyStepUi(animate: false);
            _ = LoadCameraAccessAndDevicesAsync();
        };
        Activated += (_, _) =>
        {
            if (_step == 2)
                _ = LoadCameraAccessAndDevicesAsync();
        };
        Closing += async (_, _) => await CleanupAsync();
    }

    public bool CompletedNormally => _finishedCleanly;

    public void JumpToStepForExport(int step)
    {
        _isExporting = true;
        _step = Math.Clamp(step, 0, 7);
        ApplyStepUi(animate: false);
        _isExporting = false;
    }

    public void ExportSnapshot(string path, int dpi = 144)
    {
        _isExporting = true;
        ThemeManager.PrepareSnapshotSurface(this, ThemeManager.CurrentIsDark);
        WizardRoot.Background = Background;
        try
        {
            UpdateLayout();
            double w = WizardRoot.ActualWidth > 10 ? WizardRoot.ActualWidth : (ActualWidth > 10 ? ActualWidth : Width);
            double h = WizardRoot.ActualHeight > 10 ? WizardRoot.ActualHeight : (ActualHeight > 10 ? ActualHeight : Height);
            double scale = dpi / 96.0;
            int pxW = Math.Max(1, (int)Math.Ceiling(w * scale));
            int pxH = Math.Max(1, (int)Math.Ceiling(h * scale));

            TextOptions.SetTextRenderingMode(WizardRoot, TextRenderingMode.Grayscale);
            WizardRoot.Measure(new Size(w, h));
            WizardRoot.Arrange(new Rect(0, 0, w, h));
            WizardRoot.UpdateLayout();

            var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            rtb.Render(WizardRoot);
            WizardRoot.ClearValue(TextOptions.TextRenderingModeProperty);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var fs = File.Create(path);
            encoder.Save(fs);
        }
        finally
        {
            WizardRoot.ClearValue(System.Windows.Controls.Panel.BackgroundProperty);
            ThemeManager.RestoreLiveSurface(this);
            _isExporting = false;
        }
    }

    private void ApplyStepUi(bool animate, bool forward = true)
    {
        UIElement[] steps =
        [
            Step0Welcome, Step1Privacy, Step2Camera, Step3Position,
            Step4Calibrate, Step5SafetyTest, Step6Sensitivity, Step7Finish
        ];
        for (int i = 0; i < steps.Length; i++)
            steps[i].Visibility = i == _step ? Visibility.Visible : Visibility.Collapsed;

        AnimateStepProgress(_step + 1);
        string stepName = _step < s_stepLabels.Length ? s_stepLabels[_step] : "";
        StepPill.Text = $"Step {_step + 1} of {steps.Length} · {stepName}";

        BackBtn.Visibility = _step > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Content = _step == steps.Length - 1 ? "Finish" : "Continue";

        if (animate && !_isExporting && !ThemeManager.IsReducedMotion(_controller.Settings.Overlay.ReduceMotion))
        {
            AnimateStepTransition(forward);
        }

        // Persist resumable onboarding position (§M9 interrupted recovery)
        if (!_finishedCleanly && !_isExporting)
        {
            _controller.Settings.System.OnboardingLastStep = _step;
            _ = _controller.SaveAndPublishSettingsAsync();
        }

        if (_step == 2 && !_isExporting)
            _ = LoadCameraAccessAndDevicesAsync();

        if (_step == 3)
        {
            StartPreviewBtn.IsEnabled = true;
            StopPreviewBtn.IsEnabled = false;
        }
        else if (!_isExporting)
        {
            _ = StopLivePreviewAsync();
        }

        if (_step != 4 && _calibRunning && !_isExporting)
        {
            _calibRunning = false;
            _ = _controller.SendCommandAsync("StopCalibration");
        }

        if (_step != 5 && !_isExporting)
        {
            _ = _controller.SendCommandAsync("CancelOnboardingTest");
        }

        // Calibration and Safety Test are required in production (Keyboard step only can be skipped).
        // Headless test automation (--pipe-suffix) can exercise navigation cleanly.
        bool isTestAutomation = !string.IsNullOrEmpty(_controller.PipeSuffix);
        if (_step == 4)
            NextBtn.IsEnabled = _calibrationSucceeded || isTestAutomation;
        else if (_step == 5)
            NextBtn.IsEnabled = _testCompleted || isTestAutomation;
        else
            NextBtn.IsEnabled = true;

        if (_step == 6)
            SyncPresetRadios();

        if (_step == 7)
        {
            EnableNowToggle.IsEnabled = (_calibrationSucceeded && _testCompleted) || isTestAutomation;
            EnableNowToggle.IsChecked = (_calibrationSucceeded && _testCompleted) || isTestAutomation;
            StartWithWindowsToggle.IsChecked = _controller.Settings.Monitoring.StartWithWindows;
            SummaryHotkeysText.Text =
                $"Manual privacy: {_controller.Settings.System.PrivacyHotkey}   ·   Emergency reveal: {_controller.Settings.System.EmergencyHotkey}";
        }
    }

    private void AnimateStepProgress(double target)
    {
        if (_isExporting || ThemeManager.IsReducedMotion(_controller.Settings.Overlay.ReduceMotion))
        {
            StepProgressBar.BeginAnimation(ProgressBar.ValueProperty, null);
            StepProgressBar.Value = target;
            return;
        }

        var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
        };
        StepProgressBar.BeginAnimation(ProgressBar.ValueProperty, anim);
    }

    private void AnimateStepTransition(bool forward)
    {
        int gen = ++_stepTransitionGen;
        StepStageGrid.CacheMode = new BitmapCache { EnableClearType = true };
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0.22, 1.0, TimeSpan.FromMilliseconds(125)) { EasingFunction = ease };
        var slide = new DoubleAnimation(forward ? 14.0 : -14.0, 0.0, TimeSpan.FromMilliseconds(155)) { EasingFunction = ease };
        slide.Completed += (_, _) =>
        {
            if (_stepTransitionGen == gen)
                StepStageGrid.CacheMode = null;
        };
        StepStageGrid.BeginAnimation(OpacityProperty, fade);
        StageSlideTransform.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private void AnimateCalibProgress(double target)
    {
        if (target <= 0.001 || ThemeManager.IsReducedMotion(_controller.Settings.Overlay.ReduceMotion))
        {
            CalibBar.BeginAnimation(ProgressBar.ValueProperty, null);
            CalibBar.Value = target;
            return;
        }

        var anim = new DoubleAnimation(Math.Clamp(target, 0.0, 1.0), TimeSpan.FromMilliseconds(55))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        CalibBar.BeginAnimation(ProgressBar.ValueProperty, anim);
    }

    private async Task LoadCameraAccessAndDevicesAsync()
    {
        try
        {
            var access = DeviceAccessInformation.CreateFromDeviceClass(DeviceClass.VideoCapture).CurrentStatus;
            switch (access)
            {
                case DeviceAccessStatus.Allowed:
                    CamPermissionPill.Tone = Controls.PillTone.Ok;
                    CamPermissionPill.Text = "Allowed";
                    CamPermissionHint.Text = "Desktop apps can access your camera.";
                    break;
                case DeviceAccessStatus.DeniedByUser:
                case DeviceAccessStatus.DeniedBySystem:
                    CamPermissionPill.Tone = Controls.PillTone.Error;
                    CamPermissionPill.Text = "Blocked";
                    CamPermissionHint.Text = "Enable \"Let desktop apps access your camera\" in Windows Settings.";
                    break;
                default:
                    CamPermissionPill.Tone = Controls.PillTone.Attention;
                    CamPermissionPill.Text = "Not checked yet";
                    CamPermissionHint.Text = "Windows will confirm permission when preview starts.";
                    break;
            }
        }
        catch
        {
            CamPermissionPill.Tone = Controls.PillTone.Neutral;
            CamPermissionPill.Text = "Managed by Windows";
        }

        try
        {
            bool includeAll = ShowAllCamsCheck.IsChecked == true;
            var groups = await MediaFrameSourceGroup.FindAllAsync().AsTask();
            var entries = new List<CamEntry>();
            foreach (var g in groups)
            {
                bool pureColor = g.SourceInfos.Count > 0 && g.SourceInfos.All(s => s.SourceKind == MediaFrameSourceKind.Color);
                if (!includeAll && !pureColor)
                    continue;
                entries.Add(new CamEntry(g.Id, g.DisplayName, pureColor));
            }
            if (entries.Count == 0)
            {
                foreach (var g in groups)
                    entries.Add(new CamEntry(g.Id, g.DisplayName, false));
            }

            _suppressCamCombo = true;
            CameraCombo.Items.Clear();
            CameraCombo.Items.Add(new ComboBoxItem { Content = "Default camera (Automatic)", Tag = "" });
            int selectedIdx = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var c = entries[i];
                CameraCombo.Items.Add(new ComboBoxItem { Content = c.Label, Tag = c.Id });
                if (!string.IsNullOrEmpty(_controller.Settings.System.CameraId) &&
                    string.Equals(_controller.Settings.System.CameraId, c.Id, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIdx = i + 1;
                }
            }
            CameraCombo.SelectedIndex = selectedIdx;
            _suppressCamCombo = false;
        }
        catch
        {
            _suppressCamCombo = true;
            CameraCombo.Items.Clear();
            CameraCombo.Items.Add(new ComboBoxItem { Content = "Default system camera", Tag = "" });
            CameraCombo.SelectedIndex = 0;
            _suppressCamCombo = false;
        }
    }

    private async Task StartLivePreviewAsync()
    {
        if (_activeRingName != null) return;
        _controller.LaunchBackgroundAgent();

        _activeRingName = PipeNames.GetPreviewRingName($"onb_{Environment.ProcessId}_{Guid.NewGuid():N}"[..14]);
        PreviewPlaceholderText.Text = "Starting camera…";
        PreviewEmptyOverlay.Visibility = Visibility.Visible;
        PositionStatusText.Text = "Waiting for camera frames…";

        _previewTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => PollPreviewRing(), Dispatcher);
        _previewTimer.Start();

        await _controller.SendCommandAsync("StartPreview", _activeRingName);
        await _controller.SendCommandAsync("StartCalibration", "Position");
    }

    private async Task StopLivePreviewAsync()
    {
        if (_previewTimer != null)
        {
            _previewTimer.Stop();
            _previewTimer = null;
        }
        _previewReader?.Dispose();
        _previewReader = null;
        _lastPreviewSeq = 0;
        if (_activeRingName != null)
        {
            _activeRingName = null;
            await _controller.SendCommandAsync("StopPreview");
            await _controller.SendCommandAsync("StopCalibration");
        }
        PreviewEmptyOverlay.Visibility = Visibility.Visible;
        PreviewPlaceholderText.Text = "Camera preview is off";
        PrimaryFaceRect.Visibility = Visibility.Collapsed;
        PositionStatusText.Text = "Start the preview to check lighting and framing.";
    }

    private void PollPreviewRing()
    {
        if (string.IsNullOrEmpty(_activeRingName)) return;
        try
        {
            _previewReader ??= PreviewRingBuffer.OpenReader(_activeRingName);
            if (_previewReader.TryReadFrame(_lastPreviewSeq, out long seq, out int w, out int h, _previewRgb, out int bytesRead) && bytesRead >= w * h * 3)
            {
                _lastPreviewSeq = seq;
                if (_previewBmp == null || _previewBmp.PixelWidth != w || _previewBmp.PixelHeight != h)
                {
                    _previewBmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Rgb24, null);
                    PreviewImage.Source = _previewBmp;
                    PreviewEmptyOverlay.Visibility = Visibility.Collapsed;
                }
                _previewBmp.WritePixels(new Int32Rect(0, 0, w, h), _previewRgb, w * 3, 0);
            }
        }
        catch
        {
            // Writer may still be opening in GAZE.Vision
        }
    }

    private void OnCalibProgressReceived(object? sender, CalibrationProgressMessage m)
    {
        if (_step == 3)
        {
            if (m.FaceCount > 0 && m.FaceW > 0.01f)
            {
                PrimaryFaceRect.Visibility = Visibility.Visible;
                Canvas.SetLeft(PrimaryFaceRect, m.FaceX * 320.0);
                Canvas.SetTop(PrimaryFaceRect, m.FaceY * 240.0);
                PrimaryFaceRect.Width = m.FaceW * 320.0;
                PrimaryFaceRect.Height = m.FaceH * 240.0;
            }
            else
            {
                PrimaryFaceRect.Visibility = Visibility.Collapsed;
            }

            PositionStatusText.Text = !string.IsNullOrWhiteSpace(m.StatusText)
                ? m.StatusText
                : (m.Quality >= 0.45f && m.FaceCount == 1 ? "Framing looks good — click Continue." : "Center your face inside the oval.");
            PositionMetricsText.Text = $"Faces detected: {m.FaceCount}  |  Quality: {m.Quality:P0}  |  Yaw: {m.Yaw:F1}°  Pitch: {m.Pitch:F1}°";
        }
        else if (_step == 4 && _calibRunning)
        {
            if (!string.Equals(m.StepId, _calibSteps[Math.Clamp(_calibStageIdx, 0, _calibSteps.Length - 1)], StringComparison.OrdinalIgnoreCase))
                return;

            AnimateCalibProgress(m.Progress);
            CalibLiveAnglesText.Text =
                $"Step: {m.StepId}   Samples: {m.GoodFrames}/{m.TargetFrames}   Yaw: {m.Yaw:F1}°   Pitch: {m.Pitch:F1}°   Quality: {m.Quality:P0}   Faces: {m.FaceCount}";

            if (string.Equals(m.StepState, "Failed", StringComparison.OrdinalIgnoreCase))
            {
                _calibRunning = false;
                CalibStepBadgeText.Text = "Retry needed";
                CalibInstructionText.Text = "Step timed out before collecting enough steady frames.";
                CalibErrorReasonText.Text = string.IsNullOrWhiteSpace(m.StatusText)
                    ? "Keep your gaze steady and try again."
                    : m.StatusText;
                CalibErrorReasonText.Visibility = Visibility.Visible;
                RetryCalibStepBtn.Visibility = Visibility.Visible;
                StartCalibStepBtn.Visibility = Visibility.Collapsed;
                return;
            }

            if (!string.IsNullOrWhiteSpace(m.StatusText))
                CalibInstructionText.Text = m.StatusText;

            if (string.Equals(m.StepState, "Completed", StringComparison.OrdinalIgnoreCase) || m.Progress >= 1.0f)
            {
                _calibStageIdx++;
                if (_calibStageIdx < _calibSteps.Length)
                {
                    _ = AdvanceCalibStepAsync();
                }
                else
                {
                    _calibRunning = false;
                    _ = _controller.SendCommandAsync("StartCalibration", "Complete");
                }
            }
        }
    }

    private void OnCalibResultReceived(object? sender, CalibrationResultMessage res)
    {
        _calibRunning = false;
        if (res.Success)
        {
            _calibrationSucceeded = true;
            NextBtn.IsEnabled = true;
            CalibErrorReasonText.Visibility = Visibility.Collapsed;
            RetryCalibStepBtn.Visibility = Visibility.Collapsed;
            StartCalibStepBtn.Visibility = Visibility.Collapsed;
            SkipKeyboardBtn.Visibility = Visibility.Collapsed;
            KeyboardSkipNoticeText.Visibility = Visibility.Collapsed;
            CalibStepBadgeText.Text = "Done";
            CalibStepTitle.Text = "Calibration complete";
            CalibInstructionText.Text = res.KeyboardCalibrated
                ? "Your posture and keyboard glance range have been saved."
                : "Required screen edges saved (keyboard glance skipped).";
            CalibBar.BeginAnimation(ProgressBar.ValueProperty, null);
            CalibBar.Value = 1.0;
            CalibResultBanner.Visibility = Visibility.Visible;
            CalibResultBanner.Title = res.KeyboardCalibrated ? "Posture calibrated" : "Required posture calibrated (keyboard skipped)";
            CalibResultBanner.Message = res.KeyboardCalibrated
                ? "Calibration is stored locally as numbers only."
                : "Keyboard glances were skipped and may be treated as looking away.";
            CalibLiveAnglesText.Text =
                $"Saved Neutral=({res.NeutralYaw:F1}°, {res.NeutralPitch:F1}°)  Yaw=[{res.YawMin:F0}°, {res.YawMax:F0}°]  Pitch=[{res.PitchMin:F0}°, {res.PitchMax:F0}°]  Keyboard={res.KeyboardCalibrated}";
        }
        else
        {
            _calibrationSucceeded = false;
            NextBtn.IsEnabled = false;
            CalibStepBadgeText.Text = "Retry needed";
            RetryCalibStepBtn.Visibility = Visibility.Visible;
            StartCalibStepBtn.Visibility = Visibility.Collapsed;
            CalibErrorReasonText.Visibility = Visibility.Visible;
            CalibErrorReasonText.Text = string.IsNullOrWhiteSpace(res.ErrorMessage)
                ? "Not enough steady frames were captured. Click Retry step."
                : res.ErrorMessage;
            CalibInstructionText.Text = "Calibration needs another try on this step.";
        }
    }

    private void OnUiEventReceived(object? sender, UiEventMessage evt)
    {
        if (_step != 5 || evt.EventType != "OnboardingTestState")
            return;

        switch (evt.Detail)
        {
            case "Covered":
                TestOverlayStatusText.Text = "Privacy screen active — look back at your monitor to clear it.";
                break;
            case "Revealed":
                _testCompleted = true;
                NextBtn.IsEnabled = true;
                TestOverlayStatusText.Text = "Test complete — the screen protected and cleared automatically.";
                break;
            case "TimeoutCleared":
                _testCompleted = true;
                NextBtn.IsEnabled = true;
                TestOverlayStatusText.Text = "Cleared safely after 10 seconds — click Start test to retry or Continue.";
                break;
            case "EmergencyCleared":
                _testCompleted = true;
                NextBtn.IsEnabled = true;
                TestOverlayStatusText.Text = "Emergency reveal worked — click Continue when ready.";
                break;
        }
    }

    private async void OnStartCalibrationClick(object sender, RoutedEventArgs e)
    {
        _controller.LaunchBackgroundAgent();
        _calibStageIdx = 0;
        _calibRunning = true;
        _calibrationSucceeded = false;
        NextBtn.IsEnabled = false;
        CalibErrorReasonText.Visibility = Visibility.Collapsed;
        RetryCalibStepBtn.Visibility = Visibility.Collapsed;
        StartCalibStepBtn.IsEnabled = false;
        CalibResultBanner.Visibility = Visibility.Collapsed;
        await _controller.SendCommandAsync("StartCalibration", "Reset");
        await AdvanceCalibStepAsync();
    }

    private async void OnRetryCurrentStepClick(object sender, RoutedEventArgs e)
    {
        _calibRunning = true;
        RetryCalibStepBtn.Visibility = Visibility.Collapsed;
        CalibErrorReasonText.Visibility = Visibility.Collapsed;
        await AdvanceCalibStepAsync();
    }

    private async void OnRestartCalibrationClick(object sender, RoutedEventArgs e)
    {
        _calibRunning = false;
        _calibStageIdx = 0;
        _calibrationSucceeded = false;
        NextBtn.IsEnabled = false;
        CalibBar.BeginAnimation(ProgressBar.ValueProperty, null);
        CalibBar.Value = 0;
        StartCalibStepBtn.Visibility = Visibility.Visible;
        StartCalibStepBtn.IsEnabled = true;
        RetryCalibStepBtn.Visibility = Visibility.Collapsed;
        SkipKeyboardBtn.Visibility = Visibility.Collapsed;
        KeyboardSkipNoticeText.Visibility = Visibility.Collapsed;
        CalibStepBadgeText.Text = "Not started";
        CalibStepTitle.Text = "1 of 6 · Look at the center of your screen";
        CalibInstructionText.Text = "Click Start calibration and follow each direction briefly.";
        CalibErrorReasonText.Visibility = Visibility.Collapsed;
        CalibResultBanner.Visibility = Visibility.Collapsed;
        await _controller.SendCommandAsync("StopCalibration");
    }

    private async void OnSkipKeyboardClick(object sender, RoutedEventArgs e)
    {
        _calibRunning = false;
        SkipKeyboardBtn.Visibility = Visibility.Collapsed;
        RetryCalibStepBtn.Visibility = Visibility.Collapsed;
        CalibErrorReasonText.Visibility = Visibility.Collapsed;
        await _controller.SendCommandAsync("StartCalibration", "SkipKeyboard");
    }

    private async Task AdvanceCalibStepAsync()
    {
        string step = _calibSteps[_calibStageIdx];
        CalibStepBadgeText.Text = $"{_calibStageIdx + 1} of {_calibSteps.Length}";
        CalibStepTitle.Text = step switch
        {
            "Neutral" => "1 of 6 · Look at the center of your screen",
            "Left" => "2 of 6 · Glance toward the left edge of your screen",
            "Right" => "3 of 6 · Glance toward the right edge of your screen",
            "Up" => "4 of 6 · Glance toward the top edge of your screen",
            "Down" => "5 of 6 · Glance toward the bottom edge of your screen",
            "Keyboard" => "6 of 6 · Glance down toward your keyboard",
            _ => step,
        };
        CalibInstructionText.Text = step == "Keyboard"
            ? "Look down toward your keyboard for about 1 second."
            : "Hold comfortably for a moment until the bar completes.";
        CalibBar.BeginAnimation(ProgressBar.ValueProperty, null);
        CalibBar.Value = 0;
        CalibErrorReasonText.Visibility = Visibility.Collapsed;
        RetryCalibStepBtn.Visibility = Visibility.Collapsed;

        // Only the optional Keyboard step exposes Skip for now (ADR-024)
        bool isKeyboard = step == "Keyboard";
        SkipKeyboardBtn.Visibility = isKeyboard ? Visibility.Visible : Visibility.Collapsed;
        KeyboardSkipNoticeText.Visibility = isKeyboard ? Visibility.Visible : Visibility.Collapsed;

        await _controller.SendCommandAsync("StartCalibration", step);
    }

    private async void OnTestOverlayClick(object sender, RoutedEventArgs e)
    {
        _controller.LaunchBackgroundAgent();
        TestOverlayStatusText.Text = "Look away from your monitor now to trigger protection (auto-clears in 10 seconds)…";
        await _controller.SendCommandAsync("TestOnboardingOverlay");
    }

    private async void OnStartPreviewClick(object sender, RoutedEventArgs e)
    {
        StartPreviewBtn.IsEnabled = false;
        StopPreviewBtn.IsEnabled = true;
        await StartLivePreviewAsync();
    }

    private async void OnStopPreviewClick(object sender, RoutedEventArgs e)
    {
        StartPreviewBtn.IsEnabled = true;
        StopPreviewBtn.IsEnabled = false;
        await StopLivePreviewAsync();
    }

    private void OnOpenCamPrivacySettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true });
        }
        catch { /* ignore on restricted SKU */ }
    }

    private void OnRefreshCamerasClick(object sender, RoutedEventArgs e) => _ = LoadCameraAccessAndDevicesAsync();
    private void OnShowAllCamsToggled(object sender, RoutedEventArgs e) => _ = LoadCameraAccessAndDevicesAsync();

    private void OnCameraComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressCamCombo) return;
        if (CameraCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
        {
            _controller.Settings.System.CameraId = string.IsNullOrWhiteSpace(id) ? null : id;
            _ = _controller.SaveAndPublishSettingsAsync();
        }
    }

    private void SyncPresetRadios()
    {
        switch (_controller.Settings.Sensitivity.Preset)
        {
            case SensitivityPreset.Relaxed: PresetRelaxedRadio.IsChecked = true; break;
            case SensitivityPreset.Strict: PresetStrictRadio.IsChecked = true; break;
            default: PresetBalancedRadio.IsChecked = true; break;
        }
    }

    private void CommitPresetStep()
    {
        var chosen = PresetRelaxedRadio.IsChecked == true ? SensitivityPreset.Relaxed
            : PresetStrictRadio.IsChecked == true ? SensitivityPreset.Strict
            : SensitivityPreset.Balanced;
        SensitivityPresets.ApplyPreset(_controller.Settings.Sensitivity, chosen);
        _ = _controller.SaveAndPublishSettingsAsync();
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_step > 0)
        {
            _step--;
            ApplyStepUi(animate: true, forward: false);
        }
    }

    private async void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step == 6)
            CommitPresetStep();

        if (_step < 7)
        {
            _step++;
            ApplyStepUi(animate: true, forward: true);
            return;
        }

        // Step 7: Finish setup!
        bool enableMonitoring = EnableNowToggle.IsChecked == true;
        bool startWithWin = StartWithWindowsToggle.IsChecked == true;

        _controller.Settings.Monitoring.Enabled = enableMonitoring;
        _controller.Settings.Monitoring.StartWithWindows = startWithWin;
        _controller.Settings.System.OnboardingCompleted = true;
        _controller.Settings.System.OnboardingLastStep = 0;
        await _controller.SaveAndPublishSettingsAsync();

        try { Gaze.Platform.Processes.StartupRegistration.SetEnabled(startWithWin); } catch { }

        if (enableMonitoring)
        {
            _controller.LaunchBackgroundAgent();
            await _controller.SendCommandAsync("EnableMonitoring");
        }

        _finishedCleanly = true;
        Close();
    }

    private async Task CleanupAsync()
    {
        _controller.CalibrationProgressReceived -= OnCalibProgressReceived;
        _controller.CalibrationResultReceived -= OnCalibResultReceived;
        _controller.UiEventReceived -= OnUiEventReceived;
        await StopLivePreviewAsync();
        await _controller.SendCommandAsync("CancelOnboardingTest");
    }
}
