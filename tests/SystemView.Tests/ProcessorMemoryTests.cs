using SystemView.Core.Discovery;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class ProcessorMemoryTests
{
    [Fact]
    public void ReportsFamilyModelSteppingAndClocksWithoutUnitConversion()
    {
        var cpu = Inventory.Scan(new FixtureFiles()).Processor;
        Assert.Equal("25", cpu.Family);
        Assert.Equal("33", cpu.ModelId);
        Assert.Equal("2", cpu.Stepping);
        Assert.Equal(3_400_000UL, cpu.Clocks.BaseKhz);
        Assert.Equal(2_200_000UL, cpu.Clocks.MinimumKhz);
        Assert.Equal(4_600_000UL, cpu.Clocks.MaximumKhz);
        Assert.Equal(2_800_000UL, cpu.Clocks.CurrentMinKhz);
        Assert.Equal(3_400_000UL, cpu.Clocks.CurrentMaxKhz);
        Assert.Equal([3_400_000UL, 2_800_000UL, 2_200_000UL], cpu.Clocks.StepsKhz);
        Assert.Equal("example-cpufreq", cpu.Clocks.Driver);
        Assert.Equal("ondemand", cpu.Clocks.Governor);
        Assert.True(cpu.Clocks.Boost);
    }

    [Fact]
    public void PrefersMeasuredCpuinfoFrequencyAndHandlesMissingCpufreq()
    {
        var files = new FixtureFiles();
        for (var i = 0; i < 4; i++)
        {
            var basePath = $"/sys/devices/system/cpu/cpu{i}/cpufreq";
            files.Files[$"{basePath}/cpuinfo_cur_freq"] = "4000000";
            files.Files.Remove($"{basePath}/base_frequency");
        }

        var clocks = Inventory.Scan(files).Processor.Clocks;
        Assert.Equal(4_000_000UL, clocks.CurrentMinKhz);
        Assert.Equal(4_000_000UL, clocks.CurrentMaxKhz);
        Assert.Equal(0UL, clocks.BaseKhz);

        foreach (var key in files.Files.Keys.Where(k => k.Contains("/cpufreq/")).ToList())
        {
            files.Files.Remove(key);
        }

        var missing = Inventory.Scan(files).Processor.Clocks;
        Assert.Equal(0UL, missing.MinimumKhz);
        Assert.Equal(0UL, missing.MaximumKhz);
        Assert.Equal(0UL, missing.CurrentMinKhz);
        Assert.Null(missing.Boost);
    }

    [Fact]
    public void DeduplicatesSharedCachesAcrossSmtByIdOrSharedCpuList()
    {
        var caches = Inventory.Scan(new FixtureFiles()).Processor.Caches;
        Assert.Equal(4, caches.Count);
        var l1Data = caches.First(c => c.Level == 1 && c.Kind == "Data");
        var l1Inst = caches.First(c => c.Level == 1 && c.Kind == "Instruction");
        var l2 = caches.First(c => c.Level == 2);
        var l3 = caches.First(c => c.Level == 3);

        Assert.Equal(2, l1Data.Instances);
        Assert.Equal(2, l1Inst.Instances);
        Assert.Equal(32UL * 1024, l1Data.Bytes);
        Assert.Equal(2, l2.Instances);
        Assert.Equal(512UL * 1024, l2.Bytes);
        Assert.Equal(1, l3.Instances);
        Assert.Equal(32UL * 1024 * 1024, l3.Bytes);
        Assert.Equal(64UL, l3.LineBytes);
        Assert.Equal(16, l3.Ways);

        var files = new FixtureFiles();
        foreach (var key in files.Files.Keys.Where(k => k.Contains("/cache/") && k.EndsWith("/id")).ToList())
        {
            files.Files.Remove(key);
        }

        var fallbackCaches = Inventory.Scan(files).Processor.Caches;
        Assert.Equal(1, fallbackCaches.First(c => c.Level == 3).Instances);
        Assert.Equal(2, fallbackCaches.First(c => c.Level == 2).Instances);
    }

    [Fact]
    public void IgnoresMalformedAndOverflowingCacheCapacities()
    {
        var files = new FixtureFiles();
        foreach (var size in new[] { "invalid", $"{ulong.MaxValue}G" })
        {
            for (var i = 0; i < 4; i++)
            {
                files.Files[$"/sys/devices/system/cpu/cpu{i}/cache/index3/size"] = size;
            }

            Assert.DoesNotContain(Inventory.Scan(files).Processor.Caches, c => c.Level == 3);
        }
    }

    [Fact]
    public void SummarizesCommonMemoryModelAndInstalledBytesAccurately()
    {
        var memory = Inventory.ScanMemory(new FixtureFiles());
        Assert.Equal(32UL * 1024 * 1024 * 1024, memory.Installed);
        Assert.Equal(32_768_000_000UL, memory.Total);
        Assert.Equal(2, memory.Modules.Count);
        Assert.Equal("TEST-16G-DDR4", memory.Modules[0].PartNumber);
        Assert.Equal("DDR4", memory.Modules[0].Kind);
        Assert.Equal(3200UL, memory.Modules[0].SpeedMts);
        Assert.Equal("DIMM 0", memory.Modules[0].Slot);

        var modules = memory.Modules.Select(m => m with { Manufacturer = "Corsair", Series = "Vengeance LPX", PartNumber = "CMK32GX4M2E3200C16" }).ToList();
        var uniform = memory with { Modules = modules };
        Assert.Equal("Corsair Vengeance LPX · CMK32GX4M2E3200C16", Inventory.CommonMemoryModel(uniform));
        Assert.Empty(Inventory.CommonMemoryModel(uniform with { Installed = 0 }));
        Assert.Empty(Inventory.CommonMemoryModel(uniform with { Modules = [modules[0]] }));

        modules[1] = modules[1] with { PartNumber = "OTHER-MODEL" };
        Assert.Empty(Inventory.CommonMemoryModel(uniform with { Modules = modules }));
        modules[1] = modules[0] with { Manufacturer = "Other" };
        Assert.Empty(Inventory.CommonMemoryModel(uniform with { Modules = modules }));
    }

    [Fact]
    public void RejectsMissingPartialOrOverflowingInstalledMemoryTotals()
    {
        var files = new FixtureFiles();
        files.Files.Remove("/run/udev/data/+dmi:id");
        var noUdev = Inventory.Scan(files).Memory;
        Assert.Equal(0UL, noUdev.Installed);
        Assert.Empty(noUdev.Modules);
        Assert.Equal(32_768_000_000UL, noUdev.Total);

        files.Files["/run/udev/data/+dmi:id"] = "E:MEMORY_ARRAY_NUM_DEVICES=2\nE:MEMORY_DEVICE_0_SIZE=34359738368\n";
        var partial = Inventory.Scan(files).Memory;
        Assert.Equal(0UL, partial.Installed);
        Assert.Single(partial.Modules);

        string[] invalidCases =
        [
            $"E:MEMORY_ARRAY_NUM_DEVICES=2\nE:MEMORY_DEVICE_0_SIZE={ulong.MaxValue}\nE:MEMORY_DEVICE_1_SIZE=1\n",
            "E:MEMORY_ARRAY_NUM_DEVICES=99999999\n",
            "E:MEMORY_ARRAY_NUM_DEVICES=-1\n",
            "E:MEMORY_ARRAY_NUM_DEVICES=1\nE:MEMORY_DEVICE_0_SIZE=1024\n",
            "E:MEMORY_ARRAY_NUM_DEVICES=1\nE:MEMORY_DEVICE_0_SIZE=-1\n",
        ];
        foreach (var props in invalidCases)
        {
            files.Files["/run/udev/data/+dmi:id"] = props;
            Assert.Equal(0UL, Inventory.Scan(files).Memory.Installed);
        }
    }
}
