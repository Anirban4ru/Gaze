using FluentAssertions;
using Gaze.Testing;
using Gaze.Vision.Abstractions;

namespace Gaze.Vision.Tests;

public class VisionAbstractionTests
{
    [Fact]
    public async Task FakeCameraSource_DeliversFramesAndReleasesCleanly()
    {
        using var cam = new FakeCameraSource(width: 64, height: 48);
        int received = 0;
        cam.FrameArrived += (_, frame) =>
        {
            frame.Width.Should().Be(64);
            frame.Height.Should().Be(48);
            frame.RgbData.Length.Should().Be(64 * 48 * 3);
            received++;
        };

        (await cam.StartAsync(CancellationToken.None)).Should().BeTrue();
        cam.IsStreaming.Should().BeTrue();
        cam.PushSolidFrame(1000, 10, 20, 30);
        received.Should().Be(1);

        await cam.StopAsync();
        cam.IsStreaming.Should().BeFalse();
    }
}
