using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaze.Integration.Tests;

public class ManualPrivacyEndToEndTests
{
    [Fact]
    public async Task Agent_ManualPrivacyAndEmergencyReveal_WorkOverUiPipe()
    {
        string baseDir = AppContext.BaseDirectory;
        string repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".."));
        var dir = new DirectoryInfo(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string cfg = dir.Parent?.Name ?? "Debug";
        string tfm = dir.Name;
        string agentExe = Gaze.Testing.TestExeLocator.FindGazeExe(repoRoot, cfg, tfm);
        File.Exists(agentExe).Should().BeTrue($"Expected {agentExe}");

        string suffix = $"e2e_{Environment.ProcessId}_{Guid.NewGuid():N}"[..20];
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        var psi = new ProcessStartInfo
        {
            FileName = agentExe,
            Arguments = $"--pipe-suffix {suffix} --data-dir \"{tempData}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        Gaze.Testing.TestExeLocator.ConfigureProcessStart(psi);

        using var proc = Process.Start(psi)!;
        try
        {
            var received = new BlockingCollection<StatusMessage>();
            await using var client = new GazePipeClient(PipeNames.GetUiPipeName(suffix), NullLogger.Instance);

            // Wait briefly for Agent named pipe server to bind
            Exception? connectErr = null;
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    await client.ConnectAsync(
                        onMessage: msg =>
                        {
                            if (msg is StatusMessage s)
                                received.Add(s);
                            return Task.CompletedTask;
                        },
                        timeoutMs: 1000);
                    connectErr = null;
                    break;
                }
                catch (Exception ex)
                {
                    connectErr = ex;
                    await Task.Delay(100);
                }
            }
            connectErr.Should().BeNull();

            // 1. Subscribe -> expect Disabled
            await client.SendAsync(new SubscribeMessage());
            var s0 = await WaitForStateAsync(received, s => s.EngineState == "Disabled");
            s0.EngineState.Should().Be("Disabled");

            // 2. Manual Privacy On -> Cover + Frost activate -> expect ManualPrivacy
            await client.SendAsync(new UiCommandMessage { Command = "ManualPrivacyOn" });
            var s1 = await WaitForStateAsync(received, s => s.EngineState == "ManualPrivacy");
            s1.TopReason.Should().Be("Manual");

            // 3. Manual Privacy Off -> Reveal -> Disabled
            await client.SendAsync(new UiCommandMessage { Command = "ManualPrivacyOff" });
            var s2 = await WaitForStateAsync(received, s => s.EngineState == "Disabled");
            s2.TopReason.Should().Be("None");

            // 4. Manual Privacy On -> Emergency Reveal -> INV-2 clears overlay immediately & pauses
            await client.SendAsync(new UiCommandMessage { Command = "ManualPrivacyOn" });
            _ = await WaitForStateAsync(received, s => s.EngineState == "ManualPrivacy");

            await client.SendAsync(new UiCommandMessage { Command = "EmergencyReveal" });
            var s3 = await WaitForStateAsync(received, s => s.EngineState == "Paused");
            s3.TopReason.Should().Be("None");

            // 5. Clean Shutdown via pipe
            await client.SendAsync(new UiCommandMessage { Command = "Shutdown" });
            await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
            proc.ExitCode.Should().Be(0);
        }
        finally
        {
            if (!proc.HasExited)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
            }
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    private static async Task<StatusMessage> WaitForStateAsync(
        BlockingCollection<StatusMessage> queue,
        Func<StatusMessage, bool> predicate,
        int timeoutMs = 6000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (queue.TryTake(out var msg, millisecondsTimeout: 100))
            {
                if (predicate(msg))
                    return msg;
            }
            await Task.Yield();
        }
        throw new TimeoutException($"Did not observe expected StatusMessage within {timeoutMs} ms.");
    }
}
