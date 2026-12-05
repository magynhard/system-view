using SystemView.Core;
using Xunit;

namespace SystemView.Tests;

public sealed class SanityTests
{
    [Fact]
    public void VersionIs050()
    {
        Assert.Equal("0.5.0", VersionInfo.Version);
        Assert.Equal("de.magynhard.SystemView", VersionInfo.AppId);
    }
}
