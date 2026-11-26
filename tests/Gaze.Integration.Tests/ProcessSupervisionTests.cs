using System.Diagnostics;
using FluentAssertions;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Transport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaze.Integration.Tests;

[Collection("ProcessE2E")]
public class ProcessSupervisionTests
{
    [Fact]
    public async Task AgentSmokeIpc_LaunchesVisionHostInJobObject_AndExchangesHelloAndHeartbeat()
    {
        // Locate built GAZE.exe relative to test bin folder
        string baseDir = AppContext.BaseDirectory;
        string repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".."));
        var dir = new DirectoryInfo(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string tfm = dir.Name;
        string cfg = dir.Parent?.Name ?? "Debug";

        string agentExe = Gaze.Testing.TestExeLocator.FindGazeExe(repoRoot, cfg, tfm);
        string visionExe = Gaze.Testing.TestExeLocator.FindVisionExe(repoRoot, cfg, tfm);

        File.Exists(agentExe).Should().BeTrue($"Expected {agentExe} to be built");
        File.Exists(visionExe).Should().BeTrue($"Expected {visionExe} to be built");

        var psi = new ProcessStartInfo
        {
            FileName = agentExe,
            Arguments = "--smoke-ipc",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        Gaze.Testing.TestExeLocator.ConfigureProcessStart(psi);

        using var proc = Process.Start(psi)!;
        string stdout = await proc.StandardOutput.ReadToEndAsync();
        string stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));

        proc.ExitCode.Should().Be(0, $"stderr={stderr}");
        stdout.Should().Contain("SMOKE_IPC_OK");
    }

    [Fact]
    public async Task KillingGazeExe_TerminatesChildVisionExe_ViaJobObject()
    {
        string baseDir = AppContext.BaseDirectory;
        string repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".."));
        var dir = new DirectoryInfo(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string tfm = dir.Name;
        string cfg = dir.Parent?.Name ?? "Debug";

        string agentExe = Gaze.Testing.TestExeLocator.FindGazeExe(repoRoot, cfg, tfm);
        string suffix = $"jobkill_{Environment.ProcessId}_{Guid.NewGuid():N}"[..20];
        string tempData = Path.Combine(Path.GetTempPath(), "gaze-jobkill-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempData);

        var psi = new ProcessStartInfo
        {
            FileName = agentExe,
            Arguments = $"--pipe-suffix {suffix} --data-dir \"{tempData}\" --skip-onboarding",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        Gaze.Testing.TestExeLocator.ConfigureProcessStart(psi);

        using var agentProc = Process.Start(psi)!;
        try
        {
            await using var client = new GazePipeClient(PipeNames.GetUiPipeName(suffix), NullLogger.Instance);
            for (int i = 0; i < 30; i++)
            {
                try
                {
                    await client.ConnectAsync(onMessage: _ => Task.CompletedTask, timeoutMs: 1000);
                    break;
                }
                catch { await Task.Delay(100); }
            }

            // Enable monitoring so GAZE.Vision.exe child is spawned under the Job Object
            await client.SendAsync(new UiCommandMessage { Command = "EnableMonitoring" });

            // Locate child vision process
            int childPid = -1;
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                var procs = Process.GetProcessesByName("GAZE.Vision")
                    .Concat(Process.GetProcessesByName("GAZE.VisionHost"));
                foreach (var p in procs)
                {
                    try
                    {
                        if (!p.HasExited && LiveVisionProcessIntegrationTests.GetParentPid(p) == agentProc.Id)
                        {
                            childPid = p.Id;
                            p.Dispose();
                            break;
                        }
                        p.Dispose();
                    }
                    catch { p.Dispose(); }
                }
                if (childPid != -1) break;
                await Task.Delay(120);
            }

            childPid.Should().NotBe(-1, "GAZE.Vision child process must be running under GAZE.exe");

            // Kill GAZE.exe forcefully (simulating unexpected termination / taskkill)
            agentProc.Kill();
            await agentProc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));

            // Verify Windows Job Object with KILL_ON_JOB_CLOSE immediately terminated the child
            bool childExited = false;
            var waitChildDeadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < waitChildDeadline)
            {
                try
                {
                    using var childProc = Process.GetProcessById(childPid);
                    if (childProc.HasExited)
                    {
                        childExited = true;
                        break;
                    }
                }
                catch (ArgumentException)
                {
                    childExited = true;
                    break;
                }
                await Task.Delay(100);
            }

            childExited.Should().BeTrue("Windows Job Object must terminate GAZE.Vision child when GAZE.exe is killed");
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
}
