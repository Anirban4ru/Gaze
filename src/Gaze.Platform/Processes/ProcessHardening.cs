using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.System.Diagnostics.Debug;
using Windows.Win32.System.Threading;

namespace Gaze.Platform.Processes;

/// <summary>
/// Process hardening and parent-watchdog helpers (§3.2, §11 SEC-10).
/// </summary>
public static class ProcessHardening
{
    private const uint InfiniteWait = 0xFFFFFFFF;

    /// <summary>
    /// Suppresses Windows Error Reporting / crash dialog and memory dumps for VisionHost
    /// so webcam frames in RAM are never written into crash dumps (§11 SEC-10).
    /// </summary>
    public static void DisableCrashDumpsAndErrorDialogs()
    {
        PInvoke.SetErrorMode(
            THREAD_ERROR_MODE.SEM_FAILCRITICALERRORS |
            THREAD_ERROR_MODE.SEM_NOGPFAULTERRORBOX |
            THREAD_ERROR_MODE.SEM_NOOPENFILEERRORBOX);
    }

    /// <summary>
    /// Monitors a parent PID and cancels the provided CTS immediately when the parent exits,
    /// ensuring VisionHost never orphans and keeps the camera open (§3.2).
    /// </summary>
    public static Task WatchParentExitAsync(int parentPid, CancellationTokenSource shutdownCts)
    {
        return Task.Run(() =>
        {
            using SafeFileHandle hParent = PInvoke.OpenProcess_SafeHandle(
                PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE,
                false,
                (uint)parentPid);

            if (hParent.IsInvalid)
            {
                shutdownCts.Cancel();
                return;
            }

            PInvoke.WaitForSingleObject(hParent, InfiniteWait);
            shutdownCts.Cancel();
        });
    }
}
