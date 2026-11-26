using System.ComponentModel;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Gaze.Ipc.Preview;

/// <summary>
/// User-only ACL shared memory ring for optional live camera preview (§3.5).
/// Only active while user opens onboarding/calibration/test preview.
/// Never written to disk; bounded to MaxWidth x MaxHeight RGB24.
/// </summary>
public sealed class PreviewRingBuffer : IDisposable
{
    public const int MaxWidth = 320;
    public const int MaxHeight = 240;
    public const int HeaderBytes = 32;
    public const int MaxFrameBytes = MaxWidth * MaxHeight * 3;
    public const int TotalCapacityBytes = HeaderBytes + MaxFrameBytes;

    private readonly MemoryMappedFile _mmf;
    private readonly MemoryMappedViewAccessor _view;
    private readonly Mutex _mutex;
    private readonly SafeFileHandle? _sectionOwnerHandle;
    private bool _disposed;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct RingHeader
    {
        public long FrameSeq;
        public int Width;
        public int Height;
        public int Stride;
        public int PayloadBytes;
        public long TimestampTicks;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public uint nLength;
        public IntPtr lpSecurityDescriptor;
        public int bInheritHandle;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string StringSecurityDescriptor,
        uint StringSDRevision,
        out IntPtr SecurityDescriptor,
        out uint SecurityDescriptorSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileMappingW(
        IntPtr hFile,
        ref SECURITY_ATTRIBUTES lpFileMappingAttributes,
        uint flProtect,
        uint dwMaximumSizeHigh,
        uint dwMaximumSizeLow,
        string lpName);

    private PreviewRingBuffer(
        MemoryMappedFile mmf,
        MemoryMappedViewAccessor view,
        Mutex mutex,
        string name,
        SafeFileHandle? ownerHandle = null)
    {
        _mmf = mmf;
        _view = view;
        _mutex = mutex;
        Name = name;
        _sectionOwnerHandle = ownerHandle;
    }

    public string Name { get; }

    public static PreviewRingBuffer CreateWriter(string name)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var userSid = identity.User ?? throw new InvalidOperationException("Current Windows user SID unavailable.");

        // Build SDDL restricting section object access exclusively to the current user SID
        string sddl = $"D:P(A;;GA;;;{userSid.Value})";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1 /* SDDL_REVISION_1 */, out IntPtr sd, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to build user-only security descriptor.");

        SafeFileHandle sectionHandle;
        try
        {
            var sa = new SECURITY_ATTRIBUTES
            {
                nLength = (uint)Marshal.SizeOf<SECURITY_ATTRIBUTES>(),
                lpSecurityDescriptor = sd,
                bInheritHandle = 0,
            };
            const uint PAGE_READWRITE = 0x04;
            sectionHandle = CreateFileMappingW(new IntPtr(-1), ref sa, PAGE_READWRITE, 0, (uint)TotalCapacityBytes, name);
            if (sectionHandle.IsInvalid)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFileMappingW failed for preview ring.");
        }
        finally
        {
            LocalFree(sd);
        }

        var mutexSec = new MutexSecurity();
        mutexSec.AddAccessRule(new MutexAccessRule(userSid, MutexRights.FullControl, AccessControlType.Allow));
        var mutex = MutexAcl.Create(false, name + "_mtx", out _, mutexSec);

        // Open managed view on the ACL-protected named section while holding sectionHandle alive
        var mmf = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.ReadWrite);
        var view = mmf.CreateViewAccessor(0, TotalCapacityBytes, MemoryMappedFileAccess.ReadWrite);
        return new PreviewRingBuffer(mmf, view, mutex, name, sectionHandle);
    }

    public static PreviewRingBuffer OpenReader(string name)
    {
        var mmf = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
        var mutex = Mutex.OpenExisting(name + "_mtx");
        var view = mmf.CreateViewAccessor(0, TotalCapacityBytes, MemoryMappedFileAccess.Read);
        return new PreviewRingBuffer(mmf, view, mutex, name);
    }

    public bool TryWriteFrame(long frameSeq, long timestampTicks, int width, int height, int stride, ReadOnlySpan<byte> rgb24)
    {
        if (_disposed) return false;
        if (width <= 0 || height <= 0 || width > MaxWidth || height > MaxHeight) return false;
        int bytes = Math.Min(rgb24.Length, MaxFrameBytes);

        if (!_mutex.WaitOne(5)) return false;
        try
        {
            var hdr = new RingHeader
            {
                FrameSeq = frameSeq,
                Width = width,
                Height = height,
                Stride = stride,
                PayloadBytes = bytes,
                TimestampTicks = timestampTicks,
            };
            _view.Write(0, ref hdr);
            byte[] tmp = rgb24[..bytes].ToArray();
            _view.WriteArray(HeaderBytes, tmp, 0, bytes);
            return true;
        }
        finally
        {
            _mutex.ReleaseMutex();
        }
    }

    public bool TryReadFrame(long lastSeenSeq, out long frameSeq, out int width, out int height, byte[] destinationBuffer, out int bytesRead)
    {
        frameSeq = 0; width = 0; height = 0; bytesRead = 0;
        if (_disposed) return false;

        if (!_mutex.WaitOne(5)) return false;
        try
        {
            _view.Read(0, out RingHeader hdr);
            if (hdr.FrameSeq <= lastSeenSeq || hdr.PayloadBytes <= 0 || hdr.PayloadBytes > destinationBuffer.Length)
                return false;

            frameSeq = hdr.FrameSeq;
            width = hdr.Width;
            height = hdr.Height;
            bytesRead = Math.Min(hdr.PayloadBytes, MaxFrameBytes);
            _view.ReadArray(HeaderBytes, destinationBuffer, 0, bytesRead);
            return true;
        }
        finally
        {
            _mutex.ReleaseMutex();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _view.Dispose();
        _mmf.Dispose();
        _sectionOwnerHandle?.Dispose();
        _mutex.Dispose();
    }
}
