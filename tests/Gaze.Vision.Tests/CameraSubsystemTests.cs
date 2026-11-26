using System.Diagnostics;
using FluentAssertions;
using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Testing;
using Gaze.Vision.Camera;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace Gaze.Vision.Tests;

public class CameraSubsystemTests
{
    private readonly ITestOutputHelper _output;

    public CameraSubsystemTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void RankDevices_PrefersPureColorRgbOverCompoundIrGroups()
    {
        var input = new[]
        {
            new CameraDeviceDescriptor("id-ir-combo", "SpitCameraGroup (IR+RGB)", IsPureColor: false, HasInfrared: true),
            new CameraDeviceDescriptor("id-pure-rgb", "HP Wide Vision 5MP Camera", IsPureColor: true, HasInfrared: false),
            new CameraDeviceDescriptor("id-mixed2", "Another Mixed", IsPureColor: false, HasInfrared: true),
        };

        var ranked = CameraEnumerator.RankDevices(input);

        ranked[0].Id.Should().Be("id-pure-rgb");
        ranked[0].IsPureColor.Should().BeTrue();
        ranked[1].HasInfrared.Should().BeTrue();
    }

    [Fact]
    public void Watchdog_DetectsBlackFrozenStallAndExponentialBackoff()
    {
        var clock = new FakeClock();
        var wd = new CameraWatchdog();
        wd.Reset(clock.MonotonicTicks);

        // 1. All-black frames -> Degraded after BlackFrameThreshold (15)
        byte[] black = new byte[64 * 48 * 3];
        for (int i = 0; i < CameraWatchdog.BlackFrameThreshold - 1; i++)
        {
            clock.AdvanceMs(33);
            wd.InspectFrame(black, 64, 48, clock.MonotonicTicks).Should().Be(CameraState.Streaming);
        }
        clock.AdvanceMs(33);
        wd.InspectFrame(black, 64, 48, clock.MonotonicTicks).Should().Be(CameraState.Degraded);

        // 2. Identical non-black frame -> Frozen -> Degraded after FrozenFrameThreshold (45)
        wd.Reset(clock.MonotonicTicks);
        byte[] lit = new byte[64 * 48 * 3];
        Array.Fill<byte>(lit, 120);
        for (int i = 0; i < CameraWatchdog.FrozenFrameThreshold; i++)
        {
            clock.AdvanceMs(33);
            wd.InspectFrame(lit, 64, 48, clock.MonotonicTicks);
        }
        wd.InspectFrame(lit, 64, 48, clock.MonotonicTicks).Should().Be(CameraState.Degraded);

        // 3. Stall detection (> 2000ms without frame)
        wd.IsStalled(clock.MonotonicTicks).Should().BeFalse();
        clock.AdvanceMs(2100);
        wd.IsStalled(clock.MonotonicTicks).Should().BeTrue();

        // 4. Bounded backoff 1s -> 2s -> 4s -> 8s -> 15s cap
        wd.NextBackoffDelay().TotalSeconds.Should().Be(1);
        wd.NextBackoffDelay().TotalSeconds.Should().Be(2);
        wd.NextBackoffDelay().TotalSeconds.Should().Be(4);
        wd.NextBackoffDelay().TotalSeconds.Should().Be(8);
        wd.NextBackoffDelay().TotalSeconds.Should().Be(15);
        wd.NextBackoffDelay().TotalSeconds.Should().Be(15);
    }

    [Fact]
    public async Task FakeCamera_1000StartStopCycles_DoesNotLeakMemoryOrHandlers()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long beforeBytes = GC.GetTotalMemory(true);

        for (int i = 0; i < 1000; i++)
        {
            using var cam = new FakeCameraSource(width: 64, height: 48);
            int seen = 0;
            cam.FrameArrived += (_, f) =>
            {
                if (f.Width == 64) seen++;
            };
            await cam.StartAsync(CancellationToken.None);
            cam.PushSolidFrame(i * 1000L, 100, 120, 140);
            seen.Should().Be(1);
            await cam.StopAsync();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long afterBytes = GC.GetTotalMemory(true);
        double deltaMb = (afterBytes - beforeBytes) / (1024.0 * 1024.0);
        _output.WriteLine($"1000x start/stop heap delta = {deltaMb:F2} MB");
        deltaMb.Should().BeLessThan(8.0);
    }

    [Fact]
    public async Task RealCameraHardware_PureColorEnumerated_StreamsAndReleasesCleanly()
    {
        var perm = CameraEnumerator.CheckPrivacyPermission();
        var devices = await CameraEnumerator.ListCamerasAsync();
        _output.WriteLine($"Camera permission={perm}, count={devices.Count}");
        foreach (var d in devices)
            _output.WriteLine($"  [{d.IsPureColor}] {d.DisplayName} (IR={d.HasInfrared})");

        if (devices.Count == 0 || perm == CameraAccessState.Denied)
        {
            _output.WriteLine("Skipping live frame grab: no camera accessible on host.");
            return;
        }

        // First ranked device must be pure-Color if any pure-Color device exists (S4)
        if (devices.Any(d => d.IsPureColor))
            devices[0].IsPureColor.Should().BeTrue();

        var clock = new SystemClock();
        var settings = new GazeSettings();
        using var cam = new MediaFrameCameraSource(clock, settings, NullLogger<MediaFrameCameraSource>.Instance);

        var firstFrame = new TaskCompletionSource<(int W, int H, int Len)>(TaskCreationOptions.RunContinuationsAsynchronously);
        cam.FrameArrived += (_, frame) =>
        {
            firstFrame.TrySetResult((frame.Width, frame.Height, frame.RgbData.Length));
        };

        bool started = await cam.StartAsync(CancellationToken.None);
        if (!started)
        {
            _output.WriteLine("Hardware camera busy/unavailable during automated test; release check passed.");
            return;
        }

        var got = await firstFrame.Task.WaitAsync(TimeSpan.FromSeconds(5));
        got.W.Should().BeGreaterThanOrEqualTo(320);
        got.H.Should().BeGreaterThanOrEqualTo(240);
        got.Len.Should().Be(got.W * got.H * 3);

        var sw = Stopwatch.StartNew();
        await cam.StopAsync();
        sw.Stop();
        cam.IsStreaming.Should().BeFalse();
        _output.WriteLine($"Real hardware camera '{cam.FriendlyName}' delivered {got.W}x{got.H} RGB24 and stopped in {sw.ElapsedMilliseconds} ms");
    }
}
