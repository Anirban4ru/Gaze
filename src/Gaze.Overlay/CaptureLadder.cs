using System.Runtime.InteropServices;
using Gaze.Core.Config;
using Microsoft.Extensions.Logging;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Foundation.Metadata;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Gaze.Overlay;

/// <summary>
/// Per-monitor desktop capture backend supporting Tier A (WGC), Tier B (DXGI DDA),
/// and fallback detection for Tiers C (DWM Acrylic) and D (Opaque Cover) (§8.3).
/// </summary>
public interface IMonitorCaptureSession : IDisposable
{
    CaptureTier ActiveTier { get; }
    ID3D11Texture2D? TryAcquireLatestTexture(out bool isNewFrame);
    bool WaitForReady(int timeoutMs) => true;
}

public static class CaptureLadder
{
    private static readonly Action<ILogger, CaptureTier, string, Exception?> s_logStepDown =
        LoggerMessage.Define<CaptureTier, string>(LogLevel.Warning, new EventId(4001, nameof(CreateForMonitor)),
            "Capture tier stepped down to {Tier}: {Reason}");

    public static async Task EnsureBorderlessAccessAsync()
    {
        try
        {
            if (ApiInformation.IsTypePresent("Windows.Graphics.Capture.GraphicsCaptureAccess"))
            {
                await GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless)
                    .AsTask().ConfigureAwait(false);
            }
        }
        catch { /* Best effort; WGC check will catch if borderless fails */ }
    }

    public static IMonitorCaptureSession CreateForMonitor(
        nint hMonitor,
        int monitorIndex,
        BlurPipeline pipeline,
        CaptureTier preferredTier,
        ILogger logger)
    {
        if (preferredTier is CaptureTier.Auto or CaptureTier.Wgc)
        {
            try
            {
                return new WgcCaptureSession(hMonitor, pipeline);
            }
            catch (Exception ex)
            {
                s_logStepDown(logger, CaptureTier.Dda, $"WGC unavailable ({ex.Message})", null);
                if (preferredTier == CaptureTier.Wgc)
                    return new NoCaptureSession(CaptureTier.DwmAcrylic);
            }
        }

        if (preferredTier is CaptureTier.Auto or CaptureTier.Dda)
        {
            try
            {
                return new DdaCaptureSession(monitorIndex, pipeline);
            }
            catch (Exception ex)
            {
                s_logStepDown(logger, CaptureTier.DwmAcrylic, $"DDA unavailable ({ex.Message})", null);
                if (preferredTier == CaptureTier.Dda)
                    return new NoCaptureSession(CaptureTier.DwmAcrylic);
            }
        }

        return preferredTier == CaptureTier.Opaque
            ? new NoCaptureSession(CaptureTier.Opaque)
            : new NoCaptureSession(CaptureTier.DwmAcrylic);
    }
}

internal sealed class NoCaptureSession(CaptureTier tier) : IMonitorCaptureSession
{
    public CaptureTier ActiveTier => tier;
    public ID3D11Texture2D? TryAcquireLatestTexture(out bool isNewFrame)
    {
        isNewFrame = false;
        return null;
    }
    public void Dispose() { }
}

internal sealed class WgcCaptureSession : IMonitorCaptureSession
{
    [ComImport, System.Runtime.InteropServices.Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        IntPtr CreateForWindow([In] IntPtr window, [In] ref Guid iid);
        IntPtr CreateForMonitor([In] IntPtr monitor, [In] ref Guid iid);
    }

