using FluentAssertions;

namespace Gaze.App.Tests;

public class AppContractTests
{
    [Fact]
    public void AppAssembly_IsAvailableForTesting()
    {
        typeof(Gaze.App.App).Assembly.GetName().Name.Should().Be("GAZE");
    }
}
