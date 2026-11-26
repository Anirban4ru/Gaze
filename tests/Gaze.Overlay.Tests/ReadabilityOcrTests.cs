using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using FluentAssertions;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Xunit.Abstractions;

namespace Gaze.Overlay.Tests;

/// <summary>
/// Automated OCR anti-readability suite against the production <see cref="BlurPipeline"/> (§16.4, FR-OVL-08).
/// Verifies unblurred text is cleanly legible to Windows OCR while production Frost rendering
/// reduces recovered words to &lt;= 2% across themes, resolutions, and DPI scales.
/// </summary>
public sealed class ReadabilityOcrTests : IDisposable
{
    private static readonly string[] s_targetTokens =
    [
        "CONFIDENTIAL", "FINANCIAL", "STATEMENT",
        "PROJECT", "AURORA", "REVENUE", "FORECAST", "QUARTERLY", "AUDIT",
        "ACCOUNT", "NUMBER", "NINE", "EIGHT", "SEVEN", "SIX", "FIVE", "FOUR", "THREE",
        "INTERNAL", "ONLY", "DISTRIBUTE", "BEYOND", "EXECUTIVE", "TEAM",
    ];

    private readonly ITestOutputHelper _output;
    private readonly BlurPipeline _pipeline;
    private readonly OcrEngine _ocr;

    public ReadabilityOcrTests(ITestOutputHelper output)
    {
        _output = output;
        _pipeline = new BlurPipeline();
        _ocr = OcrEngine.TryCreateFromLanguage(new Language("en-US"))
            ?? OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidOperationException("Windows OCR English language pack unavailable.");
    }

    [Theory]
    [InlineData(1920, 1080, 96, false)]
    [InlineData(1920, 1080, 96, true)]
    [InlineData(1920, 1080, 120, false)]
    [InlineData(1920, 1080, 144, false)]
    [InlineData(2880, 1800, 192, false)]
    [InlineData(2880, 1800, 192, true)]
    [InlineData(3840, 2160, 192, false)]
    public async Task ProductionFrostBlur_DefeatsOcrRecovery_AcrossDpiAndThemes(
        int width, int height, uint dpi, bool lightTheme)
    {
        using var dc = _pipeline.D2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        using var srcTarget = CreateRenderBitmap(dc, width, height);
        RenderReadableDocument(dc, srcTarget, width, height, dpi, lightTheme);

        byte[] baseBytes = ReadbackBgra(dc, srcTarget, width, height);
        double baseRate = await MeasureOcrRecoveryAsync(baseBytes, width, height);
        baseRate.Should().BeGreaterThanOrEqualTo(0.75,
            "baseline unblurred synthetic document must be genuinely legible to Windows OCR");

        using var frostedTarget = CreateRenderBitmap(dc, width, height);
        _pipeline.RenderFrost(
            dc,
            frostedTarget,
            srcTarget,
            width,
            height,
            dpi,
            blurIntensity: 0.8f,
            darkening: 0.35f,
            titleText: null,
            subtitleText: null,
            showIndicator: false,
            isPrimaryMonitor: true);

        byte[] blurBytes = ReadbackBgra(dc, frostedTarget, width, height);
        double blurRate = await MeasureOcrRecoveryAsync(blurBytes, width, height);

        _output.WriteLine(
            $"{width}x{height}@{dpi}dpi light={lightTheme}: baseline={baseRate:P1}, defaultBlur(0.8)={blurRate:P1}, sigma={BlurPipeline.ComputeEffectiveSigma(0.8f, dpi):F1}");

        blurRate.Should().BeLessThanOrEqualTo(0.02,
            $"blurred desktop at {width}x{height}@{dpi}dpi must leak <= 2% OCR tokens");
    }

    [Fact]
    public async Task BlurIntensitySweep_EvenMinimumSetting_DefeatsOcr()
    {
        const int width = 1920, height = 1080;
        const uint dpi = 96;

        using var dc = _pipeline.D2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        using var srcTarget = CreateRenderBitmap(dc, width, height);
        RenderReadableDocument(dc, srcTarget, width, height, dpi, lightTheme: true);

        foreach (float intensity in new[] { 0.1f, 0.3f, 0.5f, 0.8f, 1.0f })
        {
            using var frosted = CreateRenderBitmap(dc, width, height);
            _pipeline.RenderFrost(
                dc, frosted, srcTarget, width, height, dpi,
                intensity, darkening: 0.35f,
                titleText: null, subtitleText: null, showIndicator: false, isPrimaryMonitor: true);

            byte[] bytes = ReadbackBgra(dc, frosted, width, height);
            double rate = await MeasureOcrRecoveryAsync(bytes, width, height);
            _output.WriteLine($"Sweep intensity={intensity:F1} (sigma={BlurPipeline.ComputeEffectiveSigma(intensity, dpi):F1}) -> OCR={rate:P1}");
            rate.Should().BeLessThanOrEqualTo(0.02);
        }
    }

