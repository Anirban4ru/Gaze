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
public class OnboardingWizardTests
{
    [Fact]
    public async Task OnboardingWizard_ExportsCleanDarkAndLightScreenshots_AcrossSteps()
    {
        string repoRoot = FindRepoRoot();
        string appExe = FindExe(repoRoot, "Gaze.App", "GAZE.exe");
        if (!File.Exists(appExe)) appExe = FindExe(repoRoot, "Gaze.App", "GAZE.App.exe");
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-onb-snap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);
        string outDir = Path.Combine(repoRoot, "tools", "screenshots");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = appExe,
                Arguments = $"--data-dir \"{tempData}\" --pipe-suffix \"onbsnap_{Environment.ProcessId}\" --export-onboarding \"{outDir}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            Gaze.Testing.TestExeLocator.ConfigureProcessStart(psi);
            using var proc = Process.Start(psi)!;
            await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            proc.ExitCode.Should().Be(0);

            foreach (string f in new[]
            {
                "onboard-welcome-dark-100.png",
                "onboard-welcome-dark.png",
                "onboard-camera-dark.png",
                "onboard-calibrate-dark.png",
                "onboard-safety-dark.png",
                "onboard-finish-dark.png",
                "onboard-welcome-light-100.png",
                "onboard-welcome-light.png",
                "onboard-calibrate-light-100.png",
                "onboard-calibrate-light.png",
                "onboard-finish-light.png",
            })
            {
                string path = Path.Combine(outDir, f);
                File.Exists(path).Should().BeTrue($"Expected {path}");
                new FileInfo(path).Length.Should().BeGreaterThan(15_000);
            }

