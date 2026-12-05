using System.Text;
using SystemView.Core.Discovery;

namespace SystemView.Tests.Support;

public class FixtureFiles : LinuxFiles
{
    public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, byte[]> BinaryFiles { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> Directories { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Links { get; } = new(StringComparer.Ordinal);

    public FixtureFiles(bool sandboxed = false) : base("/", sandboxed)
    {
        Files["/etc/os-release"] = "NAME=Linux\nPRETTY_NAME=\"Example Linux 1.0\"\n";
        Files["/proc/sys/kernel/hostname"] = "workstation";
        Files["/proc/sys/kernel/osrelease"] = "6.18.0-example";
        Files["/proc/cpuinfo"] = string.Join(
            "\n",
            Enumerable.Range(0, 4).Select(i =>
                $"processor : {i}\nmodel name : Example CPU 9000\nvendor_id : ExampleVendor\ncpu family : 25\nmodel : 33\nstepping : 2\nflags : fpu mmx sse sse2 avx2\n"));
        Files["/proc/meminfo"] = "MemTotal: 32000000 kB\nMemAvailable: 16000000 kB\nSwapTotal: 8000000 kB\n";
        Files["/proc/uptime"] = "189234.54 356780.12\n";
        Directories["/sys/class/power_supply"] = ["AC", "BAT0"];
        Files["/sys/class/power_supply/AC/type"] = "Mains";
        Files["/sys/class/power_supply/AC/online"] = "1";
        Files["/sys/class/power_supply/BAT0/type"] = "Battery";
        Files["/sys/class/power_supply/BAT0/status"] = "Charging";
        Files["/sys/class/power_supply/BAT0/capacity"] = "80";
        Files["/sys/class/power_supply/BAT0/energy_now"] = "40000000";
        Files["/sys/class/power_supply/BAT0/energy_full"] = "45000000";
        Files["/sys/class/power_supply/BAT0/energy_full_design"] = "50000000";
        Files["/sys/class/power_supply/BAT0/power_now"] = "10000000";
        Files["/sys/class/power_supply/BAT0/cycle_count"] = "123";
        Files["/sys/class/power_supply/BAT0/model_name"] = "Example Battery";

        var dmiBuilder = new StringBuilder();
        dmiBuilder.Append("E:MEMORY_ARRAY_NUM_DEVICES=4\nE:MEMORY_ARRAY_MAX_CAPACITY=137438953472\n");
        for (var i = 0; i < 2; i++)
        {
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_SIZE=17179869184\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_LOCATOR=DIMM {i}\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_MANUFACTURER=Example Memory\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_PART_NUMBER=TEST-16G-DDR4\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_TYPE=DDR4\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_CONFIGURED_SPEED_MTS=3200\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_CONFIGURED_VOLTAGE=1.35\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_MINIMUM_VOLTAGE=1.2\n");
            dmiBuilder.Append($"E:MEMORY_DEVICE_{i}_MAXIMUM_VOLTAGE=1.35\n");
        }

        dmiBuilder.Append("E:MEMORY_DEVICE_2_PRESENT=0\nE:MEMORY_DEVICE_3_PRESENT=0\n");
        Files["/run/udev/data/+dmi:id"] = dmiBuilder.ToString();

        Directories["/sys/devices/system/cpu"] = ["cpu0", "cpu1", "cpu2", "cpu3", "cpufreq"];
        (int Level, string Kind, string Size)[] cacheSpecs =
        [
            (1, "Data", "32K"),
            (1, "Instruction", "32K"),
            (2, "Unified", "512K"),
            (3, "Unified", "32768K"),
        ];
        for (var i = 0; i < 4; i++)
        {
            var topo = $"/sys/devices/system/cpu/cpu{i}/topology";
            Files[$"{topo}/physical_package_id"] = "0";
            Files[$"{topo}/core_id"] = (i / 2).ToString();

            var freq = $"/sys/devices/system/cpu/cpu{i}/cpufreq";
            Files[$"{freq}/cpuinfo_min_freq"] = "2200000";
            Files[$"{freq}/cpuinfo_max_freq"] = "4600000";
            Files[$"{freq}/base_frequency"] = "3400000";
            Files[$"{freq}/scaling_cur_freq"] = i % 2 == 0 ? "2800000" : "3400000";
            Files[$"{freq}/scaling_available_frequencies"] = "3400000 2800000 2200000";
            Files[$"{freq}/scaling_driver"] = "example-cpufreq";
            Files[$"{freq}/scaling_governor"] = "ondemand";

            var cacheRoot = $"/sys/devices/system/cpu/cpu{i}/cache";
            Directories[cacheRoot] = ["index0", "index1", "index2", "index3", "uevent"];
            for (var c = 0; c < cacheSpecs.Length; c++)
            {
                var (level, kind, size) = cacheSpecs[c];
                var cache = $"{cacheRoot}/index{c}";
                Files[$"{cache}/level"] = level.ToString();
                Files[$"{cache}/type"] = kind;
                Files[$"{cache}/size"] = size;
                Files[$"{cache}/id"] = level == 3 ? "0" : (i / 2).ToString();
                Files[$"{cache}/shared_cpu_list"] = level == 3 ? "0-3" : (i < 2 ? "0-1" : "2-3");
                Files[$"{cache}/coherency_line_size"] = "64";
                Files[$"{cache}/ways_of_associativity"] = level == 3 ? "16" : "8";
            }
        }

        Files["/sys/devices/system/cpu/cpufreq/boost"] = "1";
        Files["/sys/class/dmi/id/board_vendor"] = "Example Boards";
        Files["/sys/class/dmi/id/board_name"] = "Board X570";
        Files["/sys/class/dmi/id/bios_version"] = "1.20";
        Directories["/sys/firmware"] = ["efi"];
        Directories["/sys/firmware/efi"] = ["efivars"];
        BinaryFiles["/sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c"] = [7, 0, 0, 0, 1];
        Directories["/sys/class/tpm"] = ["tpm0"];
        Files["/sys/class/tpm/tpm0/tpm_version_major"] = "2";
        Directories["/sys/bus/pci/devices"] = ["0000:01:00.0", "0000:02:00.0", "0000:03:00.0"];

        const string gpu = "/sys/bus/pci/devices/0000:01:00.0";
        Files[$"{gpu}/current_link_speed"] = "8.0 GT/s PCIe";
        Files[$"{gpu}/current_link_width"] = "8";
        Files[$"{gpu}/max_link_speed"] = "16.0 GT/s PCIe";
        Files[$"{gpu}/max_link_width"] = "16";
        Files[$"{gpu}/gpu_busy_percent"] = "27";
        Files[$"{gpu}/pp_dpm_sclk"] = "1: 1800Mhz *";
        Files[$"{gpu}/pp_dpm_mclk"] = "1: 1124Mhz *";
        Directories[$"{gpu}/hwmon"] = ["hwmon0"];
        Files[$"{gpu}/hwmon/hwmon0/power1_average"] = "42500000";

        (string Addr, string Class, string Vendor, string Device)[] pciDevices =
        [
            ("0000:01:00.0", "0x030000", "0x1234", "0xabcd"),
            ("0000:02:00.0", "0x030200", "0x5678", "0x0001"),
            ("0000:03:00.0", "0x020000", "0x1234", "0x2222"),
        ];
        foreach (var (addr, cls, ven, dev) in pciDevices)
        {
            var b = $"/sys/bus/pci/devices/{addr}";
            Files[$"{b}/class"] = cls;
            Files[$"{b}/vendor"] = ven;
            Files[$"{b}/device"] = dev;
        }

        Links["/sys/bus/pci/devices/0000:01:00.0/driver"] = "examplegpu";
        Files["/sys/bus/pci/devices/0000:01:00.0/mem_info_vram_total"] = "8000000000";
        Files["/usr/share/hwdata/pci.ids"] = "# PCI database\n1234  Example Graphics\n\tabcd  Exact GPU 5000\n\t\t1234 0000  Subsystem\n5678  Second Vendor\n\t0001  Integrated GPU\n";

        Directories["/sys/block"] = ["nvme0n1", "sda", "dm-0", "loop0", "zram0", "md0", "sr0"];
        Directories["/sys/block/nvme0n1/device"] = [];
        Files["/sys/block/nvme0n1/device/model"] = "Example NVMe 1TB";
        Files["/sys/block/nvme0n1/size"] = "1953125000";
        Files["/sys/block/nvme0n1/queue/logical_block_size"] = "4096";
        Directories["/sys/block/sda/device"] = [];
        Files["/sys/block/sda/device/model"] = "Example HDD 2TB";
        Files["/sys/block/sda/size"] = "3906250000";
        Files["/sys/block/sda/queue/rotational"] = "1";
        foreach (var device in new[] { "dm-0", "loop0", "zram0", "md0", "sr0" })
        {
            Directories[$"/sys/block/{device}/device"] = [];
            Files[$"/sys/block/{device}/size"] = "1953125000";
        }

        Directories["/sys/class/drm"] = ["card0", "card0-DP-1", "card0-HDMI-A-1"];
        Files["/sys/class/drm/card0-DP-1/status"] = "connected";
        Files["/sys/class/drm/card0-DP-1/enabled"] = "enabled";
        Files["/sys/class/drm/card0-DP-1/modes"] = "1920x1080\n1280x720\n1920x1080";
        BinaryFiles["/sys/class/drm/card0-DP-1/edid"] = Edid();
        Files["/sys/class/drm/card0-HDMI-A-1/status"] = "disconnected";
        Files["/proc/asound/cards"] = " 0 [USBTest        ]: USB-Audio - Example USB Audio\n                      Example Audio at USB\n";
        Directories["/sys/class/hwmon"] = ["hwmon0"];
        Directories["/sys/class/hwmon/hwmon0"] = ["temp1_input", "temp1_label", "fan1_input"];
        Files["/sys/class/hwmon/hwmon0/name"] = "example_chip";
        Files["/sys/class/hwmon/hwmon0/temp1_label"] = "CPU Package";
        Files["/sys/class/hwmon/hwmon0/temp1_input"] = "42500";
        Files["/sys/class/hwmon/hwmon0/fan1_input"] = "1200";
        Directories["/sys/class/video4linux"] = ["video0", "video1"];
        Files["/sys/class/video4linux/video0/name"] = "Example Camera";
        Files["/sys/class/video4linux/video0/dev"] = "81:0";
        Files["/run/udev/data/c81:0"] = "E:ID_V4L_CAPABILITIES=:capture:\n";
        Files["/sys/class/video4linux/video1/name"] = "Example metadata";
        Files["/sys/class/video4linux/video1/dev"] = "81:1";
        Files["/run/udev/data/c81:1"] = "E:ID_V4L_CAPABILITIES=:metadata:\n";
        Directories["/proc/asound/card0"] = ["codec#0"];
        Files["/proc/asound/card0/codec#0"] = "Codec: Example Codec\nAddress: 0";
        Files["/proc/bus/input/devices"] = "I: Bus=0003 Vendor=1234 Product=5678 Version=0001\nN: Name=\"Example Keyboard\"\nH: Handlers=kbd event3\n\nI: Bus=0003 Vendor=4321 Product=8765 Version=0001\nN: Name=\"Example Mouse\"\nH: Handlers=mouse0 event4\n\nI: Bus=0019 Vendor=0000 Product=0001 Version=0000\nN: Name=\"Power Button\"\nH: Handlers=kbd event0\n";
        Files["/sys/class/input/event3/dev"] = "13:67";
        Files["/run/udev/data/c13:67"] = "E:ID_INPUT_KEYBOARD=1\n";
    }

    public static byte[] Edid()
    {
        var data = new byte[128];
        byte[] header = [0, 255, 255, 255, 255, 255, 255, 0];
        Array.Copy(header, 0, data, 0, 8);
        data[8] = 0x10;
        data[9] = 0xac;
        data[10] = 0x34;
        data[11] = 0x12;
        data[21] = 60;
        data[22] = 34;
        byte[] timing = [0x02, 0x3a, 0x80, 0x18, 0x71, 0x38, 0x2d, 0x40];
        Array.Copy(timing, 0, data, 54, 8);
        data[75] = 0xfc;
        var modelBytes = Encoding.ASCII.GetBytes("ExamplePanel\n");
        Array.Copy(modelBytes, 0, data, 77, modelBytes.Length);
        var sum = 0;
        for (var i = 0; i < 127; i++)
        {
            sum += data[i];
        }

        data[127] = (byte)((256 - (sum % 256)) % 256);
        return data;
    }

    public override string Read(string path) =>
        Files.TryGetValue(path, out var value) ? value.Trim() : string.Empty;

    public override byte[] ReadBytes(string path)
    {
        if (BinaryFiles.TryGetValue(path, out var bytes))
        {
            return (byte[])bytes.Clone();
        }

        return Files.TryGetValue(path, out var text) ? Encoding.UTF8.GetBytes(text) : [];
    }

    public override IReadOnlyList<string> Children(string path) =>
        Directories.TryGetValue(path, out var list) ? list : [];

    public override bool Exists(string path) =>
        Files.ContainsKey(path) || BinaryFiles.ContainsKey(path) || Directories.ContainsKey(path);

    public override string HostRead(string path) => Read(path);

    public override bool HostExists(string path) => Exists(path);

    public override string LinkName(string path) =>
        Links.TryGetValue(path, out var link) ? link : string.Empty;
}
