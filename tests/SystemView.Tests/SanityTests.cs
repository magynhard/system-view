using SystemView.Core;
using Xunit;

namespace SystemView.Tests;

public sealed class SanityTests
{
    [Fact]
    public void VersionAndAppIdAreValid()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+(?:[-+].+)?$", VersionInfo.Version);
        Assert.Equal("de.magynhard.SystemView", VersionInfo.AppId);
    }
}