            File.ReadAllBytes(Path.Combine(outDir, "onboard-welcome-light.png"))
                .Should().NotEqual(File.ReadAllBytes(Path.Combine(outDir, "onboard-welcome-dark.png")),
                    "Light theme screenshot must visibly differ from Dark theme screenshot");
        }
        finally
        {
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task OnboardingWizard_FreshProfileResumesSafelyWhenInterrupted_AndCompletesToMainWindow()
    {
        string repoRoot = FindRepoRoot();
        string appExe = FindExe(repoRoot, "Gaze.App", "GAZE.exe");
        if (!File.Exists(appExe)) appExe = FindExe(repoRoot, "Gaze.App", "GAZE.App.exe");
        string suffix = $"onb_{Environment.ProcessId}_{Guid.NewGuid():N}"[..20];
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-onb-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        try
        {
            // 1. Fresh launch -> must automatically open OnboardingWizardWindow at Step 1 of 8
            var app1Psi = Gaze.Testing.TestExeLocator.CreateProcessStartInfo(appExe, $"--data-dir \"{tempData}\" --pipe-suffix {suffix}");
            using (var app1 = Application.Launch(app1Psi))
            {
                using var uia = new UIA3Automation();
                var wiz1 = app1.GetMainWindow(uia, TimeSpan.FromSeconds(8));
                wiz1.Should().NotBeNull();
                wiz1.AutomationId.Should().Be("OnboardingWizardWindow");

                var stepPill = wiz1.FindFirstDescendant(cf => cf.ByAutomationId("OnboardingStepPill"));
                stepPill!.Name.Should().Contain("Step 1 of 8");

                // Advance to Step 3 of 8 (Camera Access)
                var nextBtn = wiz1.FindFirstDescendant(cf => cf.ByAutomationId("OnboardingNextBtn"))!.AsButton();
                nextBtn.Invoke();
                await WaitUntilAsync(() => stepPill.Name.Contains("Step 2 of 8"), 3000);
                nextBtn.Invoke();
                await WaitUntilAsync(() => stepPill.Name.Contains("Step 3 of 8"), 3000);

                // Interrupt onboarding by closing early
                app1.Close();
                await Task.Delay(350);
            }

            var store = new SettingsStore(NullLogger<SettingsStore>.Instance, tempData);
            var midSettings = store.LoadSettings();
            midSettings.System.OnboardingCompleted.Should().BeFalse();
            midSettings.System.OnboardingLastStep.Should().Be(2);

            // 2. Re-launch -> must resume cleanly right at Step 3 of 8, then finish to MainWindow
            var app2Psi = Gaze.Testing.TestExeLocator.CreateProcessStartInfo(appExe, $"--data-dir \"{tempData}\" --pipe-suffix {suffix}");
            using (var app2 = Application.Launch(app2Psi))
            {
                using var uia = new UIA3Automation();
                var wiz2 = app2.GetMainWindow(uia, TimeSpan.FromSeconds(8));
                wiz2.Should().NotBeNull();
                wiz2!.AutomationId.Should().Be("OnboardingWizardWindow");

                var stepPill = wiz2.FindFirstDescendant(cf => cf.ByAutomationId("OnboardingStepPill"));
                stepPill!.Name.Should().Contain("Step 3 of 8");

                var nextBtn = wiz2.FindFirstDescendant(cf => cf.ByAutomationId("OnboardingNextBtn"))!.AsButton();
                for (int s = 3; s <= 7; s++)
                {
                    nextBtn.Invoke();
                    int expected = s + 1;
                    await WaitUntilAsync(() => stepPill.Name.Contains($"Step {expected} of 8"), 3000);
                }

                // Disable auto-enable for headless test finish speed or click Finish directly
                var enableToggle = wiz2.FindFirstDescendant(cf => cf.ByAutomationId("OnboardingEnableMonitoringToggle"));
                enableToggle?.Patterns.Toggle.Pattern.Toggle();

                // Click Finish Setup -> transitions cleanly into MainWindow
                nextBtn.Invoke();

                await WaitUntilAsync(() =>
                {
                    try
                    {
                        foreach (var w in app2.GetAllTopLevelWindows(uia))
                        {
                            if (w.FindFirstDescendant(cf => cf.ByAutomationId("HomeHeroHeadline")) != null)
                                return true;
                        }
                        return false;
                    }
                    catch { return false; }
                }, 8000);

                app2.Close();
                await Task.Delay(250);
            }

            var doneSettings = store.LoadSettings();
            doneSettings.System.OnboardingCompleted.Should().BeTrue();
            doneSettings.System.OnboardingLastStep.Should().Be(0);
        }
        finally
        {
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Onboarding_CalibrationCannotBeSkipped_NoSkipOptionExposed()
    {
        string repoRoot = FindRepoRoot();
        string appExe = FindExe(repoRoot, "Gaze.App", "GAZE.exe");
        if (!File.Exists(appExe)) appExe = FindExe(repoRoot, "Gaze.App", "GAZE.App.exe");
        string suffix = $"onb_noskip_{Environment.ProcessId}_{Guid.NewGuid():N}"[..20];
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-onb-noskip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        try
        {
            var psi = Gaze.Testing.TestExeLocator.CreateProcessStartInfo(appExe, $"--data-dir \"{tempData}\" --pipe-suffix {suffix}");
            using var app = Application.Launch(psi);
            using var uia = new UIA3Automation();
            var wiz = app.GetMainWindow(uia, TimeSpan.FromSeconds(8));
            wiz.Should().NotBeNull();

            // Calibration cannot be skipped: verify zero Skip buttons exist across wizard UI
            var skipElement = wiz.FindFirstDescendant(cf => cf.ByName("Skip").Or(cf.ByAutomationId("SkipButton")));
            skipElement.Should().BeNull("Calibration is strictly mandatory and cannot be skipped per ADR-020");

            app.Close();
        }
        finally
        {
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> pred, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (pred()) return;
            await Task.Delay(80);
        }
        pred().Should().BeTrue($"Condition did not succeed within {timeoutMs} ms");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GAZE.slnx")))
            dir = dir.Parent;
        return dir!.FullName;
    }

    private static string FindExe(string repoRoot, string projFolder, string exeName)
    {
        var cur = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        return Path.Combine(repoRoot, "src", projFolder, "bin", cur.Parent?.Name ?? "Debug", cur.Name, exeName);
    }
}
