using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using Gaze.Core.Observations;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Preview;
using Gaze.Ipc.Transport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaze.Ipc.Tests;

public class IpcTransportTests
{
    [Fact]
    public async Task Framing_DropsUnknownMessageType_WithoutCrashing()
    {
        using var ms = new MemoryStream();
        byte[] json = Encoding.UTF8.GetBytes("""{"type":"UnknownFutureMessage","protocolVersion":1,"foo":123}""");
        byte[] hdr = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(hdr, json.Length);
        ms.Write(hdr);
        ms.Write(json);
        ms.Position = 0;

        var (eof, msg) = await PipeFraming.ReadMessageAsync(ms, NullLogger.Instance, CancellationToken.None);
        eof.Should().BeFalse();
        msg.Should().BeNull();
    }

    [Fact]
    public async Task Framing_RejectsOversizedFrame()
    {
        using var ms = new MemoryStream();
        byte[] hdr = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(hdr, PipeFraming.MaxMessageBytes + 1);
        ms.Write(hdr);
        ms.Position = 0;

        var (eof, msg) = await PipeFraming.ReadMessageAsync(ms, NullLogger.Instance, CancellationToken.None);
        eof.Should().BeTrue();
        msg.Should().BeNull();
    }

    [Fact]
    public async Task PipeServerAndClient_ExchangeHelloAndHeartbeat()
    {
        string pipeName = "GAZE_TestPipe_" + Guid.NewGuid().ToString("N");
        var helloTcs = new TaskCompletionSource<HelloMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var setModeTcs = new TaskCompletionSource<SetModeMessage>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var server = new GazePipeServer(
            pipeName,
            NullLogger.Instance,
            onMessage: msg =>
            {
                if (msg is HelloMessage h) helloTcs.TrySetResult(h);
                return Task.CompletedTask;
            });
        server.Start();

        await using var client = new GazePipeClient(pipeName, NullLogger.Instance);
        await client.ConnectAsync(
            onMessage: msg =>
            {
                if (msg is SetModeMessage sm) setModeTcs.TrySetResult(sm);
                return Task.CompletedTask;
            });

        await client.SendAsync(new HelloMessage
        {
            Pid = 1234,
            ModelManifestHash = "abc",
            Capabilities = ["yunet"],
        });

        var receivedHello = await helloTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        receivedHello.Pid.Should().Be(1234);
        receivedHello.Capabilities.Should().Contain("yunet");

        bool sent = await server.TrySendAsync(new SetModeMessage { Mode = VisionMode.Stable });
        sent.Should().BeTrue();

        var receivedMode = await setModeTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        receivedMode.Mode.Should().Be(VisionMode.Stable);
    }

    [Fact]
    public void PreviewRingBuffer_WritesAndReadsFrame()
    {
        string name = "GAZE_TestRing_" + Guid.NewGuid().ToString("N");
        using var writer = PreviewRingBuffer.CreateWriter(name);
        using var reader = PreviewRingBuffer.OpenReader(name);

        byte[] frame = new byte[16 * 16 * 3];
        frame[0] = 42;
        frame[1] = 99;
        frame[2] = 200;

        writer.TryWriteFrame(1, 1000, 16, 16, 48, frame).Should().BeTrue();

        byte[] outBuf = new byte[PreviewRingBuffer.MaxFrameBytes];
        reader.TryReadFrame(0, out long seq, out int w, out int h, outBuf, out int n).Should().BeTrue();
        seq.Should().Be(1);
        w.Should().Be(16);
        h.Should().Be(16);
        n.Should().Be(frame.Length);
        outBuf[0].Should().Be(42);
        outBuf[1].Should().Be(99);
        outBuf[2].Should().Be(200);

        // Reading same sequence again returns false (no new frame)
        reader.TryReadFrame(1, out _, out _, out _, outBuf, out _).Should().BeFalse();
    }
}
