using SystemView.Core.Discovery;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class GraphicsDiagnosticsTests
{
    private const string GlReport = "Vendor: Example (0x1234)\nDevice: Example GPU (0xabcd)\nAccelerated: yes\nOpenGL core profile version string: 4.6 (Core Profile) Mesa\nOpenGL core profile shading language version string: 4.60\nOpenGL renderer string: Example GPU\nOpenGL ES profile version string: OpenGL ES 3.2\n";
    private const string VkReport = "Vulkan Instance Version: 1.4.999\nGPU0:\napiVersion = 1.3.280\nvendorID = 0x1234\ndeviceID = 0xabcd\ndeviceType = PHYSICAL_DEVICE_TYPE_DISCRETE_GPU\ndriverVersion = 1.2\ndriverName = example\ndriverInfo = Driver 1.2\n";

    [Fact]
    public void MatchesPciIdsAndReportsDeviceVulkanVersion()
    {
        var calls = new List<(string Command, IReadOnlyDictionary<string, string> Env)>();
        string Runner(string cmd, IReadOnlyList<string> args, IReadOnlyDictionary<string, string> env)
        {
            calls.Add((cmd, env));
            return cmd == "glxinfo" ? GlReport : VkReport;
        }

        var card = Inventory.ScanGraphics(new FixtureFiles())[0];
        var result = GraphicsDiagnostics.Scan([card], Runner)[0];
        Assert.Equal("4.6 (Core Profile) Mesa", result.OpenGl);
        Assert.Equal("4.60", result.Glsl);
        Assert.Equal("OpenGL ES 3.2", result.OpenGlEs);
        Assert.Equal("1.3.280", result.Vulkan);
        Assert.Equal("example · Driver 1.2", result.VulkanDriver);
        Assert.Equal("PHYSICAL_DEVICE_TYPE_DISCRETE_GPU", result.VulkanDeviceType);
        Assert.Equal("1.2", result.VulkanDriverVersion);
        Assert.Equal("pci-0000_01_00_0", calls.First(c => c.Command == "glxinfo").Env["DRI_PRIME"]);
    }

    [Fact]
    public void RejectsUnacceleratedOrAmbiguousDiagnosticsAndDeduplicatesUuidIcds()
    {
        Assert.Empty(GraphicsDiagnostics.ParseOpenGl(GlReport.Replace("Accelerated: yes", "Accelerated: no"), "1234", "abcd"));
        Assert.Empty(GraphicsDiagnostics.ParseOpenGl(GlReport.Replace("0xabcd", "0xffff"), "1234", "abcd"));

        var card = Inventory.ScanGraphics(new FixtureFiles())[0];
        var dupReport = VkReport + VkReport.Replace("GPU0:", "GPU1:");
        Assert.Empty(GraphicsDiagnostics.Scan([card], (_, _, _) => dupReport)[0].Vulkan);

        var uuidReport = VkReport + "deviceUUID = 00000000-2900-0000-0000-000000000000\n";
        Assert.Equal("1.3.280", GraphicsDiagnostics.Scan([card], (_, _, _) => uuidReport + uuidReport.Replace("GPU0:", "GPU1:"))[0].Vulkan);

        var multi = GraphicsDiagnostics.Scan([card, card with { Address = "0000:05:00.0" }], (_, _, _) => GlReport);
        Assert.All(multi, c => Assert.Empty(c.OpenGl));
    }

    [Fact]
    public void ReadsPcieLinksActiveClocksUtilizationAndPower()
    {
        var gpu = Inventory.ScanGraphics(new FixtureFiles())[0];
        Assert.Equal("PCIe 3.0 · 8.0 GT/s · x8", gpu.PcieCurrent);
        Assert.Equal("PCIe 4.0 · 16.0 GT/s · x16", gpu.PcieMaximum);
        Assert.Equal(27.0, gpu.Utilization);
        Assert.Equal(42.5, gpu.PowerWatts);
        Assert.Equal(1800UL, gpu.ClockMhz);
        Assert.Equal(1124UL, gpu.MemoryClockMhz);
        Assert.Equal(0UL, Inventory.ActiveGraphicsClock("0: 2700MHz\n"));

        Assert.Equal("x16", Inventory.PcieLink("unknown", "16"));
        Assert.Equal("PCIe 4.0 · 16.0 GT/s", Inventory.PcieLink("16.0 GT/s PCIe", "-1"));
        Assert.Empty(Inventory.PcieLink("", ""));
        Assert.Null(Inventory.GpuUtilization("101"));
        Assert.Equal(0.0, Inventory.GpuUtilization("0"));
        Assert.Null(Inventory.GpuPower(new FixtureFiles(), "/missing"));
    }
}