    [Fact]
    public async Task FrostCompositorMockup_ExportsInspectableScreenshot()
    {
        const int width = 1920, height = 1080;
        const uint dpi = 144;

        using var dc = _pipeline.D2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        using var srcTarget = CreateRenderBitmap(dc, width, height);
        RenderReadableDocument(dc, srcTarget, width, height, dpi, lightTheme: false);

        using var frosted = CreateRenderBitmap(dc, width, height);
        _pipeline.RenderFrost(
            dc, frosted, srcTarget, width, height, dpi,
            blurIntensity: 0.8f,
            darkening: 0.35f,
            titleText: "Privacy mode",
            subtitleText: "Press Ctrl+Alt+G to reveal",
            showIndicator: true,
            isPrimaryMonitor: true);

        byte[] pngBytes = ReadbackBgra(dc, frosted, width, height);
        string outDir = Path.Combine(FindRepoRoot(), "tools", "screenshots");
        Directory.CreateDirectory(outDir);
        string outPath = Path.Combine(outDir, "overlay-frost-mockup.png");
        await SavePngAsync(outPath, pngBytes, width, height, dpi);
        File.Exists(outPath).Should().BeTrue();
        new FileInfo(outPath).Length.Should().BeGreaterThan(20_000);
        _output.WriteLine($"Saved compositor preview to {outPath}");
    }

    private void RenderReadableDocument(ID2D1DeviceContext dc, ID2D1Bitmap1 target, int width, int height, uint dpi, bool lightTheme)
    {
        float scale = dpi / 96f;
        var bg = lightTheme ? new Color4(0.96f, 0.97f, 0.985f, 1f) : new Color4(0.075f, 0.09f, 0.12f, 1f);
        var fg = lightTheme ? new Color4(0.06f, 0.08f, 0.11f, 1f) : new Color4(0.93f, 0.95f, 0.97f, 1f);
        var accent = new Color4(0.18f, 0.45f, 0.82f, 1f);

        dc.Target = target;
        dc.BeginDraw();
        dc.Clear(bg);

        using var fgBrush = dc.CreateSolidColorBrush(fg);
        using var accentBrush = dc.CreateSolidColorBrush(accent);
        dc.FillRectangle(new RawRectF(width * 0.08f, height * 0.10f, width * 0.92f, height * 0.115f), accentBrush);

        using var h1 = _pipeline.DWriteFactory.CreateTextFormat("Segoe UI", FontWeight.Bold, FontStyle.Normal, FontStretch.Normal, 28f * scale);
        using var body14 = _pipeline.DWriteFactory.CreateTextFormat("Segoe UI", FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, 15f * scale);
        using var body11 = _pipeline.DWriteFactory.CreateTextFormat("Segoe UI", FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, 12f * scale);
        using var fine9 = _pipeline.DWriteFactory.CreateTextFormat("Segoe UI", FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, 10f * scale);

        dc.DrawText("CONFIDENTIAL FINANCIAL STATEMENT", h1,
            new RawRectF(width * 0.08f, height * 0.14f, width * 0.92f, height * 0.30f), fgBrush);
        dc.DrawText("PROJECT AURORA REVENUE FORECAST QUARTERLY AUDIT", body14,
            new RawRectF(width * 0.08f, height * 0.30f, width * 0.92f, height * 0.46f), fgBrush);
        dc.DrawText("ACCOUNT NUMBER NINE EIGHT SEVEN SIX FIVE FOUR THREE", body11,
            new RawRectF(width * 0.08f, height * 0.46f, width * 0.92f, height * 0.62f), fgBrush);
        dc.DrawText("INTERNAL ONLY DISTRIBUTE BEYOND EXECUTIVE TEAM", fine9,
            new RawRectF(width * 0.08f, height * 0.62f, width * 0.92f, height * 0.80f), fgBrush);

        dc.EndDraw();
        dc.Target = null;
    }

    private static ID2D1Bitmap1 CreateRenderBitmap(ID2D1DeviceContext dc, int width, int height)
    {
        var props = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96f, 96f, BitmapOptions.Target);
        return dc.CreateBitmap(new SizeI(width, height), IntPtr.Zero, 0, props);
    }

    private static byte[] ReadbackBgra(ID2D1DeviceContext dc, ID2D1Bitmap1 src, int width, int height)
    {
        var cpuProps = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96f, 96f, BitmapOptions.CpuRead | BitmapOptions.CannotDraw);
        using var staging = dc.CreateBitmap(new SizeI(width, height), IntPtr.Zero, 0, cpuProps);
        staging.CopyFromBitmap(src);

        var mapped = staging.Map(MapOptions.Read);
        try
        {
            byte[] dst = new byte[width * height * 4];
            int rowBytes = width * 4;
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(mapped.Bits, y * (int)mapped.Pitch), dst, y * rowBytes, rowBytes);
            }
            return dst;
        }
        finally
        {
            staging.Unmap();
        }
    }

    private async Task<double> MeasureOcrRecoveryAsync(byte[] bgraBytes, int width, int height)
    {
        using var sb = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
        sb.CopyFromBuffer(bgraBytes.AsBuffer());
        var result = await _ocr.RecognizeAsync(sb).AsTask();
        string full = result.Text ?? "";
        var foundWords = full.Split([' ', '\r', '\n', '\t', ',', '.', ':', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);

        int hits = s_targetTokens.Count(t => foundWords.Contains(t));
        return (double)hits / s_targetTokens.Length;
    }

    private static async Task SavePngAsync(string path, byte[] bgraBytes, int width, int height, uint dpi)
    {
        await using var fs = File.Open(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        using var ras = fs.AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)width, (uint)height, dpi, dpi, bgraBytes);
        await encoder.FlushAsync();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GAZE.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }

    public void Dispose() => _pipeline.Dispose();
}
