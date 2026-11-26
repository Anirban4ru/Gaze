using FluentAssertions;
using Gaze.Core.Config;
using Gaze.Core.Logging;
using Gaze.Core.Observations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaze.Core.Tests;

public sealed class CoreSmokeAndConfigTests : IDisposable
{
    private readonly string _tempDir;

    public CoreSmokeAndConfigTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GazeCoreTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void SettingsStore_RoundTrip_And_CorruptFallback_Works()
    {
        var store = new SettingsStore(NullLogger<SettingsStore>.Instance, _tempDir);

        var initial = store.LoadSettingsWithStatus();
        initial.WasCorrupt.Should().BeFalse();
        initial.Settings.Sensitivity.Preset.Should().Be(SensitivityPreset.Balanced);

        initial.Settings.Sensitivity.LookAwayDelayMs = 2200;
        store.SaveSettings(initial.Settings);
        var reloaded = store.LoadSettingsWithStatus();
        reloaded.WasCorrupt.Should().BeFalse();
        reloaded.Settings.Sensitivity.LookAwayDelayMs.Should().Be(2200);

        File.WriteAllText(Path.Combine(_tempDir, "settings.json"), "{ invalid json !!!");
        var corrupt = store.LoadSettingsWithStatus();
        corrupt.WasCorrupt.Should().BeTrue();
        corrupt.Settings.Sensitivity.LookAwayDelayMs.Should().Be(1500);
        File.Exists(Path.Combine(_tempDir, "settings.json.bak")).Should().BeTrue();
    }

    [Fact]
    public void NormalizedRect_IoU_ComputesExpectedOverlap()
    {
        var a = new NormalizedRect(0.2f, 0.2f, 0.4f, 0.4f);
        var b = new NormalizedRect(0.2f, 0.2f, 0.4f, 0.4f);
        a.IntersectionOverUnion(b).Should().BeApproximately(1.0f, 0.0001f);

        var c = new NormalizedRect(0.7f, 0.7f, 0.2f, 0.2f);
        a.IntersectionOverUnion(c).Should().Be(0f);
    }

    [Fact]
    public void SensitivityPresets_ApplyExpectedValues()
    {
        var s = new SensitivitySettings();
        SensitivityPresets.ApplyPreset(s, SensitivityPreset.Strict);
        s.LookAwayDelayMs.Should().Be(800);
        s.Secondary.ConfirmK.Should().Be(2);
        s.Secondary.ConfirmN.Should().Be(4);

        SensitivityPresets.ApplyPreset(s, SensitivityPreset.Relaxed);
        s.LookAwayDelayMs.Should().Be(2500);
        s.AbsentDelayMs.Should().Be(4000);
    }

    [Fact]
    public void RollingFileLogger_RotatesWhenMaxBytesExceeded()
    {
        string logDir = Path.Combine(_tempDir, "rotlogs");
        using (var provider = new RollingFileLoggerProvider(logDir, prefix: "test", maxFileBytes: 250, maxFiles: 3))
        {
            var log = provider.CreateLogger("TestCat");
            for (int i = 0; i < 12; i++)
                log.LogInformation("Sanitized message entry number {Index} with padding", i);
        }

        var files = Directory.GetFiles(logDir, "test-*.log");
        files.Length.Should().BeGreaterThanOrEqualTo(2).And.BeLessThanOrEqualTo(3);
    }

    [Fact]
    public async Task SettingsStore_ConcurrentWritesAndReads_NeverThrowSharingViolations()
    {
        var store = new SettingsStore(NullLogger<SettingsStore>.Instance, _tempDir);
        var tasks = new List<Task>();
        for (int i = 0; i < 16; i++)
        {
            int idx = i;
            tasks.Add(Task.Run(() =>
            {
                var s = new GazeSettings { Sensitivity = { LookAwayDelayMs = 800 + idx * 50 } };
                store.SaveSettings(s);
                var loaded = store.LoadSettingsWithStatus();
                loaded.WasCorrupt.Should().BeFalse();
            }));
        }
        await Task.WhenAll(tasks);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* ignore */ }
    }
}
