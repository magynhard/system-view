using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static partial class Inventory
{
    private const int UtsFieldLen = 65;

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct UtsName
    {
        public fixed byte Sysname[UtsFieldLen];
        public fixed byte Nodename[UtsFieldLen];
        public fixed byte Release[UtsFieldLen];
        public fixed byte Version[UtsFieldLen];
        public fixed byte Machine[UtsFieldLen];
        public fixed byte Domainname[UtsFieldLen];
    }

    [LibraryImport("libc", EntryPoint = "uname")]
    private static unsafe partial int NativeUname(UtsName* name);

    public static string Architecture => RuntimeInformation.ProcessArchitecture switch
    {
        System.Runtime.InteropServices.Architecture.X64 => "x86_64",
        System.Runtime.InteropServices.Architecture.Arm64 => "aarch64",
        System.Runtime.InteropServices.Architecture.X86 => "i386",
        System.Runtime.InteropServices.Architecture.Arm => "arm",
        _ => string.Empty,
    };

    private static readonly Dictionary<string, string> DriveBrands = new(StringComparer.Ordinal)
    {
        ["KINGSTON"] = "Kingston",
        ["SAMSUNG"] = "Samsung",
        ["SANDISK"] = "SanDisk",
        ["CRUCIAL"] = "Crucial",
        ["MICRON"] = "Micron",
        ["SEAGATE"] = "Seagate",
        ["TOSHIBA"] = "Toshiba",
        ["KIOXIA"] = "Kioxia",
        ["INTEL"] = "Intel",
        ["WDC"] = "Western Digital",
        ["WD"] = "Western Digital",
        ["SKHYNIX"] = "SK hynix",
    };

    private static readonly HashSet<string> GenericDriveVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        "",
        "ATA",
        "SATA",
        "NVME",
        "SCSI",
        "USB",
        "UNKNOWN",
        "GENERIC",
    };

    private static readonly HashSet<string> UnknownPartNumbers = new(StringComparer.Ordinal)
    {
        "Unknown",
        "Not Specified",
        "<BAD INDEX>",
    };

    private static readonly HashSet<uint> ValidPcieLanes = [1, 2, 4, 8, 12, 16, 32];

    public static Snapshot Scan(
        LinuxFiles? files = null,
        string desktop = "",
        Connectivity? connectivity = null,
        RuntimeInfo? runtime = null)
    {
        files ??= new LinuxFiles();
        var os = ParseFields(files.Read("/etc/os-release"), '=');
        const string board = "/sys/class/dmi/id";
        var productParts = new[] { files.Read($"{board}/sys_vendor"), files.Read($"{board}/product_name") }
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct(StringComparer.Ordinal);

        return new Snapshot(
            Hostname: files.Read("/proc/sys/kernel/hostname"),
            Os: os.GetValueOrDefault("PRETTY_NAME") ?? os.GetValueOrDefault("NAME") ?? string.Empty,
            Kernel: files.Read("/proc/sys/kernel/osrelease"),
            Product: string.Join(" ", productParts),
            Processor: ScanProcessor(files),
            Mainboard: ScanMainboard(files),
            Graphics: ScanGraphics(files),
            Drives: ScanDrives(files),
            Memory: ScanMemory(files),
            Monitors: Peripherals.ScanMonitors(files),
            Audio: Peripherals.ScanAudioDevices(files),
            Inputs: Peripherals.ScanInputDevices(files),
            Desktop: desktop,
            Connectivity: connectivity ?? NetworkDiscovery.Scan(files),
            Uptime: UptimeSeconds(files.Read("/proc/uptime")),
            PowerSupply: ScanPowerSupply(files),
            Runtime: runtime ?? ScanRuntimeInfo(files),
            Sensors: Peripherals.ScanSensors(files),
            VideoDevices: Peripherals.ScanVideoDevices(files));
    }

    public static Snapshot LiveSnapshot(LinuxFiles files, Snapshot data)
    {
        var cpus = files.Children("/sys/devices/system/cpu")
            .Where(name => CpuNameRegex().IsMatch(name))
            .ToList();
        var clocks = ScanCpuClocks(files, cpus);
        var processor = data.Processor with { Clocks = clocks };
        var graphics = data.Graphics.Select(gpu =>
        {
            var basePath = $"/sys/bus/pci/devices/{gpu.Address}";
            return gpu with
            {
                ClockMhz = ActiveGraphicsClock(files.Read($"{basePath}/pp_dpm_sclk")),
                MemoryClockMhz = ActiveGraphicsClock(files.Read($"{basePath}/pp_dpm_mclk")),
                PcieCurrent = PcieLink(files.Read($"{basePath}/current_link_speed"), files.Read($"{basePath}/current_link_width")),
                Utilization = GpuUtilization(files.Read($"{basePath}/gpu_busy_percent")),
                PowerWatts = GpuPower(files, basePath),
            };
        }).ToList();

        var meminfo = ParseFields(files.Read("/proc/meminfo"), ':');
        return data with
        {
            Processor = processor,
            Graphics = graphics,
            Memory = data.Memory with { Available = Kilobytes(meminfo.GetValueOrDefault("MemAvailable")) },
            Uptime = UptimeSeconds(files.Read("/proc/uptime")),
            PowerSupply = ScanPowerSupply(files),
            Sensors = Peripherals.ScanSensors(files),
        };
    }

    public static RuntimeInfo ScanRuntimeInfo(
        LinuxFiles files,
        string? session = null,
        bool? appImage = null)
    {
        var rawSession = session ?? Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? string.Empty;
        var normalizedSession = rawSession.ToLowerInvariant() switch
        {
            "wayland" => "Wayland",
            "x11" => "X11",
            "tty" => "TTY",
            "mir" => "Mir",
            _ => string.Empty,
        };

        var machineArch = GetUnameMachine();
        var containerRaw = files.HostRead("/run/systemd/container").ToLowerInvariant();
        if (string.IsNullOrEmpty(containerRaw) && files.HostExists("/.dockerenv"))
        {
            containerRaw = "docker";
        }

        if (string.IsNullOrEmpty(containerRaw) && files.HostExists("/run/.containerenv"))
        {
            containerRaw = "podman";
        }

        var container = containerRaw switch
        {
            "docker" => "Docker",
            "podman" => "Podman",
            "lxc" or "lxc-libvirt" => "LXC",
            "systemd-nspawn" => "systemd-nspawn",
            "containerd" => "containerd",
            _ => string.Empty,
        };

        var hypervisor = files.HostRead("/sys/hypervisor/type").ToLowerInvariant();
        var cpuinfo = files.HostRead("/proc/cpuinfo");
        var virtualized = !string.IsNullOrEmpty(hypervisor) ||
            cpuinfo.Split('\n').Any(line =>
                FlagsLineRegex().IsMatch(line) &&
                line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("hypervisor"));

        var virtualization = string.Empty;
        if (virtualized)
        {
            var identity = string.Join(
                " ",
                hypervisor,
                files.HostRead("/sys/class/dmi/id/sys_vendor"),
                files.HostRead("/sys/class/dmi/id/product_name")).ToLowerInvariant();

            if (identity.Contains("kvm") || identity.Contains("qemu"))
            {
                virtualization = "KVM/QEMU";
            }
            else if (identity.Contains("vmware"))
            {
                virtualization = "VMware";
            }
            else if (identity.Contains("virtualbox") || identity.Contains("innotek"))
            {
                virtualization = "VirtualBox";
            }
            else if (identity.Contains("xen"))
            {
                virtualization = "Xen";
            }
            else if (identity.Contains("microsoft corporation") || identity.Contains("hyper-v"))
            {
                virtualization = "Hyper-V";
            }
            else
            {
                virtualization = "virtual-machine";
            }
        }

        var isAppImage = appImage ?? !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPIMAGE"));
        var appFormat = files.Sandboxed ? "Flatpak" : (isAppImage ? "AppImage" : string.Empty);

        return new RuntimeInfo(normalizedSession, machineArch, virtualization, container, appFormat);
    }

    private static unsafe string GetUnameMachine()
    {
        UtsName uts;
        if (NativeUname(&uts) != 0)
        {
            return string.Empty;
        }

        return Marshal.PtrToStringUTF8((nint)uts.Machine) ?? string.Empty;
    }

    public static PowerSupply ScanPowerSupply(LinuxFiles files)
    {
        var batteries = new List<Battery>();
        var adapters = new List<PowerAdapter>();
        const string root = "/sys/class/power_supply";

        foreach (var name in files.Children(root))
        {
            var path = $"{root}/{name}";
            if (files.Read($"{path}/scope") == "Device")
            {
                continue;
            }

            switch (files.Read($"{path}/type"))
            {
                case "Battery":
                    {
                        if (files.Read($"{path}/present") == "0")
                        {
                            continue;
                        }

                        var status = files.Read($"{path}/status");
                        var energyFull = PositiveNumber(files.Read($"{path}/energy_full"));
                        var energyDesign = PositiveNumber(files.Read($"{path}/energy_full_design"));
                        var chargeFull = PositiveNumber(files.Read($"{path}/charge_full"));
                        var chargeDesign = PositiveNumber(files.Read($"{path}/charge_full_design"));
                        var hasEnergy = energyFull.HasValue || energyDesign.HasValue;
                        var full = hasEnergy ? energyFull : chargeFull;
                        var design = hasEnergy ? energyDesign : chargeDesign;
                        var unit = hasEnergy ? "Wh" : ((chargeFull.HasValue || chargeDesign.HasValue) ? "Ah" : string.Empty);

                        var percent = NonNegativeNumber(files.Read($"{path}/capacity"));
                        if (percent is > 100.0)
                        {
                            percent = null;
                        }

                        var power = NonNegativeNumber(files.Read($"{path}/power_now"));
                        ulong? remaining = null;
                        var currentEnergy = NonNegativeNumber(files.Read($"{path}/energy_now"));
                        if (power is > 0 && currentEnergy.HasValue)
                        {
                            double? amount = status == "Discharging"
                                ? currentEnergy.Value
                                : (status == "Charging" && energyFull.HasValue ? Math.Max(energyFull.Value - currentEnergy.Value, 0.0) : null);
                            if (amount.HasValue)
                            {
                                var seconds = amount.Value / power.Value * 3600.0;
                                if (double.IsFinite(seconds) && seconds is >= 0 and < 31_536_000)
                                {
                                    remaining = (ulong)seconds;
                                }
                            }
                        }
                        else if (PositiveNumber(files.Read($"{path}/current_now")) is { } current)
                        {
                            var charge = NonNegativeNumber(files.Read($"{path}/charge_now"));
                            double? amount = charge.HasValue
                                ? (status == "Discharging"
                                    ? charge.Value
                                    : (status == "Charging" && chargeFull.HasValue ? Math.Max(chargeFull.Value - charge.Value, 0.0) : null))
                                : null;
                            if (amount.HasValue)
                            {
                                var seconds = amount.Value / current * 3600.0;
                                if (double.IsFinite(seconds) && seconds is >= 0 and < 31_536_000)
                                {
                                    remaining = (ulong)seconds;
                                }
                            }
                        }

                        ulong? cycles = ulong.TryParse(files.Read($"{path}/cycle_count"), NumberStyles.None, CultureInfo.InvariantCulture, out var parsedCycles)
                            ? parsedCycles
                            : null;

                        batteries.Add(new Battery(
                            Name: name,
                            Vendor: files.Read($"{path}/manufacturer"),
                            Model: files.Read($"{path}/model_name"),
                            Status: status,
                            Percent: percent,
                            Full: full.HasValue ? full.Value / 1_000_000.0 : null,
                            Design: design.HasValue ? design.Value / 1_000_000.0 : null,
                            Unit: unit,
                            Cycles: cycles,
                            Power: power.HasValue ? power.Value / 1_000_000.0 : null,
                            RemainingSeconds: remaining));
                        break;
                    }
                case "Mains":
                case "USB":
                case "USB_C":
                case "USB_PD":
                case "USB_PD_DRP":
                case "BrickID":
                    {
                        bool? online = files.Read($"{path}/online") switch
                        {
                            "1" => true,
                            "0" => false,
                            _ => null,
                        };
                        adapters.Add(new PowerAdapter(name, online));
                        break;
                    }
            }
        }

        return new PowerSupply(batteries, adapters);
    }

    public static Mainboard ScanMainboard(LinuxFiles files)
    {
        const string board = "/sys/class/dmi/id";
        var efi = files.Exists("/sys/firmware/efi");
        var bootMode = efi ? "uefi" : (files.Exists("/sys/firmware") ? "legacy" : string.Empty);
        bool? secureBoot = null;
        if (efi)
        {
            var data = files.ReadBytes("/sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c");
            if (data.Length == 5 && data[4] <= 1)
            {
                secureBoot = data[4] == 1;
            }
        }

        const string tpmRoot = "/sys/class/tpm";
        var devices = files.Children(tpmRoot).Where(name => TpmNameRegex().IsMatch(name)).ToList();
        bool? present = devices.Count == 0
            ? (files.Exists(tpmRoot) ? false : null)
            : true;
        var versions = new List<string>();
        foreach (var device in devices)
        {
            var major = files.Read($"{tpmRoot}/{device}/tpm_version_major");
            string? version = major switch
            {
                "2" => "2.0",
                "1" => ParseFields(files.Read($"{tpmRoot}/{device}/device/caps"), ':').GetValueOrDefault("TCG version") is { Length: > 0 } tcg
                    ? tcg
                    : "1.x",
                _ => null,
            };
            if (version is not null && !versions.Contains(version))
            {
                versions.Add(version);
            }
        }

        return new Mainboard(
            Vendor: files.Read($"{board}/board_vendor"),
            Name: files.Read($"{board}/board_name"),
            Version: files.Read($"{board}/board_version"),
            BiosVendor: files.Read($"{board}/bios_vendor"),
            BiosVersion: files.Read($"{board}/bios_version"),
            BiosDate: files.Read($"{board}/bios_date"),
            BootMode: bootMode,
            SecureBoot: secureBoot,
            TpmPresent: present,
            TpmVersions: versions);
    }

    public static Dictionary<string, string> ParseFields(string text, char separator)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#'))
            {
                continue;
            }

            var index = line.IndexOf(separator);
            if (index < 0)
            {
                continue;
            }

            var key = line[..index].Trim();
            var value = line[(index + 1)..].Trim().Trim('"').Trim('\'');
            result[key] = value;
        }

        return result;
    }

    public static double UptimeSeconds(string text)
    {
        var first = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (first is null || !double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return 0.0;
        }

        return double.IsFinite(value) && value > 0 ? value : 0.0;
    }

    public static Processor ScanProcessor(LinuxFiles files)
    {
        var records = BlankLineSplitRegex()
            .Split(files.Read("/proc/cpuinfo"))
            .Select(block => ParseFields(block, ':'))
            .Where(dict => dict.Count > 0)
            .ToList();

        var first = records.FirstOrDefault() ?? new Dictionary<string, string>();
        var cpus = files.Children("/sys/devices/system/cpu")
            .Where(name => CpuNameRegex().IsMatch(name))
            .ToList();

        var cores = new HashSet<string>(StringComparer.Ordinal);
        var sockets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cpu in cpus)
        {
            var topology = $"/sys/devices/system/cpu/{cpu}/topology";
            var socket = files.Read($"{topology}/physical_package_id");
            var core = files.Read($"{topology}/core_id");
            if (!string.IsNullOrEmpty(socket) && socket != "-1")
            {
                sockets.Add(socket);
            }

            if (!string.IsNullOrEmpty(core) && core != "-1")
            {
                cores.Add($"{socket}:{core}");
            }
        }

        var name = first.GetValueOrDefault("model name")
            ?? first.GetValueOrDefault("Hardware")
            ?? first.GetValueOrDefault("Processor")
            ?? string.Empty;
        if (string.IsNullOrEmpty(name))
        {
            name = files.Read("/sys/firmware/devicetree/base/model").Replace("\0", string.Empty, StringComparison.Ordinal);
        }

        var flagSets = records
            .Select(r => (r.GetValueOrDefault("flags") ?? r.GetValueOrDefault("Features") ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToList();

        List<string> flags;
        if (flagSets.Count == 0)
        {
            flags = [];
        }
        else
        {
            var common = new HashSet<string>(flagSets[0], StringComparer.Ordinal);
            for (var i = 1; i < flagSets.Count; i++)
            {
                common.IntersectWith(flagSets[i]);
            }

            flags = common.OrderBy(f => f, StringComparer.Ordinal).ToList();
        }

        return new Processor(
            Name: name,
            Vendor: first.GetValueOrDefault("vendor_id") ?? first.GetValueOrDefault("CPU implementer") ?? string.Empty,
            Architecture: Architecture,
            Cores: cores.Count,
            Threads: records.Count(r => r.ContainsKey("processor")),
            Sockets: sockets.Count,
            Family: first.GetValueOrDefault("cpu family") ?? string.Empty,
            ModelId: first.GetValueOrDefault("model") ?? string.Empty,
            Stepping: first.GetValueOrDefault("stepping") ?? string.Empty,
            Clocks: ScanCpuClocks(files, cpus),
            Caches: ScanCpuCaches(files, cpus),
            Flags: flags);
    }

    public static CpuClocks ScanCpuClocks(LinuxFiles files, IReadOnlyList<string> cpus)
    {
        var minima = new List<ulong>();
        var maxima = new List<ulong>();
        var bases = new List<ulong>();
        var current = new List<ulong>();
        var steps = new List<ulong>();
        var drivers = new HashSet<string>(StringComparer.Ordinal);
        var governors = new HashSet<string>(StringComparer.Ordinal);

        foreach (var cpu in cpus)
        {
            var basePath = $"/sys/devices/system/cpu/{cpu}/cpufreq";
            minima.Add(ParseUInt64(files.Read($"{basePath}/cpuinfo_min_freq")));
            maxima.Add(ParseUInt64(files.Read($"{basePath}/cpuinfo_max_freq")));
            bases.Add(ParseUInt64(files.Read($"{basePath}/base_frequency")));
            var freq = ParseUInt64(files.Read($"{basePath}/cpuinfo_cur_freq"));
            if (freq == 0)
            {
                freq = ParseUInt64(files.Read($"{basePath}/scaling_cur_freq"));
            }

            current.Add(freq);
            foreach (var token in files.Read($"{basePath}/scaling_available_frequencies").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (ulong.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var step) && step > 0)
                {
                    steps.Add(step);
                }
            }

            var driver = files.Read($"{basePath}/scaling_driver");
            var governor = files.Read($"{basePath}/scaling_governor");
            if (!string.IsNullOrEmpty(driver))
            {
                drivers.Add(driver);
            }

            if (!string.IsNullOrEmpty(governor))
            {
                governors.Add(governor);
            }
        }

        var boostRaw = files.Read("/sys/devices/system/cpu/cpufreq/boost");
        if (string.IsNullOrEmpty(boostRaw) && cpus.Count > 0)
        {
            boostRaw = files.Read($"/sys/devices/system/cpu/{cpus[0]}/cpufreq/boost");
        }

        bool? boost = boostRaw switch
        {
            "1" => true,
            "0" => false,
            _ => null,
        };

        var nonZeroMin = minima.Where(v => v > 0).ToList();
        var nonZeroBase = bases.Where(v => v > 0).ToList();
        var nonZeroCurrent = current.Where(v => v > 0).ToList();

        return new CpuClocks(
            MinimumKhz: nonZeroMin.Count > 0 ? nonZeroMin.Min() : 0,
            MaximumKhz: maxima.Count > 0 ? maxima.Max() : 0,
            BaseKhz: nonZeroBase.Count > 0 ? nonZeroBase.Min() : 0,
            CurrentMinKhz: nonZeroCurrent.Count > 0 ? nonZeroCurrent.Min() : 0,
            CurrentMaxKhz: current.Count > 0 ? current.Max() : 0,
            StepsKhz: steps.Where(v => v > 0).Distinct().OrderByDescending(v => v).ToList(),
            Driver: string.Join(", ", drivers.OrderBy(d => d, StringComparer.Ordinal)),
            Governor: string.Join(", ", governors.OrderBy(g => g, StringComparer.Ordinal)),
            Boost: boost);
    }

    public static IReadOnlyList<CpuCache> ScanCpuCaches(LinuxFiles files, IReadOnlyList<string> cpus)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var groups = new Dictionary<(int Level, string Kind, ulong Bytes, ulong Line, int Ways), int>();

        foreach (var cpu in cpus)
        {
            var basePath = $"/sys/devices/system/cpu/{cpu}/cache";
            foreach (var index in files.Children(basePath))
            {
                if (!CacheIndexRegex().IsMatch(index))
                {
                    continue;
                }

                var cachePath = $"{basePath}/{index}";
                if (!int.TryParse(files.Read($"{cachePath}/level"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) || level <= 0)
                {
                    continue;
                }

                var kind = files.Read($"{cachePath}/type");
                var bytes = CacheBytes(files.Read($"{cachePath}/size"));
                if (string.IsNullOrEmpty(kind) || bytes == 0)
                {
                    continue;
                }

                var id = files.Read($"{cachePath}/id");
                var shared = files.Read($"{cachePath}/shared_cpu_list");
                if (string.IsNullOrEmpty(id) && string.IsNullOrEmpty(shared))
                {
                    continue;
                }

                var identity = $"{level}:{kind}:{(string.IsNullOrEmpty(id) ? $"cpus={shared}" : $"id={id}")}";
                if (!seen.Add(identity))
                {
                    continue;
                }

                var line = ParseUInt64(files.Read($"{cachePath}/coherency_line_size"));
                _ = int.TryParse(files.Read($"{cachePath}/ways_of_associativity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ways);
                var key = (level, kind, bytes, line, ways);
                groups[key] = groups.GetValueOrDefault(key) + 1;
            }
        }

        return groups
            .Select(kvp => new CpuCache(kvp.Key.Level, kvp.Key.Kind, kvp.Key.Bytes, kvp.Value, kvp.Key.Line, kvp.Key.Ways))
            .OrderBy(c => c.Level)
            .ThenBy(c => c.Kind, StringComparer.Ordinal)
            .ThenBy(c => c.Bytes)
            .ToList();
    }

    private static ulong CacheBytes(string text)
    {
        var match = CacheSizeRegex().Match(text);
        if (!match.Success)
        {
            return 0;
        }

        if (!ulong.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            return 0;
        }

        ulong multiplier = match.Groups[2].Value switch
        {
            "K" => 1024UL,
            "M" => 1024UL * 1024UL,
            "G" => 1024UL * 1024UL * 1024UL,
            _ => 1UL,
        };

        return value <= ulong.MaxValue / multiplier ? value * multiplier : 0;
    }

    public static Memory ScanMemory(LinuxFiles files)
    {
        var values = ParseFields(files.Read("/proc/meminfo"), ':');
        var properties = UdevProperties(files, "/run/udev/data/+dmi:id");
        _ = int.TryParse(properties.GetValueOrDefault("MEMORY_ARRAY_NUM_DEVICES"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var slots);
        ulong installed = 0;
        var complete = slots is >= 1 and <= 4096;
        var modules = new List<MemoryModule>();

        if (complete)
        {
            for (var index = 0; index < slots; index++)
            {
                var prefix = $"MEMORY_DEVICE_{index}";
                if (properties.GetValueOrDefault($"{prefix}_PRESENT") == "0")
                {
                    continue;
                }

                if (!properties.TryGetValue($"{prefix}_SIZE", out var sizeRaw) ||
                    !ulong.TryParse(sizeRaw, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) ||
                    bytes > ulong.MaxValue - installed)
                {
                    complete = false;
                    continue;
                }

                installed += bytes;
                if (bytes == 0)
                {
                    continue;
                }

                var slotParts = new[]
                {
                    properties.GetValueOrDefault($"{prefix}_BANK_LOCATOR"),
                    properties.GetValueOrDefault($"{prefix}_LOCATOR"),
                }.Where(s => !string.IsNullOrEmpty(s));
                var slot = string.Join(" · ", slotParts);

                var part = properties.GetValueOrDefault($"{prefix}_PART_NUMBER") ?? string.Empty;
                if (UnknownPartNumbers.Contains(part))
                {
                    part = string.Empty;
                }

                var identity = RamIdentifiers.Identify(part, properties.GetValueOrDefault($"{prefix}_MANUFACTURER") ?? string.Empty);
                modules.Add(new MemoryModule(
                    Slot: slot,
                    Bytes: bytes,
                    PartNumber: part,
                    Kind: properties.GetValueOrDefault($"{prefix}_TYPE") ?? string.Empty,
                    SpeedMts: ParseUInt64(properties.GetValueOrDefault($"{prefix}_CONFIGURED_SPEED_MTS")),
                    Voltage: CachedVoltage(properties.GetValueOrDefault($"{prefix}_CONFIGURED_VOLTAGE")),
                    MinimumVoltage: CachedVoltage(properties.GetValueOrDefault($"{prefix}_MINIMUM_VOLTAGE")),
                    MaximumVoltage: CachedVoltage(properties.GetValueOrDefault($"{prefix}_MAXIMUM_VOLTAGE")),
                    Manufacturer: identity.Manufacturer,
                    Series: identity.Series));
            }
        }

        var usable = Kilobytes(values.GetValueOrDefault("MemTotal"));
        if (!(complete && installed >= usable))
        {
            installed = 0;
        }

        return new Memory(
            Total: usable,
            Available: Kilobytes(values.GetValueOrDefault("MemAvailable")),
            Swap: Kilobytes(values.GetValueOrDefault("SwapTotal")),
            Installed: installed,
            Modules: modules);
    }

    public static IReadOnlyList<GraphicsCard> ScanGraphics(LinuxFiles files)
    {
        var ids = ScanPciNames(files);
        var amdModels = ScanAmdGpuNames(files);
        var cards = new List<GraphicsCard>();

        foreach (var address in files.Children("/sys/bus/pci/devices"))
        {
            var basePath = $"/sys/bus/pci/devices/{address}";
            if (!files.Read($"{basePath}/class").StartsWith("0x03", StringComparison.Ordinal))
            {
                continue;
            }

            var vendor = StripHexPrefix(files.Read($"{basePath}/vendor"));
            var device = StripHexPrefix(files.Read($"{basePath}/device"));
            var revision = StripHexPrefix(files.Read($"{basePath}/revision"));
            var subvendor = StripHexPrefix(files.Read($"{basePath}/subsystem_vendor"));
            var subdevice = StripHexPrefix(files.Read($"{basePath}/subsystem_device"));
            var subsystem = string.IsNullOrEmpty(subvendor) || string.IsNullOrEmpty(subdevice)
                ? string.Empty
                : $"{subvendor}:{subdevice}";

            var modelGroup = ids.Devices.GetValueOrDefault($"{vendor}:{device}") ?? $"PCI {vendor}:{device}";
            var boardModel = ids.Subsystems.GetValueOrDefault($"{vendor}:{device}:{subsystem}") ?? string.Empty;
            var model = files.Read($"{basePath}/product_name");
            var source = string.IsNullOrEmpty(model) ? GraphicsModelSource.Unknown : GraphicsModelSource.Driver;
            if (string.IsNullOrEmpty(model) && vendor == "1002" && amdModels.TryGetValue($"{device}:{revision}", out var amdModel))
            {
                model = amdModel;
                source = GraphicsModelSource.AmdDatabase;
            }

            var name = !string.IsNullOrEmpty(model)
                ? model
                : (!string.IsNullOrEmpty(boardModel) ? boardModel : modelGroup);

            cards.Add(new GraphicsCard(
                Name: name,
                VendorId: vendor,
                DeviceId: device,
                Driver: files.LinkName($"{basePath}/driver"),
                Address: address,
                Memory: ParseUInt64(files.Read($"{basePath}/mem_info_vram_total")),
                Model: model,
                Vendor: ids.Vendors.GetValueOrDefault(vendor) ?? string.Empty,
                BoardVendor: ids.Vendors.GetValueOrDefault(subvendor) ?? string.Empty,
                BoardModel: boardModel,
                ModelGroup: modelGroup,
                SubsystemId: subsystem,
                Revision: revision,
                ModelSource: source,
                ClockMhz: ActiveGraphicsClock(files.Read($"{basePath}/pp_dpm_sclk")),
                MemoryClockMhz: ActiveGraphicsClock(files.Read($"{basePath}/pp_dpm_mclk")),
                PcieCurrent: PcieLink(files.Read($"{basePath}/current_link_speed"), files.Read($"{basePath}/current_link_width")),
                PcieMaximum: PcieLink(files.Read($"{basePath}/max_link_speed"), files.Read($"{basePath}/max_link_width")),
                Utilization: GpuUtilization(files.Read($"{basePath}/gpu_busy_percent")),
                PowerWatts: GpuPower(files, basePath)));
        }

        return cards;
    }

    public static string PcieLink(string speed, string width)
    {
        var rateMatch = PcieSpeedRegex().Match(speed);
        var rate = rateMatch.Success ? rateMatch.Groups[1].Value : null;
        uint? lanes = uint.TryParse(width, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedLanes)
            ? parsedLanes
            : null;

        string? generation = null;
        if (rate is not null && double.TryParse(rate, NumberStyles.Float, CultureInfo.InvariantCulture, out var rateNum))
        {
            generation = rateNum switch
            {
                2.5 => "1.0",
                5.0 => "2.0",
                8.0 => "3.0",
                16.0 => "4.0",
                32.0 => "5.0",
                64.0 => "6.0",
                _ => null,
            };
        }

        var parts = new List<string>(3);
        if (generation is not null)
        {
            parts.Add($"PCIe {generation}");
        }

        if (rate is not null)
        {
            parts.Add($"{rate} GT/s");
        }

        if (lanes.HasValue && ValidPcieLanes.Contains(lanes.Value))
        {
            parts.Add($"x{lanes.Value}");
        }

        return string.Join(" · ", parts);
    }

    public static double? GpuUtilization(string text)
    {
        var value = NonNegativeNumber(text);
        return value is <= 100.0 ? value : null;
    }

    public static double? GpuPower(LinuxFiles files, string basePath)
    {
        foreach (var name in files.Children($"{basePath}/hwmon"))
        {
            var path = $"{basePath}/hwmon/{name}";
            var value = NonNegativeNumber(files.Read($"{path}/power1_average"))
                ?? NonNegativeNumber(files.Read($"{path}/power1_input"));
            if (value.HasValue)
            {
                return value.Value / 1_000_000.0;
            }
        }

        return null;
    }

    public static ulong ActiveGraphicsClock(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            if (!line.Contains('*'))
            {
                continue;
            }

            var match = ActiveClockRegex().Match(line);
            if (match.Success && ulong.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var mhz))
            {
                return mhz;
            }
        }

        return 0;
    }

    public static string CommonMemoryModel(Memory memory)
    {
        var modules = memory.Modules;
        if (memory.Installed == 0 || modules.Count == 0)
        {
            return string.Empty;
        }

        UInt128 sum = 0;
        foreach (var mod in modules)
        {
            sum += mod.Bytes;
        }

        if (sum != memory.Installed)
        {
            return string.Empty;
        }

        var first = modules[0];
        if (string.IsNullOrEmpty(first.Manufacturer) || string.IsNullOrEmpty(first.PartNumber))
        {
            return string.Empty;
        }

        var allMatch = modules.All(mod =>
            string.Equals(mod.Manufacturer, first.Manufacturer, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(mod.PartNumber, first.PartNumber, StringComparison.OrdinalIgnoreCase));
        if (!allMatch)
        {
            return string.Empty;
        }

        var title = string.Join(" ", new[] { first.Manufacturer, first.Series }.Where(s => !string.IsNullOrEmpty(s)));
        return $"{title} · {first.PartNumber}";
    }

    public static PciNames ScanPciNames(LinuxFiles files)
    {
        var vendors = new HashSet<string>(StringComparer.Ordinal);
        foreach (var address in files.Children("/sys/bus/pci/devices"))
        {
            var basePath = $"/sys/bus/pci/devices/{address}";
            if (files.Read($"{basePath}/class").StartsWith("0x03", StringComparison.Ordinal))
            {
                vendors.Add(StripHexPrefix(files.Read($"{basePath}/vendor")));
            }
        }

        var vendorNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var deviceNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var subsystemNames = new Dictionary<string, string>(StringComparer.Ordinal);

        var paths = new List<string>
        {
            "/usr/share/hwdata/pci.ids",
            "/usr/share/misc/pci.ids",
            "/usr/share/pci.ids",
            "/app/share/hwdata/pci.ids",
        };
        if (Environment.GetEnvironmentVariable("APPDIR") is { Length: > 0 } appdir)
        {
            paths.Add($"{appdir}/usr/share/hwdata/pci.ids");
        }

        var text = string.Empty;
        foreach (var path in paths)
        {
            text = files.Read(path);
            if (!string.IsNullOrEmpty(text))
            {
                break;
            }
        }

        var vendor = string.Empty;
        var device = string.Empty;
        var vendorName = string.Empty;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            var vendorMatch = PciVendorRegex().Match(line);
            if (vendorMatch.Success)
            {
                vendor = vendorMatch.Groups[1].Value;
                vendorName = vendorMatch.Groups[2].Value;
                vendorNames[vendor] = vendorName;
                device = string.Empty;
                continue;
            }

            if (vendors.Contains(vendor))
            {
                var devMatch = PciDeviceRegex().Match(line);
                if (devMatch.Success)
                {
                    device = devMatch.Groups[1].Value;
                    deviceNames[$"{vendor}:{device}"] = $"{vendorName} {devMatch.Groups[2].Value}";
                    continue;
                }

                if (!string.IsNullOrEmpty(device))
                {
                    var subMatch = PciSubsystemRegex().Match(line);
                    if (subMatch.Success)
                    {
                        subsystemNames[$"{vendor}:{device}:{subMatch.Groups[1].Value}:{subMatch.Groups[2].Value}"] = subMatch.Groups[3].Value;
                    }
                }
            }
        }

        return new PciNames(vendorNames, deviceNames, subsystemNames);
    }

    public static IReadOnlyDictionary<string, string> ScanAmdGpuNames(LinuxFiles files)
    {
        var paths = new List<string>
        {
            "/usr/share/libdrm/amdgpu.ids",
            "/app/share/libdrm/amdgpu.ids",
        };
        if (Environment.GetEnvironmentVariable("APPDIR") is { Length: > 0 } appdir)
        {
            paths.Add($"{appdir}/usr/share/libdrm/amdgpu.ids");
        }

        var text = string.Empty;
        foreach (var path in paths)
        {
            text = files.Read(path);
            if (!string.IsNullOrEmpty(text))
            {
                break;
            }
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            var match = AmdGpuIdRegex().Match(line);
            if (match.Success)
            {
                names[$"{match.Groups[1].Value.ToLowerInvariant()}:{match.Groups[2].Value.ToLowerInvariant()}"] = match.Groups[3].Value.Trim();
            }
        }

        return names;
    }

    public static IReadOnlyList<Drive> ScanDrives(LinuxFiles files)
    {
        var drives = new List<Drive>();
        foreach (var name in files.Children("/sys/block"))
        {
            var basePath = $"/sys/block/{name}";
            if (VirtualBlockDeviceRegex().IsMatch(name))
            {
                continue;
            }

            if (!files.Exists($"{basePath}/device"))
            {
                continue;
            }

            var sectors = ParseUInt64(files.Read($"{basePath}/size"));
            if (sectors == 0 || sectors > ulong.MaxValue / 512UL)
            {
                continue;
            }

            var number = files.Read($"{basePath}/dev");
            var properties = DevNumberRegex().IsMatch(number)
                ? UdevProperties(files, $"/run/udev/data/b{number}")
                : new Dictionary<string, string>();

            var model = DecodeUdev(properties.GetValueOrDefault("ID_MODEL_ENC") ?? string.Empty);
            if (string.IsNullOrEmpty(model))
            {
                model = (properties.GetValueOrDefault("ID_MODEL") ?? string.Empty).Replace('_', ' ');
            }

            if (string.IsNullOrEmpty(model))
            {
                model = files.Read($"{basePath}/device/model");
            }

            if (string.IsNullOrEmpty(model))
            {
                model = files.Read($"{basePath}/device/name");
            }

            if (string.IsNullOrEmpty(model))
            {
                model = name;
            }

            var connection = properties.GetValueOrDefault("ID_BUS") switch
            {
                "usb" => "USB",
                "nvme" => "NVMe",
                "ata" => properties.GetValueOrDefault("ID_ATA_SATA") == "1" ? "SATA" : "ATA",
                "mmc" => "MMC",
                _ => name.StartsWith("nvme", StringComparison.Ordinal) ? "NVMe" : string.Empty,
            };

            string kind;
            if (name.StartsWith("nvme", StringComparison.Ordinal))
            {
                kind = "NVMe SSD";
            }
            else
            {
                var rotational = files.Read($"{basePath}/queue/rotational");
                kind = rotational switch
                {
                    "0" => connection == "SATA" ? "SSD" : "SSD / Flash",
                    "1" => "HDD",
                    _ => string.Empty,
                };
            }

            drives.Add(new Drive(
                Name: name,
                Model: model,
                Vendor: DriveVendor(model, properties, files.Read($"{basePath}/device/vendor")),
                Bytes: sectors * 512UL,
                Kind: kind,
                Removable: files.Read($"{basePath}/removable") == "1",
                Connection: connection));
        }

        return drives;
    }

    public static Dictionary<string, string> UdevProperties(LinuxFiles files, string path)
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StringReader(files.Read(path));
        while (reader.ReadLine() is { } line)
        {
            if (!line.StartsWith("E:", StringComparison.Ordinal))
            {
                continue;
            }

            var rest = line[2..];
            var idx = rest.IndexOf('=');
            if (idx >= 0)
            {
                properties[rest[..idx]] = rest[(idx + 1)..].Trim();
            }
        }

        return properties;
    }

    public static string DecodeUdev(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        using var ms = new MemoryStream(value.Length);
        var i = 0;
        while (i < value.Length)
        {
            if (i + 3 < value.Length && value[i] == '\\' && value[i + 1] == 'x' &&
                byte.TryParse(value.AsSpan(i + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                ms.WriteByte(b);
                i += 4;
            }
            else
            {
                var bytes = Encoding.UTF8.GetBytes([value[i]]);
                ms.Write(bytes, 0, bytes.Length);
                i++;
            }
        }

        return LinuxFiles.DecodeUtf8Scrubbed(ms.ToArray()).Trim();
    }

    public static string DriveVendor(string model, IReadOnlyDictionary<string, string> properties, string rawVendor)
    {
        var prefix = WhitespaceOrUnderscoreRegex().Split(model).FirstOrDefault()?.ToUpperInvariant() ?? string.Empty;
        if (DriveBrands.TryGetValue(prefix, out var brand))
        {
            return brand;
        }

        string[] candidates =
        [
            properties.GetValueOrDefault("ID_VENDOR_FROM_DATABASE") ?? string.Empty,
            DecodeUdev(properties.GetValueOrDefault("ID_VENDOR_ENC") ?? string.Empty),
            (properties.GetValueOrDefault("ID_VENDOR") ?? string.Empty).Replace('_', ' '),
            rawVendor,
        ];

        foreach (var candidate in candidates)
        {
            var vendor = candidate.Trim();
            if (GenericDriveVendors.Contains(vendor))
            {
                continue;
            }

            if (HexIdRegex().IsMatch(vendor))
            {
                continue;
            }

            return vendor;
        }

        return string.Empty;
    }

    private static double? NonNegativeNumber(string text)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
            double.IsFinite(value) && value >= 0)
        {
            return value;
        }

        return null;
    }

    private static double? PositiveNumber(string text)
    {
        var value = NonNegativeNumber(text);
        return value is > 0 ? value : null;
    }

    private static ulong ParseUInt64(string? text)
    {
        return ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private static ulong Kilobytes(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return 0;
        }

        var token = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (token is null || !ulong.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return 0;
        }

        return number <= ulong.MaxValue / 1024UL ? number * 1024UL : 0;
    }

    private static double CachedVoltage(string? value)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains('.'))
        {
            return 0.0;
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
            double.IsFinite(number) && number > 0)
        {
            return number;
        }

        return 0.0;
    }

    private static string StripHexPrefix(string value)
    {
        var lower = value.ToLowerInvariant();
        return lower.StartsWith("0x", StringComparison.Ordinal) ? lower[2..] : lower;
    }

    [GeneratedRegex(@"^cpu\d+$")]
    private static partial Regex CpuNameRegex();

    [GeneratedRegex(@"^flags\s*:")]
    private static partial Regex FlagsLineRegex();

    [GeneratedRegex(@"^tpm\d+$")]
    private static partial Regex TpmNameRegex();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLineSplitRegex();

    [GeneratedRegex(@"^index\d+$")]
    private static partial Regex CacheIndexRegex();

    [GeneratedRegex(@"^(\d+)([KMG]?)$")]
    private static partial Regex CacheSizeRegex();

    [GeneratedRegex(@"^(2\.5|5(?:\.0)?|8(?:\.0)?|16(?:\.0)?|32(?:\.0)?|64(?:\.0)?) GT/s(?:\s|$)")]
    private static partial Regex PcieSpeedRegex();

    [GeneratedRegex(@"\b(\d+)\s*MHz\s*\*", RegexOptions.IgnoreCase)]
    private static partial Regex ActiveClockRegex();

    [GeneratedRegex(@"^([0-9a-f]{4})\s+(.+)$")]
    private static partial Regex PciVendorRegex();

    [GeneratedRegex(@"^\t([0-9a-f]{4})\s+(.+)$")]
    private static partial Regex PciDeviceRegex();

    [GeneratedRegex(@"^\t\t([0-9a-f]{4}) ([0-9a-f]{4})\s+(.+)$")]
    private static partial Regex PciSubsystemRegex();

    [GeneratedRegex(@"^([0-9a-fA-F]{4}),\s*([0-9a-fA-F]{2}),\s*(.+)$")]
    private static partial Regex AmdGpuIdRegex();

    [GeneratedRegex(@"^(loop|ram|zram|dm-|md|sr)")]
    private static partial Regex VirtualBlockDeviceRegex();

    [GeneratedRegex(@"^\d+:\d+$")]
    private static partial Regex DevNumberRegex();

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex WhitespaceOrUnderscoreRegex();

    [GeneratedRegex(@"^0x[0-9a-f]+$", RegexOptions.IgnoreCase)]
    private static partial Regex HexIdRegex();
}
