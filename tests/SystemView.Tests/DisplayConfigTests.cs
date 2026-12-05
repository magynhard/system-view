using SystemView.Core.Discovery;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class DisplayConfigTests
{
    [Fact]
    public void UsesGnomeBuiltInFirstNumberingCurrentModeAndPrimaryState()
    {
        var data = DisplayConfig.Parse(DisplayFixture.DisplayReply());
        Assert.Equal(["eDP-1", "DP-1", "HDMI-1"], data.Select(m => m.Connector));
        Assert.Equal([1, 2, 3], data.Select(m => m.Number));
        Assert.True(data[1].Primary);
        Assert.Equal(75.0, data[1].Hz);
        Assert.Equal("1920 × 1080", data[1].Mode);
        Assert.False(data[2].Active);
        Assert.Equal(0.0, data[2].Hz);
    }

    [Fact]
    public void EnrichesMonitorsKeepingPreferredAndCurrentTimingsSeparate()
    {
        var monitors = Peripherals.ScanMonitors(new FixtureFiles());
        var monitor = DisplayConfig.Enrich(monitors, DisplayFixture.DisplayReply())[0];
        Assert.Equal(2, monitor.Number);
        Assert.True(monitor.Primary);
        Assert.Equal(75.0, monitor.CurrentHz);
        Assert.InRange(monitor.PreferredHz, 59.99, 60.01);

        var hdmi = monitors[0] with { Connector = "HDMI-A-1", VendorCode = "ACR", Serial = "external" };
        var enrichedHdmi = DisplayConfig.Enrich([hdmi], DisplayFixture.DisplayReply())[0];
        Assert.Equal(3, enrichedHdmi.Number);
        Assert.False(enrichedHdmi.Primary);
        Assert.False(enrichedHdmi.Active);

        var ambiguous = DisplayConfig.Enrich([monitors[0], monitors[0] with { GraphicsAddress = "0000:02:00.0" }], DisplayFixture.DisplayReply());
        Assert.Equal(2, ambiguous.Select(m => m.Number).Distinct().Count());
        Assert.All(ambiguous, m => Assert.Null(m.Primary));
        Assert.All(ambiguous, m => Assert.Equal(0.0, m.CurrentHz));

        var noCompositor = DisplayConfig.Enrich(monitors, null)[0];
        Assert.Equal(1, noCompositor.Number);
        Assert.Null(noCompositor.Primary);
        Assert.Empty(noCompositor.CurrentMode);
        Assert.Equal(0.0, noCompositor.CurrentHz);
    }
}
