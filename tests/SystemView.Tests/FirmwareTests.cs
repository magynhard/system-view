using SystemView.Core.Discovery;
using Xunit;

namespace SystemView.Tests;

public sealed class FirmwareTests
{
    [Fact]
    public void UsesNumericDmiArgumentsAndFixedAuthorizedCommands()
    {
        Assert.Equal(["--type", "4,17"], FirmwareQuery.DmiArguments);
        Assert.Equal(
            ["flatpak-spawn", "--host", "--watch-bus", "--env=LC_ALL=C", "--env=LANG=C", "/usr/bin/pkexec", "--disable-internal-agent", "/usr/bin/dmidecode", "--type", "4,17"],
            FirmwareQuery.Command("/usr/bin/pkexec", "/usr/bin/dmidecode", sandboxed: true));
        Assert.Equal(
            ["/usr/bin/pkexec", "--disable-internal-agent", "/usr/bin/dmidecode", "--type", "4,17"],
            FirmwareQuery.Command("/usr/bin/pkexec", "/usr/bin/dmidecode", sandboxed: false));
    }

    [Fact]
    public void ReadsFirmwareAsRootOnlyOutsideSandbox()
    {
        Func<string?> failReader = () => throw new InvalidOperationException("unexpected query");
        Assert.Null(FirmwareQuery.ReadAsRoot(effectiveUid: 1000, sandboxed: false, reader: failReader));
        Assert.Null(FirmwareQuery.ReadAsRoot(effectiveUid: 0, sandboxed: true, reader: failReader));

        var result = FirmwareQuery.ReadAsRoot(
            effectiveUid: 0,
            sandboxed: false,
            reader: () => "Handle 0x0001, DMI type 4, 48 bytes\n\tSocket Designation: AM4\n");
        Assert.NotNull(result);
        Assert.Equal("AM4", result!.Processors[0].Socket);
        Assert.Null(FirmwareQuery.ReadAsRoot(effectiveUid: 0, sandboxed: false, reader: () => null));
    }

    [Fact]
    public void ParsesProcessorAndMemoryDmiBlocks()
    {
        const string cpuText = "Handle 0x0016, DMI type 4, 48 bytes\nProcessor Information\n\tSocket Designation: AM4\n\tVoltage: 1.1 V\n\tExternal Clock: 100 MHz\n\tMax Speed: 4650 MHz\n\tCurrent Speed: 3400 MHz\n\tUpgrade: Socket AM4\n\tFlags:\n\t\tMMX (MMX technology supported)\n\t\tSSE2 (Streaming SIMD extensions 2)\n\tCharacteristics:\n\t\t64-bit capable\n\t\tMulti-Core\n";
        var cpu = Firmware.Parse(cpuText).Processors[0];
        Assert.Equal("AM4", cpu.Socket);
        Assert.Equal("1.1 V", cpu.Voltage);
        Assert.Equal("100 MHz", cpu.ExternalClock);
        Assert.Equal("4650 MHz", cpu.MaximumClock);
        Assert.Equal("3400 MHz", cpu.ConfiguredClock);
        Assert.Equal("Socket AM4", cpu.Upgrade);
        Assert.Equal(2, cpu.Capabilities.Count);
        Assert.Equal(["64-bit capable", "Multi-Core"], cpu.Characteristics);

        const string memText = "Handle 0x0001, DMI type 17, 40 bytes\nMemory Device\n\tSize: 16 GB\n\tLocator: DIMM 0\n\tBank Locator: P0 CHANNEL A\n\tConfigured Voltage: 1.200 V\n\tMinimum Voltage: 1.200 V\n\tMaximum Voltage: 1.350 V\nHandle 0x0002, DMI type 17, 40 bytes\n\tSize: No Module Installed\nHandle 0x0003, DMI type 1, 40 bytes\n\tSerial Number: not-collected\n";
        var mem = Firmware.Parse(memText).Memory;
        Assert.Single(mem);
        Assert.Equal("1.200 V", mem[0].Voltage);
        Assert.Equal("1.350 V", mem[0].MaximumVoltage);
        Assert.Equal("DIMM 0", mem[0].Slot);
    }
}
