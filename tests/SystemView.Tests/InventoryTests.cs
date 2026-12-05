using SystemView.Core.Discovery;
using SystemView.Core.Models;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class InventoryTests
{
    [Fact]
    public void IdentifiesProcessorAndCountsPhysicalCoresIndependentlyOfThreads()
    {
        var cpu = Inventory.Scan(new FixtureFiles()).Processor;
        Assert.Equal("Example CPU 9000", cpu.Name);
        Assert.Equal("ExampleVendor", cpu.Vendor);
        Assert.Equal(2, cpu.Cores);
        Assert.Equal(4, cpu.Threads);
        Assert.Equal(1, cpu.Sockets);
        Assert.NotEmpty(cpu.Architecture);
    }

    [Fact]
    public void DoesNotInventPhysicalCoreCountsIfTopologyUnavailable()
    {
        var files = new FixtureFiles();
        files.Directories["/sys/devices/system/cpu"] = [];
        var cpu = Inventory.Scan(files).Processor;
        Assert.Equal(0, cpu.Cores);
        Assert.Equal(4, cpu.Threads);
    }

    [Fact]
    public void ReadsOsNamesMainboardIdentificationAndKernelMemory()
    {
        var data = Inventory.Scan(new FixtureFiles());
        Assert.Equal("Example Linux 1.0", data.Os);
        Assert.Equal("workstation", data.Hostname);
        Assert.Equal("Board X570", data.Mainboard.Name);
        Assert.Equal("1.20", data.Mainboard.BiosVersion);
        Assert.Equal("uefi", data.Mainboard.BootMode);
        Assert.True(data.Mainboard.SecureBoot);
        Assert.True(data.Mainboard.TpmPresent);
        Assert.Equal(["2.0"], data.Mainboard.TpmVersions);
        Assert.Equal(32_768_000_000UL, data.Memory.Total);
        Assert.Equal(16_384_000_000UL, data.Memory.Available);
        Assert.Equal(8_192_000_000UL, data.Memory.Swap);
    }

    [Fact]
    public void DistinguishesDisabledUnavailableAndMalformedBootSecurity()
    {
        var files = new FixtureFiles();
        const string secureBoot = "/sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c";
        files.BinaryFiles[secureBoot] = [7, 0, 0, 0, 0];
        Assert.False(Inventory.ScanMainboard(files).SecureBoot);

        files.BinaryFiles[secureBoot] = [7, 0, 0, 0, 2];
        Assert.Null(Inventory.ScanMainboard(files).SecureBoot);

        files.BinaryFiles.Remove(secureBoot);
        files.Directories.Remove("/sys/firmware/efi");
        files.Directories["/sys/class/tpm"] = [];
        var legacy = Inventory.ScanMainboard(files);
        Assert.Equal("legacy", legacy.BootMode);
        Assert.Null(legacy.SecureBoot);
        Assert.False(legacy.TpmPresent);

        files.Directories.Remove("/sys/firmware");
        files.Directories.Remove("/sys/class/tpm");
        var unknown = Inventory.ScanMainboard(files);
        Assert.Empty(unknown.BootMode);
        Assert.Null(unknown.TpmPresent);
    }

    [Fact]
    public void ResolvesMultipleGpuModelsAndExcludesNonDisplayPciDevices()
    {
        var graphics = Inventory.Scan(new FixtureFiles()).Graphics;
        Assert.Equal(["Example Graphics Exact GPU 5000", "Second Vendor Integrated GPU"], graphics.Select(g => g.Name));
        Assert.Equal("examplegpu", graphics[0].Driver);
        Assert.Equal(8_000_000_000UL, graphics[0].Memory);
        Assert.Equal("0000:01:00.0", graphics[0].Address);
    }

    [Fact]
    public void PreservesPciIdentifiersIfLocalNameDatabaseUnavailable()
    {
        var files = new FixtureFiles();
        files.Files.Remove("/usr/share/hwdata/pci.ids");
        Assert.Equal("PCI 1234:abcd", Inventory.Scan(files).Graphics[0].Name);
    }

    [Fact]
    public void IdentifiesAmdVariantsByDeviceAndRevisionAndBoardSeparately()
    {
        var files = new FixtureFiles();
        const string basePath = "/sys/bus/pci/devices/0000:01:00.0";
        files.Files[$"{basePath}/vendor"] = "0x1002";
        files.Files[$"{basePath}/device"] = "0x7480";
        files.Files[$"{basePath}/revision"] = "0xcf";
        files.Files[$"{basePath}/subsystem_vendor"] = "0x1043";
        files.Files[$"{basePath}/subsystem_device"] = "0x05fb";
        files.Files["/usr/share/hwdata/pci.ids"] = "1002  AMD\n\t7480  Navi 33 family\n\t\t1043 05fb  Example board edition\n1043  ASUSTeK Computer Inc.\n";
        files.Files["/usr/share/libdrm/amdgpu.ids"] = "# IDs\n7480, C0, AMD Radeon RX 7600 XT\n7480, CF, AMD Radeon RX 7600\n";

        var gpu = Inventory.Scan(files).Graphics[0];
        Assert.Equal("AMD Radeon RX 7600", gpu.Name);
        Assert.Equal("AMD Radeon RX 7600", gpu.Model);
        Assert.Equal("AMD Navi 33 family", gpu.ModelGroup);
        Assert.Equal("AMD", gpu.Vendor);
        Assert.Equal("ASUSTeK Computer Inc.", gpu.BoardVendor);
        Assert.Equal("Example board edition", gpu.BoardModel);
        Assert.Equal("1043:05fb", gpu.SubsystemId);
        Assert.Equal(GraphicsModelSource.AmdDatabase, gpu.ModelSource);

        files.Files[$"{basePath}/revision"] = "0xc0";
        Assert.Equal("AMD Radeon RX 7600 XT", Inventory.Scan(files).Graphics[0].Model);

        files.Files[$"{basePath}/revision"] = "0xff";
        var unknown = Inventory.Scan(files).Graphics[0];
        Assert.Empty(unknown.Model);
        Assert.Equal(GraphicsModelSource.Unknown, unknown.ModelSource);
        Assert.Equal("Example board edition", unknown.Name);
    }

    [Fact]
    public void PrefersDriverReportedModelAndDoesNotApplyAmdNamesToOtherVendor()
    {
        var files = new FixtureFiles();
        const string basePath = "/sys/bus/pci/devices/0000:01:00.0";
        files.Files[$"{basePath}/device"] = "0x7480";
        files.Files[$"{basePath}/revision"] = "0xcf";
        files.Files["/usr/share/libdrm/amdgpu.ids"] = "7480, CF, AMD Radeon RX 7600\n";
        Assert.Empty(Inventory.Scan(files).Graphics[0].Model);

        files.Files[$"{basePath}/product_name"] = "Driver-reported graphics model";
        var gpu = Inventory.Scan(files).Graphics[0];
        Assert.Equal("Driver-reported graphics model", gpu.Model);
        Assert.Equal(GraphicsModelSource.Driver, gpu.ModelSource);
    }

    [Fact]
    public void KeepsSubsystemNamesScopedToParentPciDevice()
    {
        var files = new FixtureFiles();
        files.Files["/usr/share/hwdata/pci.ids"] = "1234  Example Graphics\n\tabcd  Model A\n\t\t1043 0001  Board A\n\tffff  Model B\n\t\t1043 0001  Board B\n5678  Other Vendor\n\t0001  Model C\n\t\t1043 0001  Board C\n";
        var names = Inventory.ScanPciNames(files);
        Assert.Equal("Board A", names.Subsystems["1234:abcd:1043:0001"]);
        Assert.Equal("Board B", names.Subsystems["1234:ffff:1043:0001"]);
        Assert.Equal("Board C", names.Subsystems["5678:0001:1043:0001"]);
    }

    [Fact]
    public void CountsOnlyRealDrivesAndIgnoresMalformedCapacities()
    {
        var drives = Inventory.Scan(new FixtureFiles()).Drives;
        Assert.Equal(["nvme0n1", "sda"], drives.Select(d => d.Name));
        Assert.Equal([1_000_000_000_000UL, 2_000_000_000_000UL], drives.Select(d => d.Bytes));
        Assert.Equal(["NVMe SSD", "HDD"], drives.Select(d => d.Kind));

        var files = new FixtureFiles();
        foreach (var size in new[] { "0", "invalid", ulong.MaxValue.ToString() })
        {
            files.Files["/sys/block/sda/size"] = size;
            Assert.Equal(["nvme0n1"], Inventory.Scan(files).Drives.Select(d => d.Name));
        }
    }

    [Fact]
    public void ToleratesMissingSysfsAndMalformedMemoryValues()
    {
        var files = new FixtureFiles();
        files.Files.Clear();
        files.BinaryFiles.Clear();
        files.Directories.Clear();
        files.Files["/proc/meminfo"] = $"MemTotal: garbage\nMemAvailable: {ulong.MaxValue} kB";
        var data = Inventory.Scan(files);
        Assert.Empty(data.Processor.Name);
        Assert.Equal(0UL, data.Memory.Total);
        Assert.Equal(0UL, data.Memory.Available);
        Assert.Empty(data.Drives);
        Assert.Empty(data.Graphics);
        Assert.Empty(data.Mainboard.Name);
    }

    [Fact]
    public void ParsesFieldsAndUptimeSafely()
    {
        var fields = Inventory.ParseFields("# ignored=x\nNAME='Test=Linux'\nID=test\nBROKEN\n", '=');
        Assert.Equal("Test=Linux", fields["NAME"]);
        Assert.Equal("test", fields["ID"]);
        Assert.Equal(2, fields.Count);

        Assert.Equal(189234.54, Inventory.Scan(new FixtureFiles()).Uptime);
        Assert.Equal(0.0, Inventory.UptimeSeconds(""));
        Assert.Equal(0.0, Inventory.UptimeSeconds("garbage 5"));
        Assert.Equal(0.0, Inventory.UptimeSeconds("-3 0"));
        Assert.Equal(42.75, Inventory.UptimeSeconds("42.75 99.5"));
    }

    [Fact]
    public void LinuxFilesReadsFromInjectedRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"system-view-fixture-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "etc"));
            File.WriteAllText(Path.Combine(root, "etc", "os-release"), "test\n");
            var files = new LinuxFiles(root, sandboxed: false);
            Assert.Equal("test", files.Read("/etc/os-release"));
            Assert.Equal(string.Empty, files.Read("/missing"));
            Assert.Empty(files.Children("/missing"));
            Assert.Equal(string.Empty, files.LinkName("/missing"));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void FormatsCapacitiesInBinaryAndDecimalUnits()
    {
        Assert.Equal("64.0 GiB", ByteFormatter.FormatBytes(68_719_476_736UL, binary: true));
        Assert.Equal("8.0 GiB", ByteFormatter.FormatBytes(8_589_934_592UL, binary: true));
        Assert.Equal("8.0 GiB", ByteFormatter.FormatBytes(8_573_157_376UL, binary: true));
        Assert.Equal("62.7 GiB", ByteFormatter.FormatBytes(65_766_416UL * 1024UL, binary: true));
        Assert.Equal("1.0 KiB", ByteFormatter.FormatBytes(1024UL, binary: true));
        Assert.Equal("1023.0 B", ByteFormatter.FormatBytes(1023UL, binary: true));

        Assert.Equal("1.0 TB", ByteFormatter.FormatBytes(1_000_000_000_000UL));
        Assert.Equal("32.0 GB", ByteFormatter.FormatBytes(32_000_000_000UL));
        Assert.Equal("8.6 GB", ByteFormatter.FormatBytes(8_573_157_376UL));
        Assert.Equal("999.0 B", ByteFormatter.FormatBytes(999UL));
    }
}
