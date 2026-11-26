using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.JobObjects;

namespace Gaze.Platform.Processes;

/// <summary>
/// Wraps a Win32 Job Object configured with <c>KILL_ON_JOB_CLOSE</c> and a hard memory limit
/// so the VisionHost worker can never outlive the Agent and hold the webcam (§3.2, §11 SEC-06).
/// </summary>
public sealed unsafe class JobObjectSupervisor : IDisposable
{
    private SafeFileHandle? _jobHandle;
    private bool _disposed;

    public JobObjectSupervisor(ulong maxProcessMemoryBytes = 512UL * 1024 * 1024)
    {
        _jobHandle = PInvoke.CreateJobObject(null, (string?)null);
        if (_jobHandle.IsInvalid)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObject failed.");

        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
            {
                LimitFlags = JOB_OBJECT_LIMIT.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                           | JOB_OBJECT_LIMIT.JOB_OBJECT_LIMIT_PROCESS_MEMORY,
            },
            ProcessMemoryLimit = (nuint)maxProcessMemoryBytes,
        };

        bool ok = PInvoke.SetInformationJobObject(
            new HANDLE(_jobHandle.DangerousGetHandle()),
            JOBOBJECTINFOCLASS.JobObjectExtendedLimitInformation,
            &info,
            (uint)sizeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));

        if (!ok)
        {
            int err = Marshal.GetLastWin32Error();
            _jobHandle.Dispose();
            _jobHandle = null;
            throw new System.ComponentModel.Win32Exception(err, "SetInformationJobObject failed.");
        }
    }

    public void AssignProcess(Process process)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ObjectDisposedException.ThrowIf(_jobHandle == null, this);

        bool ok = PInvoke.AssignProcessToJobObject(new HANDLE(_jobHandle.DangerousGetHandle()), new HANDLE(process.Handle));
        if (!ok)
        {
            int err = Marshal.GetLastWin32Error();
            throw new System.ComponentModel.Win32Exception(err, $"AssignProcessToJobObject failed for PID {process.Id}.");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _jobHandle?.Dispose();
        _jobHandle = null;
    }
}
