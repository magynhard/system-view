using SystemView.Core.Discovery;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class PeripheralsTests
{
    [Fact]
    public void DecodesConnectedMonitorEdidAndRejectsInvalidData()
    {
        var monitor = Inventory.Scan(new FixtureFiles()).Monitors[0];
        Assert.Equal("Dell", monitor.Vendor);
        Assert.Equal("ExamplePanel", monitor.Model);
        Assert.Equal("1234", monitor.ProductId);
        Assert.Equal("DP-1", monitor.Connector);
        Assert.Equal(600, monitor.WidthMm);
        Assert.Equal(340, monitor.HeightMm);
        Assert.Equal("1920 × 1080", monitor.PreferredMode);
        Assert.InRange(monitor.PreferredHz, 59.99, 60.01);
        Assert.Equal(["1920x1080", "1280x720"], monitor.Modes);
        Assert.True(monitor.Active);

        var invalid = FixtureFiles.Edid();
        invalid[10] ^= 1;
        foreach (var bytes in new[] { invalid, [0, 255], Array.Empty<byte>() })
        {
            var m = Peripherals.MonitorFromEdid("HDMI-A-1", bytes, ["1920x1080"], false);
            Assert.Empty(m.Model);
            Assert.Empty(m.Vendor);
            Assert.Equal(0.0, m.PreferredHz);
            Assert.Equal("HDMI-A-1", m.Connector);
            Assert.Equal(["1920x1080"], m.Modes);
        }
    }

    [Fact]
    public void ListsAudioCardsAndClassifiesInputDevicesWithoutDuplicateKeyboardMice()
    {
        var files = new FixtureFiles();
        var data = Inventory.Scan(files);
        Assert.Single(data.Audio);
        Assert.Equal("Example USB Audio", data.Audio[0].Name);
        Assert.Equal("USB-Audio", data.Audio[0].Driver);
        Assert.Equal(["Example Codec"], data.Audio[0].Codecs);

        Assert.Equal(["keyboard", "mouse"], data.Inputs.Select(i => i.Kind));
        Assert.Equal(["Example Keyboard", "Example Mouse"], data.Inputs.Select(i => i.Name));
        Assert.Equal("USB", data.Inputs[0].Bus);
        Assert.Equal("1234", data.Inputs[0].VendorId);

        files.Files["/sys/class/input/event4/dev"] = "13:68";
        files.Files["/run/udev/data/c13:68"] = "E:ID_INPUT_MOUSE=1\nE:ID_INPUT_TOUCHPAD=1\n";
        Assert.Equal("touchpad", Inventory.Scan(files).Inputs[^1].Kind);

        const string keyboard = "I: Bus=0003 Vendor=045e Product=082c Version=0111\nN: Name=\"Microsoft Ergonomic Keyboard\"\nP: Phys=usb-1/input0\nH: Handlers=kbd event3\n";
        const string duplicate = "I: Bus=0003 Vendor=045e Product=082c Version=0111\nN: Name=\"Microsoft Ergonomic Keyboard Mouse\"\nP: Phys=usb-1/input0\nH: Handlers=event4 mouse0\n";
        var other = duplicate.Replace("usb-1/input0", "usb-2/input0").Replace("event4 mouse0", "event5 mouse1");
        files = new FixtureFiles();
        files.Files["/proc/bus/input/devices"] = string.Join("\n", keyboard, duplicate, other);
        var inputs = Peripherals.ScanInputDevices(files);
        Assert.Equal(["Microsoft Ergonomic Keyboard", "Microsoft Ergonomic Keyboard Mouse"], inputs.Select(i => i.Name));
        Assert.Contains("event5", inputs[^1].Handlers);
    }

    [Fact]
    public void ReportsOnlyCommonCpuFlagsAndValidMemoryVoltages()
    {
        var files = new FixtureFiles();
        files.Files["/proc/cpuinfo"] = "processor: 0\nflags: fpu mmx avx2\n\nprocessor: 1\nflags: fpu mmx\n";
        Assert.Equal(["fpu", "mmx"], Inventory.Scan(files).Processor.Flags);

        var mod = Inventory.Scan(new FixtureFiles()).Memory.Modules[0];
        Assert.Equal(1.35, mod.Voltage);
        Assert.Equal(1.2, mod.MinimumVoltage);
        Assert.Equal(1.35, mod.MaximumVoltage);

        files.Files["/run/udev/data/+dmi:id"] += "E:MEMORY_DEVICE_0_CONFIGURED_VOLTAGE=1\n";
        Assert.Equal(0.0, Inventory.Scan(files).Memory.Modules[0].Voltage);
    }
}
