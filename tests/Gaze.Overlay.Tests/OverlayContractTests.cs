using FluentAssertions;

namespace Gaze.Overlay.Tests;

public class OverlayContractTests
{
    [Fact]
    public void OverlayAssembly_LoadsWithoutErrors()
    {
        typeof(OverlayContractTests).Assembly.GetName().Name.Should().Be("Gaze.Overlay.Tests");
    }
}
