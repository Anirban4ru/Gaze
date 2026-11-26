using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FluentAssertions;
using Gaze.Core.Config;
using Gaze.Core.Logging;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gaze.Integration.Tests;

[Collection("ProcessE2E")]
public class LiveVisionProcessIntegrationTests
{
    [Fact]
    public async Task LiveProcesses_EnableMonitoring_SpawnsRealVisionHost_RecoversOnKill_AndReleasesOnDisable()
    {
        string baseDir = AppContext.BaseDirectory;
        string repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".."));
        var dir = new DirectoryInfo(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string cfg = dir.Parent?.Name ?? "Debug";
        string tfm = dir.Name;
        string agentExe = Gaze.Testing.TestExeLocator.FindGazeExe(repoRoot, cfg, tfm);
        string visionExe = Gaze.Testing.TestExeLocator.FindVisionExe(repoRoot, cfg, tfm);

        File.Exists(agentExe).Should().BeTrue();
        File.Exists(visionExe).Should().BeTrue();

        string suffix = $"live_{Environment.ProcessId}_{Guid.NewGuid():N}"[..20];
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        var psi = new ProcessStartInfo
        {
            FileName = agentExe,
            Arguments = $"--pipe-suffix {suffix} --data-dir \"{tempData}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        Gaze.Testing.TestExeLocator.ConfigureProcessStart(psi);

        using var agentProc = Process.Start(psi)!;
        try
        {
            var received = new BlockingCollection<StatusMessage>();
            await using var client = new GazePipeClient(PipeNames.GetUiPipeName(suffix), NullLogger.Instance);

            for (int i = 0; i < 30; i++)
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
                    break;
                }
                catch
                {
                    await Task.Delay(100);
                }
            }

            await client.SendAsync(new SubscribeMessage());
            _ = await WaitForAsync(received, s => s.EngineState == "Disabled", 5000);

            // 1. Enable Monitoring -> Agent spawns GAZE.VisionHost.exe under Job Object & enters Initializing -> Streaming/Degraded/Unavailable
            await client.SendAsync(new UiCommandMessage { Command = "EnableMonitoring" });

            var firstChild = await WaitForVisionHostChildAsync(agentProc.Id, excludePids: [], timeoutMs: 8000);
            firstChild.Should().NotBeNull("Agent must spawn GAZE.VisionHost.exe when monitoring starts");
            int firstPid = firstChild!.Id;

            // Agent should move past Disabled once VisionHost connects & sends Hello + Heartbeat/Observations
            var liveStatus = await WaitForAsync(
                received,
                s => s.EngineState != "Disabled" && s.VisionMode != "Released",
                8000);
            liveStatus.EngineState.Should().BeOneOf(
                "Initializing", "UserPresent", "UserLookingAway", "UserAbsent",
                "PrivacyActive", "SecondaryPersonDetected", "DetectionUnreliable", "CameraUnavailable");

            // 2. Kill child GAZE.VisionHost.exe abruptly -> Fail-safe cover triggers AND Supervisor respawns a NEW child PID (§13.2, INV-1)
            firstChild.Kill(entireProcessTree: true);
            firstChild.Dispose();

            var failSafeStatus = await WaitForAsync(
                received,
                s => s.EngineState is "PrivacyActive" or "DetectionUnreliable" or "CameraUnavailable" or "Initializing",
                5000);
            failSafeStatus.Should().NotBeNull();

            var respawnedChild = await WaitForVisionHostChildAsync(agentProc.Id, excludePids: [firstPid], timeoutMs: 10000);
            respawnedChild.Should().NotBeNull("VisionSupervisor must auto-restart crashed GAZE.VisionHost.exe");
            respawnedChild!.Dispose();

            // 3. Disable Monitoring -> Agent cleanly stops GAZE.VisionHost.exe and releases camera
            await client.SendAsync(new UiCommandMessage { Command = "DisableMonitoring" });
            var disabled = await WaitForAsync(received, s => s.EngineState == "Disabled", 8000);
            disabled.VisionMode.Should().Be("Released");

            // 4. Verify ZERO camera images or raw frames were written anywhere in tempData (INV-3)
            var allFiles = Directory.GetFiles(tempData, "*.*", SearchOption.AllDirectories);
            allFiles.Should().NotContain(f =>
                f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".raw", StringComparison.OrdinalIgnoreCase));

            await client.SendAsync(new UiCommandMessage { Command = "Shutdown" });
            await agentProc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
            agentProc.ExitCode.Should().Be(0);
        }
        finally
        {
            if (!agentProc.HasExited)
            {
                try { agentProc.Kill(entireProcessTree: true); } catch { }
            }
            try { Directory.Delete(tempData, recursive: true); } catch { }
        }
    }

    private static async Task<Process?> WaitForVisionHostChildAsync(int parentPid, int[] excludePids, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            var procs = Process.GetProcessesByName("GAZE.Vision")
                .Concat(Process.GetProcessesByName("GAZE.VisionHost"));
            foreach (var p in procs)
            {
                try
                {
                    if (excludePids.Contains(p.Id) || p.HasExited || GetParentPid(p) != parentPid)
                    {
                        p.Dispose();
                        continue;
                    }
                    return p;
                }
                catch
                {
                    p.Dispose();
                }
            }
            await Task.Delay(120);
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        public nint Reserved1;
        public nint PebBaseAddress;
        public nint Reserved2_0;
        public nint Reserved2_1;
        public nint UniqueProcessId;
        public nint InheritedFromUniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        nint processHandle,
        int processInformationClass,
        ref PROCESS_BASIC_INFORMATION processInformation,
        int processInformationLength,
        out int returnLength);

    internal static int GetParentPid(Process process)
    {
        var pbi = new PROCESS_BASIC_INFORMATION();
        int status = NtQueryInformationProcess(process.Handle, 0, ref pbi, Marshal.SizeOf<PROCESS_BASIC_INFORMATION>(), out _);
        return status == 0 ? (int)pbi.InheritedFromUniqueProcessId : -1;
    }

    private static async Task<StatusMessage> WaitForAsync(
        BlockingCollection<StatusMessage> queue,
        Func<StatusMessage, bool> predicate,
        int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (queue.TryTake(out var msg, millisecondsTimeout: 100) && predicate(msg))
                return msg;
            await Task.Yield();
        }
        throw new TimeoutException($"Expected StatusMessage not seen within {timeoutMs} ms.");
    }
}
