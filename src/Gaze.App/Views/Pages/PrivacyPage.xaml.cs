using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Gaze.App.Services;
using Microsoft.Win32;

namespace Gaze.App.Views.Pages;

public partial class PrivacyPage : UserControl
{
    private readonly AppController _controller;

    public PrivacyPage(AppController controller)
    {
        _controller = controller;
        InitializeComponent();
        DataPathText.Text = _controller.DataDirectory;
        Loaded += (_, _) => DataPathText.Text = _controller.DataDirectory;
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json",
            FileName = "gaze-settings.json",
        };
        if (dlg.ShowDialog() == true)
        {
            _controller.ExportSettings(dlg.FileName);
            FeedbackBanner.Title = "Settings exported";
            FeedbackBanner.Message = $"Saved settings snapshot to {dlg.FileName}.";
            FeedbackBanner.Visibility = Visibility.Visible;
        }
    }

    private void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_controller.DataDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", _controller.DataDirectory) { UseShellExecute = true });
    }

    private async void OnDeleteAllClick(object sender, RoutedEventArgs e)
    {
        await _controller.DeleteAllDataAsync();
        FeedbackBanner.Title = "Local data deleted";
        FeedbackBanner.Message = "Settings, calibration, and log files were deleted and preferences reset to defaults.";
        FeedbackBanner.Visibility = Visibility.Visible;
    }
}
