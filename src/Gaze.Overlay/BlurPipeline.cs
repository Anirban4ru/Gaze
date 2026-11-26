using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Gaze.Overlay;

/// <summary>
/// Per-window Direct2D GPU resource cache reused across Frost redraws to eliminate per-frame allocations.
/// </summary>
public sealed class FrostRenderCache : IDisposable
{
    public ID2D1Bitmap1? NoiseBitmap { get; set; }
    public ID2D1Bitmap1? DownBitmap { get; set; }
    public int DownW { get; set; }
    public int DownH { get; set; }
    public GaussianBlur? BlurEffect { get; set; }

    public void Dispose()
    {
        BlurEffect?.Dispose();
        BlurEffect = null;
        DownBitmap?.Dispose();
        DownBitmap = null;
        DownW = 0;
        DownH = 0;
        NoiseBitmap?.Dispose();
        NoiseBitmap = null;
    }
}

/// <summary>
/// Shared Direct3D11 / Direct2D1 / DirectWrite offscreen & composition blur pipeline (§8.3, §8.10).
/// Used identically for live Frost windows and automated OCR readability verification (§16.4).
/// </summary>
public sealed class BlurPipeline : IDisposable
{
    public ID3D11Device D3dDevice { get; }
    public IDXGIDevice DxgiDevice { get; }
    public ID2D1Factory1 D2dFactory { get; }
    public ID2D1Device D2dDevice { get; }
    public IDWriteFactory DWriteFactory { get; }

    private readonly byte[] _noiseTileBytes;
    private readonly ConcurrentDictionary<uint, (IDWriteTextFormat Title, IDWriteTextFormat Sub)> _textFormats = new();

