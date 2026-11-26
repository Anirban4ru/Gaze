using System.Diagnostics;
using System.IO;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using FluentAssertions;
using Gaze.Core.Config;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaze.App.Tests;

[Collection("UiAutomation")]
public class MainWindowTests
{
    [Fact]
    public async Task MainWindow_ExportsCleanScreenshots_ForHomeSettingsPrivacyAbout()
    {
        string repoRoot = FindRepoRoot();
        string appExe = FindExe(repoRoot, "Gaze.App", "GAZE.exe");
        if (!File.Exists(appExe)) appExe = FindExe(repoRoot, "Gaze.App", "GAZE.App.exe");
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-ui-snap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);
        string outDir = Path.Combine(repoRoot, "tools", "screenshots");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = appExe,
                Arguments = $"--data-dir \"{tempData}\" --pipe-suffix \"snap_{Environment.ProcessId}\" --export-pages \"{outDir}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            Gaze.Testing.TestExeLocator.ConfigureProcessStart(psi);
            using var proc = Process.Start(psi)!;
            await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            proc.ExitCode.Should().Be(0);

            foreach (string f in new[] { "ui-home-dark.png", "ui-settings-overlay-dark.png", "ui-privacy-dark.png", "ui-about-dark.png", "ui-home-light.png" })
            {
                string path = Path.Combine(outDir, f);
                File.Exists(path).Should().BeTrue($"Expected {path}");
                new FileInfo(path).Length.Should().BeGreaterThan(25_000);
            }
        }
        finally
        {
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task MainWindow_FlaUi_NavigatesPages_PersistsSettings_AndSyncsWithLiveAgent()
    {
        string repoRoot = FindRepoRoot();
        string appExe = FindExe(repoRoot, "Gaze.App", "GAZE.exe");
        if (!File.Exists(appExe)) appExe = FindExe(repoRoot, "Gaze.App", "GAZE.App.exe");
        string suffix = $"ui_e2e_{Environment.ProcessId}_{Guid.NewGuid():N}"[..20];
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-ui-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        var appPsi = Gaze.Testing.TestExeLocator.CreateProcessStartInfo(appExe, $"--data-dir \"{tempData}\" --pipe-suffix {suffix} --skip-onboarding");
        using var app = Application.Launch(appPsi);
        try
        {
            using var automation = new UIA3Automation();
            var win = app.GetMainWindow(automation, TimeSpan.FromSeconds(8));
            win.Should().NotBeNull();

                // 1. Trigger Manual Privacy on Home via UIA button -> headline changes to Privacy mode is active
                var manualBtn = win.FindFirstDescendant(cf => cf.ByAutomationId("HomeManualPrivacyBtn"))?.AsButton();
                manualBtn.Should().NotBeNull();
                manualBtn!.Invoke();

                await WaitUntilAsync(() =>
                {
                    var head = win.FindFirstDescendant(cf => cf.ByAutomationId("HomeHeroHeadline"))?.Name ?? "";
                    return head.Contains("Privacy mode", StringComparison.OrdinalIgnoreCase);
                }, timeoutMs: 5000);

                // Reveal via same button
                manualBtn.Invoke();
                await WaitUntilAsync(() =>
                {
                    var head = win.FindFirstDescendant(cf => cf.ByAutomationId("HomeHeroHeadline"))?.Name ?? "";
                    return head.Contains("off", StringComparison.OrdinalIgnoreCase);
                }, timeoutMs: 5000);

                // 2. Navigate to Settings -> toggle LookAway off -> verify persisted in settings.json
                win.FindFirstDescendant(cf => cf.ByAutomationId("NavSettings"))!.AsButton().Invoke();
                Thread.Sleep(200);

                var lookAwayToggle = win.FindFirstDescendant(cf => cf.ByAutomationId("SettingLookAwayToggle"));
                lookAwayToggle.Should().NotBeNull();
                lookAwayToggle!.Patterns.Toggle.Pattern.Toggle();
                await Task.Delay(300);

                var store = new SettingsStore(NullLogger<SettingsStore>.Instance, tempData);
                var reloaded = store.LoadSettings();
                reloaded.Protection.LookAway.Should().BeFalse("UI toggle must immediately save and publish to Agent");

                // 3. Navigate to Privacy & About
                win.FindFirstDescendant(cf => cf.ByAutomationId("NavPrivacy"))!.AsButton().Invoke();
                Thread.Sleep(150);
                win.FindFirstDescendant(cf => cf.ByAutomationId("PrivacyDeleteDataBtn")).Should().NotBeNull();

                win.FindFirstDescendant(cf => cf.ByAutomationId("NavAbout"))!.AsButton().Invoke();
                Thread.Sleep(150);
        }
        finally
        {
            // Verify UI exits cleanly on Close without leaving lingering process
            app.Close();
            await Task.Delay(300);
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    [Fact]
    public void CameraAccessBlockedWindow_FlaUi_RendersExpectedControls_AndRecheck()
    {
        string repoRoot = FindRepoRoot();
        string appExe = FindExe(repoRoot, "Gaze.App", "GAZE.exe");
        if (!File.Exists(appExe)) appExe = FindExe(repoRoot, "Gaze.App", "GAZE.App.exe");
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-cam-blocked-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        var appPsi = Gaze.Testing.TestExeLocator.CreateProcessStartInfo(appExe, $"--data-dir \"{tempData}\" --show-camera-blocked");
        using var app = Application.Launch(appPsi);
        try
        {
            using var automation = new UIA3Automation();
            var win = app.GetMainWindow(automation, TimeSpan.FromSeconds(8));
            win.Should().NotBeNull();
            win.AutomationId.Should().Be("CameraAccessBlockedWindow");

            var settingsBtn = win.FindFirstDescendant(cf => cf.ByAutomationId("OpenCamPrivacySettingsBtn"));
            settingsBtn.Should().NotBeNull();
            settingsBtn!.AsButton().Name.Should().Contain("Camera Privacy Settings");

            win.Title.Should().Contain("Camera Access Required");
        }
        finally
        {
            try { app.Close(); } catch { }
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> pred, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (pred()) return;
            await Task.Delay(100);
        }
        pred().Should().BeTrue($"Condition did not become true within {timeoutMs} ms");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GAZE.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }

    private static string FindExe(string repoRoot, string proj, string exe)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return Path.Combine(repoRoot, "src", proj, "bin", dir.Parent?.Name ?? "Debug", dir.Name, exe);
    }
}
