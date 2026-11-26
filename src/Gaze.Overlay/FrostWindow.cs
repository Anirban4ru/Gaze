using System.Diagnostics;
using System.Runtime.InteropServices;
using Gaze.Core.Config;
using Gaze.Platform.Display;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Gaze.Overlay;

/// <summary>
/// Layer-1 premium GPU DirectComposition overlay window (<c>WS_EX_NOREDIRECTIONBITMAP</c>, §8.2).
/// Displays GPU-blurred snapshot (or frosted dark glass), vignette, grain, mark, and status text.
/// Animated via GPU <see cref="IDCompositionEffectGroup"/> opacity without ever blocking Layer-0 Cover.
/// </summary>
public sealed unsafe class FrostWindow : IDisposable
{
    private readonly string _className;
    private readonly WNDPROC _wndProcDelegate;
    private readonly BlurPipeline _pipeline;
    private readonly bool _excludeFromCapture;
    private readonly FrostRenderCache _renderCache = new();

    private HWND _hwnd;
    private MonitorBounds _bounds;
    private uint _dpi;
    private bool _isPrimary;

    private IDCompositionDevice? _dcompDevice;
    private IDCompositionTarget? _dcompTarget;
    private IDCompositionVisual? _dcompVisual;
    private IDCompositionEffectGroup? _effectGroup;
    private IDCompositionScaleTransform? _scaleTransform;
    private IDXGISwapChain1? _swapChain;
    private ID2D1DeviceContext? _dc;
    private ID2D1Bitmap1? _targetBitmap;

    private bool _visible;
    private bool _disposed;
    private float _currentOpacity = 1.0f;

    public FrostWindow(BlurPipeline pipeline, MonitorBounds bounds, uint dpi, bool isPrimary, bool excludeFromCapture = true)
    {
        _pipeline = pipeline;
        _bounds = bounds;
        _dpi = dpi;
        _isPrimary = isPrimary;
        _excludeFromCapture = excludeFromCapture;
        _className = "GAZE_Frost_" + Guid.NewGuid().ToString("N");
        _wndProcDelegate = WndProc;

        fixed (char* clsPtr = _className)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = _wndProcDelegate,
                lpszClassName = new PCWSTR(clsPtr),
            };
            PInvoke.RegisterClassEx(in wc);