    [ComImport, System.Runtime.InteropServices.Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDxgiInterfaceAccess
    {
        IntPtr GetInterface([In] ref Guid iid);
    }

    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    private readonly ID3D11Device _d3dDevice;
    private readonly IDirect3DDevice _winrtDevice;
    private readonly Direct3D11CaptureFramePool _framePool;
    private readonly GraphicsCaptureSession _session;
    private readonly ManualResetEventSlim _firstFrameEvent = new(false);
    private readonly object _lock = new();
    private ID3D11Texture2D? _latestCopy;
    private volatile bool _dirty;
    private bool _disposed;

    public CaptureTier ActiveTier => CaptureTier.Wgc;

    public WgcCaptureSession(nint hMonitor, BlurPipeline pipeline)
    {
        _d3dDevice = pipeline.D3dDevice;

        int hr = CreateDirect3D11DeviceFromDXGIDevice(pipeline.DxgiDevice.NativePointer, out IntPtr winrtPtr);
        if (hr != 0) throw Marshal.GetExceptionForHR(hr)!;
        _winrtDevice = MarshalInspectable<IDirect3DDevice>.FromAbi(winrtPtr);
        Marshal.Release(winrtPtr);

        var interop = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
        Guid itemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        IntPtr itemPtr = interop.CreateForMonitor(hMonitor, ref itemIid);
        GraphicsCaptureItem item;
        try { item = MarshalInspectable<GraphicsCaptureItem>.FromAbi(itemPtr); }
        finally { Marshal.Release(itemPtr); }

        _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            _winrtDevice,
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            1,
            item.Size);

        _session = _framePool.CreateCaptureSession(item);
        if (ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired"))
        {
            _session.IsBorderRequired = false;
        }
        if (ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsCursorCaptureEnabled"))
        {
            _session.IsCursorCaptureEnabled = false;
        }

        _framePool.FrameArrived += OnFrameArrived;
        _session.StartCapture();
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        if (_disposed) return;
        using var frame = sender.TryGetNextFrame();
        if (frame == null) return;

        var access = frame.Surface.As<IDirect3DDxgiInterfaceAccess>();
        Guid texGuid = typeof(ID3D11Texture2D).GUID;
        IntPtr texPtr = access.GetInterface(ref texGuid);
        using var frameTex = new ID3D11Texture2D(texPtr);
        var desc = frameTex.Description;

        lock (_lock)
        {
            if (_disposed) return;
            if (_latestCopy == null ||
                _latestCopy.Description.Width != desc.Width ||
                _latestCopy.Description.Height != desc.Height)
            {
                _latestCopy?.Dispose();
                _latestCopy = _d3dDevice.CreateTexture2D(desc with
                {
                    Usage = ResourceUsage.Default,
                    BindFlags = BindFlags.ShaderResource,
                    CPUAccessFlags = CpuAccessFlags.None,
                    MiscFlags = ResourceOptionFlags.None,
                });
            }
            _d3dDevice.ImmediateContext.CopyResource(_latestCopy, frameTex);
            _dirty = true;
            _firstFrameEvent.Set();
        }
    }

    public bool WaitForReady(int timeoutMs)
    {
        lock (_lock)
        {
            if (_disposed) return false;
            if (_latestCopy != null) return true;
        }
        return _firstFrameEvent.Wait(timeoutMs);
    }

    public ID3D11Texture2D? TryAcquireLatestTexture(out bool isNewFrame)
    {
        lock (_lock)
        {
            isNewFrame = _dirty;
            _dirty = false;
            return _latestCopy;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _firstFrameEvent.Set();
        _framePool.FrameArrived -= OnFrameArrived;
        _session.Dispose();
        _framePool.Dispose();
        _firstFrameEvent.Dispose();
        lock (_lock)
        {
            _latestCopy?.Dispose();
            _latestCopy = null;
        }
    }
}

internal sealed class DdaCaptureSession : IMonitorCaptureSession
{
    private readonly ID3D11Device _d3dDevice;
    private readonly IDXGIOutputDuplication _duplication;
    private ID3D11Texture2D? _latestCopy;
    private bool _disposed;

    public CaptureTier ActiveTier => CaptureTier.Dda;

    public DdaCaptureSession(int monitorIndex, BlurPipeline pipeline)
    {
        _d3dDevice = pipeline.D3dDevice;
        using var adapter = pipeline.DxgiDevice.GetAdapter();
        adapter.EnumOutputs((uint)monitorIndex, out var output).CheckError();
        using (output)
        using (var out1 = output.QueryInterface<IDXGIOutput1>())
        {
            _duplication = out1.DuplicateOutput(_d3dDevice);
        }
    }

    public ID3D11Texture2D? TryAcquireLatestTexture(out bool isNewFrame)
    {
        isNewFrame = false;
        if (_disposed) return null;

        try
        {
            var hr = _duplication.AcquireNextFrame(16, out _, out var resource);
            if (hr.Failure || resource == null) return _latestCopy;

            try
            {
                using var frameTex = resource.QueryInterface<ID3D11Texture2D>();
                var desc = frameTex.Description;
                if (_latestCopy == null ||
                    _latestCopy.Description.Width != desc.Width ||
                    _latestCopy.Description.Height != desc.Height)
                {
                    _latestCopy?.Dispose();
                    _latestCopy = _d3dDevice.CreateTexture2D(desc with
                    {
                        Usage = ResourceUsage.Default,
                        BindFlags = BindFlags.ShaderResource,
                        CPUAccessFlags = CpuAccessFlags.None,
                        MiscFlags = ResourceOptionFlags.None,
                    });
                }
                _d3dDevice.ImmediateContext.CopyResource(_latestCopy, frameTex);
                isNewFrame = true;
            }
            finally
            {
                resource.Dispose();
                _duplication.ReleaseFrame();
            }
        }
        catch { /* DXGI_ERROR_ACCESS_LOST or WAIT_TIMEOUT */ }

        return _latestCopy;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _duplication.Dispose();
        _latestCopy?.Dispose();
        _latestCopy = null;
    }
}
