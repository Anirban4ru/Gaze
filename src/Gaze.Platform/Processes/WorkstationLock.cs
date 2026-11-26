using System.Security.Principal;

namespace Gaze.Platform.Processes;

/// <summary>
/// Helpers for calling Win32 LockWorkStation safely in fail-safe escalation (§13.5).
/// </summary>
public static class WorkstationLock
{
    public static bool TryLockWorkstation() => Windows.Win32.PInvoke.LockWorkStation();
}
