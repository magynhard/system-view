using SystemView.Core.Discovery;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class DriveTests
{
    [Fact]
    public void IdentifiesDriveVendorsAndTransportWithoutConfusingProtocols()
    {
        foreach (var vendor in new[] { "ATA", "SATA", "USB", "NVMe", "SCSI", "0x144d", "Generic", "Unknown" })
        {
            Assert.Empty(Inventory.DriveVendor("Unidentified model", new Dictionary<string, string> { ["ID_VENDOR"] = vendor }, vendor));
        }

        Assert.Equal(
            "Example Storage",
            Inventory.DriveVendor("Unidentified model", new Dictionary<string, string> { ["ID_VENDOR_FROM_DATABASE"] = "Example Storage" }, "ATA"));
        Assert.Equal(
            "Storage Company",
            Inventory.DriveVendor("Unrecognized model", new Dictionary<string, string> { ["ID_VENDOR"] = "Storage_Company" }, "ATA"));
        Assert.Empty(Inventory.DriveVendor("Kingstonish disk", new Dictionary<string, string>(), "ATA"));

        var files = new FixtureFiles();
        files.Files["/sys/block/sda/dev"] = "8:0";
        files.Files["/sys/block/sda/device/vendor"] = "ATA";
        files.Files["/sys/block/sda/queue/rotational"] = "0";
        files.Files["/run/udev/data/b8:0"] = "E:ID_MODEL_ENC=KINGSTON\\x20SA400S37960G\\x20\nE:ID_BUS=ata\nE:ID_ATA_SATA=1\n";
        var drive = Inventory.Scan(files).Drives.First(d => d.Name == "sda");
        Assert.Equal("KINGSTON SA400S37960G", drive.Model);
        Assert.Equal("Kingston", drive.Vendor);
        Assert.Equal("SATA", drive.Connection);
        Assert.Equal("SSD", drive.Kind);
    }

    [Fact]
    public void ReadsCachedAtaAndNvmeDriveHealthWithoutProbing()
    {
        var bus = new FixtureNetworkBus();
        bus.PropertiesMap[("/org/freedesktop/UDisks2/block_devices/sda", "org.freedesktop.UDisks2.Block")] =
            "({'Drive': <objectpath '/drive/a'>},)";
        bus.PropertiesMap[("/drive/a", "org.freedesktop.UDisks2.Drive.Ata")] =
            "({'SmartSupported': <true>, 'SmartEnabled': <true>, 'SmartUpdated': <uint64 123>, 'SmartFailing': <false>, 'SmartTemperature': <303.15>, 'SmartPowerOnSeconds': <uint64 72000>},)";

        var drives = Inventory.Scan(new FixtureFiles()).Drives;
        var sda = DriveHealthDiscovery.Scan(drives, bus).First(d => d.Name == "sda");
        Assert.False(sda.Health.Failing);
        Assert.InRange(sda.Health.Temperature!.Value, 29.99, 30.01);
        Assert.Equal(20UL, sda.Health.PowerOnHours);
        Assert.Equal(123UL, sda.Health.UpdatedAt);
        Assert.All(bus.Calls.Where(c => c.Service == DriveHealthDiscovery.Service), c => Assert.Equal("GetAll", c.Method));

        var uninitAta = new NetworkValue(FixtureNetworkBus.ParseVariant("{'SmartSupported': <true>, 'SmartEnabled': <true>, 'SmartUpdated': <uint64 0>, 'SmartFailing': <false>}"));
        Assert.Null(DriveHealthDiscovery.Parse(uninitAta, null).Failing);

        var nvme = new NetworkValue(FixtureNetworkBus.ParseVariant("{'SmartUpdated': <uint64 123>, 'SmartCriticalWarning': <['degraded']>, 'SmartTemperature': <uint16 308>, 'SmartPowerOnHours': <uint64 500>}"));
        var nvmeHealth = DriveHealthDiscovery.Parse(null, nvme);
        Assert.True(nvmeHealth.Failing);
        Assert.InRange(nvmeHealth.Temperature!.Value, 34.84, 34.86);
        Assert.Equal(500UL, nvmeHealth.PowerOnHours);
    }
}