    public BlurPipeline()
    {
        D3dDevice = D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.BgraSupport);
        DxgiDevice = D3dDevice.QueryInterface<IDXGIDevice>();
        D2dFactory = D2D1.D2D1CreateFactory<ID2D1Factory1>();
        D2dDevice = D2dFactory.CreateDevice(DxgiDevice);
        DWriteFactory = DWrite.DWriteCreateFactory<IDWriteFactory>();
        _noiseTileBytes = GenerateNoiseTile(128, 128);
    }

    /// <summary>
    /// Maps normalized user blurIntensity [0.1..1.0] and monitor DPI into effective full-resolution
    /// Gaussian sigma. Calibrated against S6 OCR sweep so >= 0.1 always defeats OCR across 100-200% DPI.
    /// </summary>
    public static float ComputeEffectiveSigma(float blurIntensity, uint dpi)
    {
        float clamped = Math.Clamp(blurIntensity, 0.1f, 1.0f);
        float baseSigma = 6.0f + clamped * 24.0f; // 0.8 default -> 25.2f; 0.1 min -> 8.4f (S6 threshold >= 3.0f)
        return baseSigma * (dpi / 96.0f);
    }

    /// <summary>
    /// Renders frosted overlay (blurred desktop if provided, else frosted gradient + noise + indicator text)
    /// into <paramref name="targetBitmap"/>.
    /// </summary>
    public void RenderFrost(
        ID2D1DeviceContext dc,
        ID2D1Bitmap1 targetBitmap,
        ID2D1Bitmap? desktopSnapshot,
        int widthPx,
        int heightPx,
        uint dpi,
        float blurIntensity,
        float darkening,
        string? titleText,
        string? subtitleText,
        bool showIndicator,
        bool isPrimaryMonitor,
        float textAlpha = 1.0f,
        FrostRenderCache? cache = null)
    {
        dc.Target = targetBitmap;
        dc.BeginDraw();

        ID2D1Bitmap1? localDownBmp = null;
        GaussianBlur? localBlur = null;
        ID2D1Bitmap1? localGrainBmp = null;

        try
        {
            if (desktopSnapshot != null)
            {
                // 1/4 downscale -> GaussianBlur(BorderMode.Hard) -> 4x upscale (§8.3, S6)
                int downW = Math.Max(16, widthPx / 4);
                int downH = Math.Max(16, heightPx / 4);
                var downProps = new BitmapProperties1(
                    new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                    96f, 96f, BitmapOptions.Target);

                ID2D1Bitmap1 downBmp;
                if (cache != null)
                {
                    if (cache.DownBitmap == null || cache.DownW != downW || cache.DownH != downH)
                    {
                        cache.DownBitmap?.Dispose();
                        cache.DownBitmap = dc.CreateBitmap(new SizeI(downW, downH), IntPtr.Zero, 0, downProps);
                        cache.DownW = downW;
                        cache.DownH = downH;
                    }
                    downBmp = cache.DownBitmap;
                }
                else
                {
                    localDownBmp = dc.CreateBitmap(new SizeI(downW, downH), IntPtr.Zero, 0, downProps);
                    downBmp = localDownBmp;
                }

                dc.Target = downBmp;
                dc.DrawBitmap(
                    desktopSnapshot,
                    new RawRectF(0, 0, downW, downH),
                    1.0f,
                    Vortice.Direct2D1.BitmapInterpolationMode.Linear,
                    new RawRectF(0, 0, desktopSnapshot.PixelSize.Width, desktopSnapshot.PixelSize.Height));

                dc.Target = targetBitmap;
                float effectiveSigma = ComputeEffectiveSigma(blurIntensity, dpi);
                float downSigma = effectiveSigma / 4.0f;

                GaussianBlur blur;
                if (cache != null)
                {
                    cache.BlurEffect ??= new GaussianBlur(dc);
                    blur = cache.BlurEffect;
                }
                else
                {
                    localBlur = new GaussianBlur(dc);
                    blur = localBlur;
                }
                blur.SetInput(0, downBmp, true);
                blur.StandardDeviation = downSigma;
                blur.BorderMode = BorderMode.Hard; // clamped edges prevent sharp edge leakage (§8.7)

                dc.Transform = Matrix3x2.CreateScale((float)widthPx / downW, (float)heightPx / downH);
                dc.DrawImage(blur);
                dc.Transform = Matrix3x2.Identity;
            }
            else
            {
                // Tier D opaque dark-glass gradient backdrop
                using var gradStops = dc.CreateGradientStopCollection([
                    new GradientStop(0.0f, new Color4(0.055f, 0.067f, 0.086f, 1.0f)), // #0E1116
                    new GradientStop(1.0f, new Color4(0.094f, 0.114f, 0.149f, 1.0f)), // #181D26
                ]);
                using var grad = dc.CreateLinearGradientBrush(
                    new LinearGradientBrushProperties(new Vector2(0, 0), new Vector2(widthPx, heightPx)),
                    gradStops);
                dc.FillRectangle(new RawRectF(0, 0, widthPx, heightPx), grad);
            }

            // Darkening tint
            float darkAlpha = desktopSnapshot != null ? Math.Clamp(darkening, 0f, 0.85f) : 0.25f;
            using var darkBrush = dc.CreateSolidColorBrush(new Color4(0.045f, 0.055f, 0.078f, darkAlpha));
            dc.FillRectangle(new RawRectF(0, 0, widthPx, heightPx), darkBrush);

            // Subtle radial vignette (§8.10)
            using var vigStops = dc.CreateGradientStopCollection([
                new GradientStop(0.0f, new Color4(0.03f, 0.04f, 0.06f, 0.0f)),
                new GradientStop(1.0f, new Color4(0.02f, 0.025f, 0.04f, 0.35f)),
            ]);
            using var vignette = dc.CreateRadialGradientBrush(
                new RadialGradientBrushProperties(
                    new Vector2(widthPx * 0.5f, heightPx * 0.5f),
                    Vector2.Zero,
                    widthPx * 0.65f,
                    heightPx * 0.65f),
                vigStops);
            dc.FillRectangle(new RawRectF(0, 0, widthPx, heightPx), vignette);

            // Very fine tiled grain to defeat 8-bit gradient banding (§8.10)
            ID2D1Bitmap1 grainBmp;
            if (cache != null)
            {
                cache.NoiseBitmap ??= CreateNoiseBitmap(dc);
                grainBmp = cache.NoiseBitmap;
            }
            else
            {
                localGrainBmp = CreateNoiseBitmap(dc);
                grainBmp = localGrainBmp;
            }
            using var grainBrush = dc.CreateBitmapBrush(
                grainBmp,
                new BitmapBrushProperties1 { ExtendModeX = ExtendMode.Wrap, ExtendModeY = ExtendMode.Wrap, InterpolationMode = Vortice.Direct2D1.InterpolationMode.NearestNeighbor });
            grainBrush.Opacity = 0.045f;
            dc.FillRectangle(new RawRectF(0, 0, widthPx, heightPx), grainBrush);

            // Minimal centred typography + tiny GAZE iris mark on primary monitor (§6.5, §8.10)
            if (isPrimaryMonitor && showIndicator && textAlpha > 0.01f && !string.IsNullOrEmpty(titleText))
            {
                DrawCenteredIndicator(dc, widthPx, heightPx, dpi, titleText, subtitleText, textAlpha);
            }
        }
        finally
        {
            localGrainBmp?.Dispose();
            localBlur?.Dispose();
            localDownBmp?.Dispose();
            dc.EndDraw();
            dc.Target = null;
        }
    }

    private void DrawCenteredIndicator(
        ID2D1DeviceContext dc,
        int widthPx,
        int heightPx,
        uint dpi,
        string titleText,
        string? subtitleText,
        float alpha)
    {
        float scale = dpi / 96.0f;
        float cx = widthPx * 0.5f;
        float cy = heightPx * 0.48f; // optically slightly above geometric center (§6.5)

        // Clean architectural GAZE optical eye mark above title
        float markY = cy - 54f * scale;
        using var markBrush = dc.CreateSolidColorBrush(new Color4(0.95f, 0.96f, 0.97f, 0.92f * alpha));
        using var irisRingBrush = dc.CreateSolidColorBrush(new Color4(0.72f, 0.75f, 0.80f, 0.90f * alpha));
        using var geom = D2dFactory.CreatePathGeometry();
        using (var sink = geom.Open())
        {
            float hw = 21f * scale;
            float rArc = 25f * scale;
            sink.BeginFigure(new Vector2(cx - hw, markY), FigureBegin.Hollow);
            sink.AddArc(new ArcSegment(new Vector2(cx + hw, markY), new Size(rArc, rArc), 0f, SweepDirection.Clockwise, ArcSize.Small));
            sink.AddArc(new ArcSegment(new Vector2(cx - hw, markY), new Size(rArc, rArc), 0f, SweepDirection.Clockwise, ArcSize.Small));
            sink.EndFigure(FigureEnd.Closed);
            sink.Close();
        }
        dc.DrawGeometry(geom, markBrush, 1.9f * scale);
        dc.DrawEllipse(new Ellipse(new Vector2(cx, markY), 7.8f * scale, 7.8f * scale), irisRingBrush, 1.6f * scale);
        dc.FillEllipse(new Ellipse(new Vector2(cx + 2.2f * scale, markY - 1.8f * scale), 2.3f * scale, 2.3f * scale), markBrush);

        var (titleFormat, subFormat) = _textFormats.GetOrAdd(dpi, d =>
        {
            float s = d / 96.0f;
            var tf = DWriteFactory.CreateTextFormat("Segoe UI Variable Display", FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, 34f * s);
            tf.TextAlignment = TextAlignment.Center;
            var sf = DWriteFactory.CreateTextFormat("Segoe UI Variable Text", FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, 15f * s);
            sf.TextAlignment = TextAlignment.Center;
            return (tf, sf);
        });

        var titleRect = new RawRectF(widthPx * 0.1f, cy - 12f * scale, widthPx * 0.9f, cy + 56f * scale);
        var shadowRect = new RawRectF(titleRect.Left, titleRect.Top + 2f * scale, titleRect.Right, titleRect.Bottom + 2f * scale);

        using var shadowBrush = dc.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.55f * alpha));
        using var textBrush = dc.CreateSolidColorBrush(new Color4(0.933f, 0.945f, 0.961f, alpha)); // #EEF1F5
        dc.DrawText(titleText, titleFormat, shadowRect, shadowBrush);
        dc.DrawText(titleText, titleFormat, titleRect, textBrush);

        if (!string.IsNullOrEmpty(subtitleText))
        {
            using var subBrush = dc.CreateSolidColorBrush(new Color4(0.647f, 0.686f, 0.737f, 0.9f * alpha)); // #A5AFBC
            var subRect = new RawRectF(widthPx * 0.1f, cy + 44f * scale, widthPx * 0.9f, cy + 88f * scale);
            dc.DrawText(subtitleText, subFormat, subRect, subBrush);
        }
    }

    private ID2D1Bitmap1 CreateNoiseBitmap(ID2D1DeviceContext dc)
    {
        var props = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96f, 96f);
        unsafe
        {
            fixed (byte* ptr = _noiseTileBytes)
            {
                return dc.CreateBitmap(new SizeI(128, 128), (IntPtr)ptr, 128 * 4, props);
            }
        }
    }

    private static byte[] GenerateNoiseTile(int w, int h)
    {
        var rng = new Random(1337);
        byte[] data = new byte[w * h * 4];
        for (int i = 0; i < data.Length; i += 4)
        {
            byte v = (byte)rng.Next(0, 256);
            data[i] = v; data[i + 1] = v; data[i + 2] = v; data[i + 3] = 255;
        }
        return data;
    }

    public void Dispose()
    {
        foreach (var pair in _textFormats.Values)
        {
            pair.Title.Dispose();
            pair.Sub.Dispose();
        }
        _textFormats.Clear();
        DWriteFactory.Dispose();
        D2dDevice.Dispose();
        D2dFactory.Dispose();
        DxgiDevice.Dispose();
        D3dDevice.Dispose();
    }
}
