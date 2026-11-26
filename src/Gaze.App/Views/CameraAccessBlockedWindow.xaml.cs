using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Gaze.App.DesignSystem;
using Windows.Devices.Enumeration;

namespace Gaze.App.Views;

public partial class CameraAccessBlockedWindow : Window
{
    private readonly DispatcherTimer _pollTimer;

    public CameraAccessBlockedWindow()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            ThemeManager.ApplyWindowChrome(this, ThemeManager.CurrentIsDark);
            VerifyAccessStatus();
        };

        Activated += (_, _) => VerifyAccessStatus();

        _pollTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => VerifyAccessStatus(), Dispatcher);
        _pollTimer.Start();

        Closed += (_, _) => _pollTimer.Stop();
    }

    public static bool IsCameraAccessAllowed()
    {
        try
        {
            var status = DeviceAccessInformation.CreateFromDeviceClass(DeviceClass.VideoCapture).CurrentStatus;
            return status == DeviceAccessStatus.Allowed;
        }
        catch
        {
            // If API unavailable or unprompted, allow app to proceed to capture attempt
            return true;
        }
    }

    private void VerifyAccessStatus()
    {
        try
        {
            var status = DeviceAccessInformation.CreateFromDeviceClass(DeviceClass.VideoCapture).CurrentStatus;
            if (status == DeviceAccessStatus.Allowed)
            {
                _pollTimer.Stop();
                DialogResult = true;
                Close();
            }
            else if (status is DeviceAccessStatus.DeniedByUser or DeviceAccessStatus.DeniedBySystem)
            {
                PermissionPill.Tone = Controls.PillTone.Error;
                PermissionPill.Text = "Camera access: Blocked";
            }
            else
            {
                PermissionPill.Tone = Controls.PillTone.Neutral;
                PermissionPill.Text = "Checking camera access…";
            }
        }
        catch
        {
            // Fallback
        }
    }

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true });
        }
        catch { /* ignored */ }
    }

    private void OnRecheckClick(object sender, RoutedEventArgs e) => VerifyAccessStatus();
}
