using SystemView.Core.Discovery;
using SystemView.Core.Export;
using SystemView.Core.Models;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class SnapshotExportTests
{
    private static Snapshot SampleSnapshot()
    {
        var data = Inventory.Scan(
            new FixtureFiles(),
            desktop: "GNOME 50.5",
            connectivity: NetworkDiscovery.Scan(FixtureNetworkBus.CreateNetworkFiles(), new FixtureNetworkBus()));
        var gpu = data.Graphics[0];
        var monitor = data.Monitors[0];
        return data with
        {
            Runtime = new RuntimeInfo("Wayland", "x86_64", "KVM/QEMU", "Podman", "Flatpak"),
            AudioSession = new AudioSession("PulseAudio (on PipeWire 1.2)", "Speakers", "Microphone"),
            Graphics = [gpu with { ClockMhz = 1800, MemoryClockMhz = 1124, OpenGl = "4.6", Glsl = "4.60", OpenGlEs = "3.2", Vulkan = "1.3.280", VulkanDriver = "Example driver" }],
            Monitors = [monitor with { GraphicsAddress = gpu.Address, CurrentMode = "1920 × 1080", CurrentHz = 75.0, Number = 1, Primary = true }],
        };
    }

    [Fact]
    public void WritesEnglishOverviewReportIndependentOfLocale()
    {
        var text = SnapshotExport.Overview(SampleSnapshot());
        Assert.StartsWith("# System View — workstation", text);
        Assert.Contains("## Summary", text);
        Assert.Contains("### Hardware summary", text);
        Assert.Contains("- **Processor:** Example CPU 9000\n  - 2 cores · 4 threads", text);
        Assert.Contains("- **Mainboard:** Example Boards Board X570", text);
        Assert.Contains("- **Graphics:** Example Graphics · Example Graphics Exact GPU 5000 · 7.5 GiB", text);
        Assert.Contains("- **Monitors:** Dell · ExamplePanel · 1920 × 1080 · DP-1", text);
        Assert.Contains("- **Memory:** Example Memory · TEST-16G-DDR4 · 32.0 GiB · DDR4", text);
        Assert.Contains("- **Storage:** Example NVMe 1TB · 1.0 TB", text);
        Assert.Contains("- **Network:** Ethernet (LAN) · enp1s0 · Connected · 2.5 Gbit/s · 192.0.2.10\n  - Ethernet (LAN) · enp2s0 · Disconnected\n  - Wi-Fi · wlan0 · Connected · Test ä · 866.7 Mbit/s\n  - Bluetooth · Example Bluetooth · Active", text);
        Assert.Contains("- **Operating System:** Example Linux 1.0", text);
        Assert.Contains("- **Uptime:** 2 d 4 h 33 min", text);
        Assert.DoesNotContain("Aktiv", text);
        Assert.DoesNotContain("Laufzeit", text);
    }

    [Fact]
    public void WritesFullReportCoveringEveryDetailPage()
    {
        var firmware = Firmware.Parse("Handle 0x0016, DMI type 4, 48 bytes\nProcessor Information\n\tSocket Designation: AM4\n\tVoltage: 1.1 V\n\tExternal Clock: 100 MHz\n\tCurrent Speed: 3400 MHz\n\tMax Speed: 4650 MHz\n\tUpgrade: Socket AM4\nHandle 0x0017, DMI type 17, 40 bytes\nMemory Device\n\tSize: 16 GB\n\tLocator: DIMM 0\n\tManufacturer: Unknown\n\tPart Number: CMK32GX4M2E3200C16\n\tConfigured Voltage: 1.2 V\n");
        var text = SnapshotExport.Full(SampleSnapshot(), firmware);
        foreach (var heading in new[] { "## Graphics", "## Processor", "## Mainboard", "## Drives", "## Memory", "## Monitors", "## Audio", "## Input Devices", "## Network", "## Operating System" })
        {
            Assert.Contains(heading, text);
        }

        Assert.DoesNotContain("## Summary", text);
        Assert.Contains("- **Operating System:** Example Linux 1.0\n- **Kernel:** 6.18.0-example\n- **Desktop Environment:** GNOME 50.5\n- **Hostname:** workstation\n- **Uptime:** 2 d 4 h 33 min", text);
        Assert.Contains("### Runtime environment\n- **Session type:** Wayland\n- **System architecture:** x86_64\n- **Virtualization:** KVM/QEMU\n- **Container:** Podman\n- **Application format:** Flatpak", text);
        Assert.Contains("- **Current GPU clock:** 1800 MHz", text);
        Assert.Contains("- **Current PCIe link:** PCIe 3.0 · 8.0 GT/s · x8", text);
        Assert.Contains("- **Maximum PCIe link:** PCIe 4.0 · 16.0 GT/s · x16", text);
        Assert.Contains("- **GPU utilization:** 27.0 %", text);
        Assert.Contains("- **GPU power:** 42.5 W", text);
        Assert.Contains("- **Connected monitors:** Monitor 1 (Primary) · DP-1 · 1920 × 1080 · 75.0 Hz", text);
        Assert.Contains("- **Socket:** AM4", text);
        Assert.Contains("- **Base clock:** 3.4 GHz", text);
        Assert.Contains("- **L3 cache (Data and instructions):** 1 × 32.0 MiB · 32.0 MiB total", text);
        Assert.Contains("### Boot and security\n- **Boot mode:** UEFI\n- **Secure Boot:** Active\n- **TPM:** TPM 2.0", text);
        Assert.Contains("- **Battery health:** 90.0 %", text);
        Assert.Contains("- **Estimated time to full:** 30 min", text);
        Assert.Contains("- **CPU Package:** 42.5 °C", text);
        Assert.Contains("- **Fan 1:** 1200 rpm", text);
        Assert.Contains("- **Model:** Example Memory Vengeance LPX · CMK32GX4M2E3200C16\n  - 16.0 GiB · DDR4 · 3200 MT/s", text);
        Assert.Contains("- **Voltage:** 1.2 V", text);
        Assert.Contains("- **Signal strength:** -48 dBm", text);
    }

    [Fact]
    public void KeepsFirmwareAssociatedPerSocketAndToleratesMissingSections()
    {
        var firmware = Firmware.Parse("Handle 0x0001, DMI type 4, 48 bytes\nProcessor Information\n\tSocket Designation: CPU A\n\tVoltage: 1.1 V\nHandle 0x0002, DMI type 4, 48 bytes\nProcessor Information\n\tSocket Designation: CPU B\n\tVoltage: 1.2 V\n");
        var text = SnapshotExport.Full(SampleSnapshot(), firmware);
        Assert.Contains("### Socket 1\n- **Socket:** CPU A", text);
        Assert.Contains("### Socket 2\n- **Socket:** CPU B", text);
        Assert.Contains("### Additional processor information · Socket 1\n- **Voltage:** 1.1 V", text);
        Assert.Contains("### Additional processor information · Socket 2\n- **Voltage:** 1.2 V", text);

        var files = new FixtureFiles();
        files.Files.Clear();
        files.BinaryFiles.Clear();
        files.Directories.Clear();
        var emptyReport = SnapshotExport.Full(Inventory.Scan(files), null);
        Assert.StartsWith("# System View — Unknown system", emptyReport);
        Assert.Contains("- **Uptime:** Unknown", emptyReport);
        Assert.Contains("- **Display controller:** Unknown", emptyReport);
        Assert.DoesNotContain("- **Manufacturer:** \n", emptyReport);
    }
}
