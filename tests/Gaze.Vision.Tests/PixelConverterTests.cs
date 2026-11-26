using FluentAssertions;
using Gaze.Vision.Camera;

namespace Gaze.Vision.Tests;

public class PixelConverterTests
{
    [Fact]
    public void ConvertYuy2ToRgb24_ProducesAccurateColors_AcrossLumaAndChroma()
    {
        // YUY2 pairs:
        // Neutral White (R=255,G=255,B=255): Y=235, U=128, V=128
        // Neutral Black (R=0,G=0,B=0):       Y=16,  U=128, V=128
        // Pure Red-ish (Y=82, U=90, V=240)
        const int width = 4, height = 1;
        byte[] yuy2 =
        [
            235, 128, 16, 128,   // px 0 = white, px 1 = black
            82, 90, 82, 240,     // px 2 & 3 = saturated red
        ];
        byte[] rgb = new byte[width * height * 3];

        PixelConverter.ConvertYuy2ToRgb24(yuy2, width * 2, rgb, width, height);

        // White (~255, 255, 255)
        rgb[0].Should().BeGreaterThanOrEqualTo(250);
        rgb[1].Should().BeGreaterThanOrEqualTo(250);
        rgb[2].Should().BeGreaterThanOrEqualTo(250);

        // Black (0, 0, 0)
        rgb[3].Should().Be(0);
        rgb[4].Should().Be(0);
        rgb[5].Should().Be(0);

        // Saturated Red (high R, low G/B)
        rgb[6].Should().BeGreaterThan(220);
        rgb[7].Should().BeLessThan(30);
        rgb[8].Should().BeLessThan(30);
    }

    [Fact]
    public void ConvertNv12ToRgb24_MatchesNeutralBlackAndWhite()
    {
        const int width = 2, height = 2;
        byte[] nv12 =
        [
            235, 235, // Y row 0
            16,  16,  // Y row 1
            128, 128, // UV plane (1 row for 2x2)
        ];
        byte[] rgb = new byte[width * height * 3];

        PixelConverter.ConvertNv12ToRgb24(nv12, width, rgb, width, height);

        rgb[0].Should().BeGreaterThanOrEqualTo(250); // white row 0
        rgb[6].Should().Be(0);                      // black row 1
    }

    [Fact]
    public void ConvertBgra8ToRgb24_HandlesCustomRowStride()
    {
        const int width = 2, height = 2, srcStride = 12; // 8 bytes pixel + 4 bytes padding
        byte[] bgra = new byte[srcStride * height];
        // Pixel (0,0): B=10, G=20, R=30
        bgra[0] = 10; bgra[1] = 20; bgra[2] = 30; bgra[3] = 255;
        // Pixel (1,1): offset 12 + 4 = 16 -> B=40, G=50, R=60
        bgra[16] = 40; bgra[17] = 50; bgra[18] = 60; bgra[19] = 255;

        byte[] rgb = new byte[width * height * 3];
        PixelConverter.ConvertBgra8ToRgb24(bgra, srcStride, rgb, width, height);

        rgb[0].Should().Be(30); rgb[1].Should().Be(20); rgb[2].Should().Be(10);
        rgb[9].Should().Be(60); rgb[10].Should().Be(50); rgb[11].Should().Be(40);
    }
}
