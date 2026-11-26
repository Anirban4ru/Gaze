using FluentAssertions;
using Gaze.Platform.Shell;

namespace Gaze.Integration.Tests;

public class TrayIconServiceTests
{
    [Fact]
    public void RenderTrayPixels_RespectsLightAndDarkTaskbarPolarity_AndStatusBadges()
    {
        uint[] darkNormal = TrayIconService.RenderTrayPixels(TrayVisualState.Normal, lightTaskbar: false, size: 32);
        uint[] lightNormal = TrayIconService.RenderTrayPixels(TrayVisualState.Normal, lightTaskbar: true, size: 32);
        uint[] darkPrivacy = TrayIconService.RenderTrayPixels(TrayVisualState.PrivacyActive, lightTaskbar: false, size: 32);
        uint[] darkError = TrayIconService.RenderTrayPixels(TrayVisualState.Error, lightTaskbar: false, size: 32);

        darkNormal.Length.Should().Be(32 * 32);
        lightNormal.Length.Should().Be(32 * 32);

        // Dark taskbar renders near-white glyph (#F4F4F4); light taskbar renders dark ink glyph (#1A1A1A).
        uint[] opaqueDark = darkNormal.Where(p => (p >> 24) >= 0xC0).Select(p => p & 0x00FFFFFFu).ToArray();
        uint[] opaqueLight = lightNormal.Where(p => (p >> 24) >= 0xC0).Select(p => p & 0x00FFFFFFu).ToArray();

        opaqueDark.Should().Contain(0x00F4F4F4u);
        opaqueLight.Should().Contain(0x001A1A1Au);

        // Status badge states add a distinct colored dot vs Normal.
        darkPrivacy.Should().NotEqual(darkNormal);
        darkError.Should().NotEqual(darkNormal);
    }
}