            _hwnd = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP | WINDOW_EX_STYLE.WS_EX_TOPMOST |
                WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                _className,
                "GAZE Frost",
                WINDOW_STYLE.WS_POPUP,
                bounds.Left, bounds.Top, bounds.Width, bounds.Height,
                HWND.Null, null, null, null);
        }

        if (_hwnd.IsNull)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Failed to create FrostWindow.");

        if (_excludeFromCapture)
        {
            if (!PInvoke.SetWindowDisplayAffinity(_hwnd, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE))
                PInvoke.SetWindowDisplayAffinity(_hwnd, WINDOW_DISPLAY_AFFINITY.WDA_MONITOR);
        }

        InitDirectComposition();
    }

    public nint Handle => (nint)_hwnd.Value;
    public bool IsVisible => _visible;
    public float CurrentOpacity => _currentOpacity;

    private void InitDirectComposition()
    {
        _dcompDevice = DComp.DCompositionCreateDevice<IDCompositionDevice>(_pipeline.DxgiDevice);
        _dcompDevice.CreateTargetForHwnd((nint)_hwnd.Value, true, out _dcompTarget).CheckError();
        _dcompVisual = _dcompDevice.CreateVisual();
        _effectGroup = _dcompDevice.CreateEffectGroup();
        _effectGroup.SetOpacity(1.0f);
        _dcompVisual.SetEffect(_effectGroup);

        try
        {
            _scaleTransform = _dcompDevice.CreateScaleTransform();
            _scaleTransform.SetCenterX(_bounds.Width * 0.5f);
            _scaleTransform.SetCenterY(_bounds.Height * 0.5f);
            _scaleTransform.SetScaleX(1.0f);
            _scaleTransform.SetScaleY(1.0f);
            _dcompVisual.SetTransform(_scaleTransform);
        }
        catch { _scaleTransform = null; }

        _dcompTarget.SetRoot(_dcompVisual);

        _dc = _pipeline.D2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        RecreateSwapChain(_bounds.Width, _bounds.Height);
    }

    private void RecreateSwapChain(int w, int h)
    {
        w = Math.Max(1, w);
        h = Math.Max(1, h);

        _scaleTransform?.SetCenterX(w * 0.5f);
        _scaleTransform?.SetCenterY(h * 0.5f);

        _targetBitmap?.Dispose();
        _targetBitmap = null;
        if (_dcompVisual != null) _dcompVisual.SetContent(null);
        _swapChain?.Dispose();
        _swapChain = null;

        using var adapter = _pipeline.DxgiDevice.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        var scDesc = new SwapChainDescription1
        {
            Width = (uint)w,
            Height = (uint)h,
            Format = Format.B8G8R8A8_UNorm,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = Vortice.DXGI.AlphaMode.Premultiplied,
        };

        _swapChain = factory.CreateSwapChainForComposition(_pipeline.D3dDevice, scDesc);
        _dcompVisual!.SetContent(_swapChain);

        using var backBuffer = _swapChain.GetBuffer<IDXGISurface>(0);
        var bmpProps = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96f, 96f, BitmapOptions.Target | BitmapOptions.CannotDraw);
        _targetBitmap = _dc!.CreateBitmapFromDxgiSurface(backBuffer, bmpProps);
    }

    public void RenderAndPresent(
        ID3D11Texture2D? desktopTexture,
        OverlaySettings settings,
        string? titleText,
        string? subtitleText,
        float? opacity,
        float textAlpha = 1.0f)
    {
        if (_disposed || _dc == null) return;
        if (_swapChain == null || _targetBitmap == null)
            RecreateSwapChain(_bounds.Width, _bounds.Height);
        if (_targetBitmap == null || _swapChain == null) return;

        ID2D1Bitmap? desktopBmp = null;
        try
        {
            if (desktopTexture != null)
            {
                using var surf = desktopTexture.QueryInterface<IDXGISurface>();
                var props = new BitmapProperties1(
                    new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore),
                    96f, 96f, BitmapOptions.None);
                desktopBmp = _dc.CreateBitmapFromDxgiSurface(surf, props);
            }

            _pipeline.RenderFrost(
                _dc,
                _targetBitmap,
                desktopBmp,
                _bounds.Width,
                _bounds.Height,
                _dpi,
                settings.BlurIntensity,
                settings.Darkening,
                titleText,
                subtitleText,
                settings.ShowIndicator,
                _isPrimary,
                textAlpha,
                _renderCache);

            _swapChain.Present(0, PresentFlags.None);
            if (opacity.HasValue)
                SetOpacityImmediate(opacity.Value);
        }
        finally
        {
            desktopBmp?.Dispose();
        }
    }

    public void SetOpacityImmediate(float opacity)
    {
        if (_disposed || _effectGroup == null || _dcompDevice == null) return;
        _currentOpacity = Math.Clamp(opacity, 0f, 1f);
        _effectGroup.SetOpacity(_currentOpacity);
        if (_currentOpacity >= 0.999f || _currentOpacity <= 0.001f)
        {
            _scaleTransform?.SetScaleX(1.0f);
            _scaleTransform?.SetScaleY(1.0f);
        }
        _dcompDevice.Commit();
    }

    public void ResetTransitionImmediate(float opacity = 1.0f, float scale = 1.0f)
    {
        if (_disposed || _effectGroup == null || _dcompDevice == null) return;
        _currentOpacity = Math.Clamp(opacity, 0f, 1f);
        _effectGroup.SetOpacity(_currentOpacity);
        _scaleTransform?.SetScaleX(scale);
        _scaleTransform?.SetScaleY(scale);
        _dcompDevice.Commit();
    }

    /// <summary>
    /// Runs native hardware DirectComposition opacity + optical scale animation directly on the DWM
    /// GPU compositor thread synchronized with native monitor VSync (60/120/144/240 Hz, zero CPU wakeups).
    /// </summary>
    public bool AnimateTransition(float fromOpacity, float toOpacity, float fromScale, float toScale, int durationMs)
    {
        if (_disposed || _effectGroup == null || _dcompDevice == null) return false;
        double durationSec = Math.Max(0.016, durationMs / 1000.0);
        try
        {
            using var opAnim = BuildEaseOutAnimation(_dcompDevice, Math.Clamp(fromOpacity, 0f, 1f), Math.Clamp(toOpacity, 0f, 1f), durationSec);
            _effectGroup.SetOpacity(opAnim);

            IDCompositionAnimation? sxAnim = null;
            IDCompositionAnimation? syAnim = null;
            try
            {
                if (_scaleTransform != null && MathF.Abs(fromScale - toScale) > 0.0001f)
                {
                    sxAnim = BuildEaseOutAnimation(_dcompDevice, fromScale, toScale, durationSec);
                    syAnim = BuildEaseOutAnimation(_dcompDevice, fromScale, toScale, durationSec);
                    _scaleTransform.SetScaleX(sxAnim);
                    _scaleTransform.SetScaleY(syAnim);
                }
                else
                {
                    _scaleTransform?.SetScaleX(toScale);
                    _scaleTransform?.SetScaleY(toScale);
                }

                _currentOpacity = Math.Clamp(toOpacity, 0f, 1f);
                _dcompDevice.Commit();
                return true;
            }
            finally
            {
                sxAnim?.Dispose();
                syAnim?.Dispose();
            }
        }
        catch
        {
            return false;
        }
    }

    private static IDCompositionAnimation BuildEaseOutAnimation(IDCompositionDevice device, float from, float to, double durationSec)
    {
        // C2-smooth cubic ease-out k(u) = 3u - 3u^2 + u^3 (fast response at t=0, zero velocity & zero acceleration settle)
        float delta = to - from;
        float d1 = (float)durationSec;
        float d2 = d1 * d1;
        float d3 = d2 * d1;
        var anim = device.CreateAnimation();
        anim.AddCubic(0.0, from, 3f * delta / d1, -3f * delta / d2, delta / d3);
        anim.End(d1, to);
        return anim;
    }

    public void ShowOverCover()
    {
        if (_disposed || _hwnd.IsNull) return;
        _visible = true;
        PInvoke.SetWindowPos(
            _hwnd,
            HWND.HWND_TOPMOST,
            _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public void AssertTopmost()
    {
        if (_disposed || _hwnd.IsNull || !_visible) return;
        PInvoke.SetWindowPos(
            _hwnd,
            HWND.HWND_TOPMOST,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public void HideImmediate()
    {
        if (_disposed || _hwnd.IsNull || !_visible) return;
        _visible = false;
        PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_HIDE);
    }

    public void UpdateBounds(MonitorBounds bounds, uint dpi, bool isPrimary)
    {
        bool sizeChanged = bounds.Width != _bounds.Width || bounds.Height != _bounds.Height;
        _bounds = bounds;
        _dpi = dpi;
        _isPrimary = isPrimary;
        if (_disposed || _hwnd.IsNull) return;

        var flags = SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE |
            (_visible ? SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW : SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
        PInvoke.SetWindowPos(_hwnd, HWND.HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, flags);

        if (sizeChanged && _dc != null)
            RecreateSwapChain(bounds.Width, bounds.Height);
    }

    public void FreeGraphicsCaches()
    {
        if (_visible) return;
        _renderCache.Dispose();
        _targetBitmap?.Dispose();
        _targetBitmap = null;
        _dcompVisual?.SetContent(null);
        _swapChain?.Dispose();
        _swapChain = null;
    }

    private LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == PInvoke.WM_MOUSEACTIVATE)
            return (LRESULT)(nint)PInvoke.MA_NOACTIVATE; // swallow clicks, never steal focus
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _renderCache.Dispose();
        _targetBitmap?.Dispose();
        _dc?.Dispose();
        _swapChain?.Dispose();
        _scaleTransform?.Dispose();
        _effectGroup?.Dispose();
        _dcompVisual?.Dispose();
        _dcompTarget?.Dispose();
        _dcompDevice?.Dispose();
        if (!_hwnd.IsNull)
        {
            PInvoke.DestroyWindow(_hwnd);
            _hwnd = HWND.Null;
        }
        GC.KeepAlive(_wndProcDelegate);
    }
}
