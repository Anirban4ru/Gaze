using System.Diagnostics;
using System.IO;
using System.Xml.Linq;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using FluentAssertions;

namespace Gaze.App.Tests;

[CollectionDefinition("UiAutomation", DisableParallelization = true)]
public sealed class UiAutomationCollectionFixture;

[Collection("UiAutomation")]
public class DesignSystemTests
{
    [Fact]
    public void DarkAndLightTokenDictionaries_HaveMatchingKeyParity()
    {
        string repoRoot = FindRepoRoot();
        string darkPath = Path.Combine(repoRoot, "src", "Gaze.App", "DesignSystem", "ThemeTokens.Dark.xaml");
        string lightPath = Path.Combine(repoRoot, "src", "Gaze.App", "DesignSystem", "ThemeTokens.Light.xaml");

        var darkKeys = ReadResourceKeys(darkPath);
        var lightKeys = ReadResourceKeys(lightPath);

        darkKeys.Should().BeEquivalentTo(lightKeys);
        darkKeys.Should().Contain(["SurfaceBgColor", "SurfaceCardColor", "TextPrimaryColor", "AccentFillColor", "StateOkColor", "StatePrivacyColor"]);
    }

    [Fact]
    public async Task DesignGalleryWindow_ExportsCleanDarkAndLightScreenshotsAcrossDpis()
    {
        string repoRoot = FindRepoRoot();
        string exeName = File.Exists(Path.Combine(repoRoot, "src", "Gaze.App", "bin", GetCfg(), GetTfm(), "GAZE.exe")) ? "GAZE.exe" : "GAZE.App.exe";
        string appExe = Path.Combine(repoRoot, "src", "Gaze.App", "bin", GetCfg(), GetTfm(), exeName);
        File.Exists(appExe).Should().BeTrue($"Expected {appExe}");

        string outDir = Path.Combine(repoRoot, "tools", "screenshots");
        Directory.CreateDirectory(outDir);

        var psi = new ProcessStartInfo
        {
            FileName = appExe,
            Arguments = $"--gallery --export-gallery \"{outDir}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        Gaze.Testing.TestExeLocator.ConfigureProcessStart(psi);

        using var proc = Process.Start(psi)!;
        await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        proc.ExitCode.Should().Be(0);

        foreach (string name in new[] { "gallery-dark-100.png", "gallery-dark-150.png", "gallery-light-200.png" })
        {
            string p = Path.Combine(outDir, name);
            File.Exists(p).Should().BeTrue($"Expected screenshot {p}");
            new FileInfo(p).Length.Should().BeGreaterThan(30_000);
        }
    }

    [Fact]
    public void GalleryWindow_ExposesAccessibleControls_AndRespondsToThemeToggle()
    {
        string repoRoot = FindRepoRoot();
        string exeName = File.Exists(Path.Combine(repoRoot, "src", "Gaze.App", "bin", GetCfg(), GetTfm(), "GAZE.exe")) ? "GAZE.exe" : "GAZE.App.exe";
        string appExe = Path.Combine(repoRoot, "src", "Gaze.App", "bin", GetCfg(), GetTfm(), exeName);
        File.Exists(appExe).Should().BeTrue($"Expected {appExe}");

        var launchPsi = Gaze.Testing.TestExeLocator.CreateProcessStartInfo(appExe, "--gallery");
        using var app = Application.Launch(launchPsi);
        try
        {
            using var automation = new UIA3Automation();
            var win = app.GetMainWindow(automation, TimeSpan.FromSeconds(8));
            win.Should().NotBeNull();

            var themeBtn = win.FindFirstDescendant(cf => cf.ByAutomationId("ToggleThemeBtn"))?.AsButton();
            themeBtn.Should().NotBeNull();
            themeBtn!.Name.Should().Contain("Light");
            themeBtn.Invoke();
            Thread.Sleep(200);
            themeBtn.Name.Should().Contain("Dark");

            var toggle1 = win.FindFirstDescendant(cf => cf.ByAutomationId("GalleryToggle1"));
            toggle1.Should().NotBeNull();
        }
        finally
        {
            app.Close();
        }
    }

    private static HashSet<string> ReadResourceKeys(string xamlPath)
    {
        var xdoc = XDocument.Load(xamlPath);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return xdoc.Root!.Elements()
            .Select(el => el.Attribute(x + "Key")?.Value)
            .Where(k => !string.IsNullOrEmpty(k))
            .ToHashSet(StringComparer.Ordinal)!;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GAZE.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }

    private static string GetCfg()
        => new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Parent?.Name ?? "Debug";

    private static string GetTfm()
        => new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Name;
}
