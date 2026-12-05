using System.Globalization;
using System.Text.RegularExpressions;
using SystemView.Core.Discovery;
using SystemView.Core.Models;

namespace SystemView.Core.Export;

/// <summary>
/// English reports shared by the clipboard and CLI, independent of UI locale.
/// </summary>
public static partial class SnapshotExport
{
    public static string Overview(Snapshot data, bool includeNetwork = true)
    {
        var lines = new List<string>
        {
            $"# System View — {ReportTitle(data)}",
            "## Summary",
        };
        OverviewSection(lines, data, includeNetwork);
        return string.Join("\n", lines);
    }

    public static string Full(
        Snapshot data,
        FirmwareDetails? firmware = null,
        bool includeIdentifiers = true,
        bool includeMonitorSerial = false,
        bool includeUnmatchedMemory = false)
    {
        var lines = new List<string>
        {
            $"# System View — {ReportTitle(data)}",
            "## Graphics",
        };
        GraphicsSection(lines, data);
        lines.Add("## Processor");
        ProcessorSection(lines, data, firmware);
        lines.Add("## Mainboard");
        MainboardSection(lines, data);
        lines.Add("## Drives");
        DrivesSection(lines, data);
        lines.Add("## Memory");
        MemorySection(lines, data, firmware, includeUnmatchedMemory);
        lines.Add("## Monitors");
        MonitorsSection(lines, data, includeMonitorSerial);
        lines.Add("## Audio");
        AudioSection(lines, data);
        lines.Add("## Input Devices");
        InputsSection(lines, data);
        lines.Add("## Network");
        NetworkSection(lines, data, includeIdentifiers);
        lines.Add("## Bluetooth");
        BluetoothSection(lines, data);
        lines.Add("## Printers");
        if (!includeIdentifiers && data.Printers.Available)
        {
            AddRows(lines, [("Detected printers", data.Printers.Names.Count.ToString(CultureInfo.InvariantCulture))]);
        }
        else if (data.Printers.Names.Count == 0)
        {
            AddRows(lines, [("Printers", data.Printers.Available ? "None" : "Unknown")]);
        }
        else
        {
            AddRows(lines, data.Printers.Names.Select(name => ("Printer", name)));
        }

        lines.Add("## Operating System");
        SystemSection(lines, data);
        lines.Add("## Power");
        PowerSection(lines, data);
        lines.Add("## Sensors");
        SensorsSection(lines, data);
        lines.Add("## Video");
        VideoSection(lines, data);
        return string.Join("\n", lines);
    }

    public static string PlainText(string report, bool details)
    {
        var title = details ? "System View — Detailed report" : "System View — Summary";
        var lines = new List<string> { title, new string('=', title.Length) };
        var rowIndent = "  ";
        foreach (var line in report.Split('\n').Skip(1))
        {
            var heading = HeadingRegex().Match(line);
            if (heading.Success)
            {
                var level = heading.Groups[1].Value.Length;
                if (!details && level == 2)
                {
                    continue;
                }

                var label = heading.Groups[2].Value;
                var depth = details ? level - 2 : level - 3;
                var indent = new string(' ', Math.Max(0, depth) * 2);
                if (!string.IsNullOrEmpty(lines[^1]))
                {
                    lines.Add(string.Empty);
                }

                lines.Add(indent + label);
                if (depth == 0)
                {
                    lines.Add(new string('-', label.Length));
                    lines.Add(string.Empty);
                }

                rowIndent = indent + "  ";
            }
            else
            {
                lines.Add(rowIndent + BulletKeyRegex().Replace(line, "$1: "));
            }
        }

        return ControlCharRegex().Replace(string.Join("\n", lines), string.Empty);
    }

    private static string ReportTitle(Snapshot data) =>
        !string.IsNullOrEmpty(data.Hostname) ? data.Hostname
        : (!string.IsNullOrEmpty(data.Os) ? data.Os : "Unknown system");

    private static string FormatRounded(double value, int digits) =>
        Math.Round(value, digits, MidpointRounding.AwayFromZero).ToString("0.0#####", CultureInfo.InvariantCulture);

    private static void SensorsSection(List<string> lines, Snapshot data)
    {
        if (data.Sensors.Count == 0)
        {
            AddRows(lines, [("Sensor readings", "Not reported")]);
        }

        foreach (var group in data.Sensors.GroupBy(sensor => sensor.Id.Split('/')[0]))
        {
            var items = group.ToList();
            lines.Add($"### {items[0].Chip}");
            foreach (var sensor in items)
            {
                var number = NonDigitRegex().Replace(sensor.Id.Split('/')[^1], string.Empty);
                var label = !string.IsNullOrEmpty(sensor.Label)
                    ? sensor.Label
                    : (sensor.Kind == "temp" ? $"Temperature {number}" : $"Fan {number}");
                var value = sensor.Value.HasValue
                    ? (sensor.Kind == "temp"
                        ? $"{FormatRounded(sensor.Value.Value, 1)} °C"
                        : $"{(long)sensor.Value.Value} rpm")
                    : "Not reported";
                AddRows(lines, [(label, value)]);
            }
        }
    }

    private static void VideoSection(List<string> lines, Snapshot data)
    {
        if (data.VideoDevices.Count == 0)
        {
            AddRows(lines, [("Video devices", "Not reported")]);
        }

        foreach (var device in data.VideoDevices)
        {
            lines.Add($"### {device.Name}");
            AddRows(lines, [
                ("Name", device.Name),
                ("Device", device.Device),
                ("Type", device.Kind == "capture" ? "Video capture" : string.Empty),
            ]);
        }
    }

    private static void PowerSection(List<string> lines, Snapshot data)
    {
        var supply = data.PowerSupply;
        if (supply.Batteries.Count == 0 && supply.Adapters.Count == 0)
        {
            AddRows(lines, [("Power information", "Not reported")]);
        }

        foreach (var adapter in supply.Adapters)
        {
            lines.Add($"### Power adapter · {adapter.Name}");
            AddRows(lines, [("Connected", Enabled(adapter.Online))]);
        }

        foreach (var battery in supply.Batteries)
        {
            lines.Add($"### Battery · {battery.Name}");
            var status = battery.Status switch
            {
                "Charging" or "Discharging" or "Not charging" => battery.Status,
                "Full" => "Fully charged",
                _ => "Unknown",
            };
            var health = battery.Full.HasValue && battery.Design is > 0
                ? $"{FormatRounded(battery.Full.Value / battery.Design.Value * 100.0, 1)} %"
                : "Not reported";
            var remaining = battery.RemainingSeconds.HasValue
                ? (battery.RemainingSeconds.Value == 0 ? "0 min" : UptimeText(battery.RemainingSeconds.Value))
                : "Not reported";
            var label = battery.Status == "Charging" ? "Estimated time to full" : "Estimated time remaining";

            AddRows(lines, [
                ("Manufacturer", battery.Vendor),
                ("Model", battery.Model),
                ("Status", status),
                ("Charge", battery.Percent.HasValue ? $"{FormatRounded(battery.Percent.Value, 1)} %" : "Not reported"),
                ("Full charge capacity", battery.Full.HasValue ? $"{FormatRounded(battery.Full.Value, 2)} {battery.Unit}" : "Not reported"),
                ("Design capacity", battery.Design.HasValue ? $"{FormatRounded(battery.Design.Value, 2)} {battery.Unit}" : "Not reported"),
                ("Battery health", health),
                ("Charge cycles", battery.Cycles?.ToString(CultureInfo.InvariantCulture) ?? "Not reported"),
                ("Battery power", battery.Power.HasValue ? $"{FormatRounded(battery.Power.Value, 2)} W" : "Not reported"),
                (label, remaining),
            ]);
        }
    }

    private static void AddRows(List<string> lines, IEnumerable<(string Title, string Value)> entries)
    {
        foreach (var (title, value) in entries)
        {
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var parts = value.Split('\n').Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (parts.Count == 0)
            {
                continue;
            }

            lines.Add($"- **{title}:** {parts[0]}");
            for (var i = 1; i < parts.Count; i++)
            {
                lines.Add($"  - {parts[i]}");
            }
        }
    }

    private static string Unknown(string value) => string.IsNullOrEmpty(value) ? "Unknown" : value;

    private static string Capacity(ulong bytes, bool binary = false) =>
        bytes > 0 ? ByteFormatter.FormatBytes(bytes, binary) : "Unknown";

    private static string Enabled(bool? value) =>
        value is null ? "Unknown" : (value.Value ? "Yes" : "No");

    private static string UptimeText(double seconds)
    {
        if (!(seconds > 0))
        {
            return "Unknown";
        }

        var total = (int)seconds;
        var days = total / 86_400;
        var hours = (total % 86_400) / 3_600;
        var minutes = (total % 3_600) / 60;
        if (days > 0)
        {
            return $"{days} d {hours} h {minutes} min";
        }

        return hours > 0 ? $"{hours} h {minutes} min" : $"{minutes} min";
    }

    private static string Frequency(ulong khz)
    {
        if (khz == 0)
        {
            return "Unknown";
        }

        return khz >= 1_000_000
            ? $"{FormatRounded(khz / 1_000_000.0, 2)} GHz"
            : $"{FormatRounded(khz / 1_000.0, 1)} MHz";
    }

    private static string LinkSpeed(double mbps)
    {
        if (!(mbps > 0))
        {
            return "Unknown";
        }

        return mbps >= 1000.0
            ? $"{FormatRounded(mbps / 1000.0, 2)} Gbit/s"
            : $"{FormatRounded(mbps, 1)} Mbit/s";
    }

    private static string NetworkKind(string kind) => kind switch
    {
        "wifi" => "Wi-Fi",
        "bluetooth" => "Bluetooth PAN",
        _ => "Ethernet (LAN)",
    };

    private static string NetworkState(string state) => state switch
    {
        "connected" => "Connected",
        "disconnected" => "Disconnected",
        "connecting" => "Connecting",
        "disconnecting" => "Disconnecting",
        "unavailable" => "Unavailable",
        "unmanaged" => "Unmanaged",
        "failed" => "Connection failed",
        _ => "Unknown",
    };

    private static string AddressMethod(string method) => method switch
    {
        "auto" => "Automatic",
        "manual" => "Manual",
        "dhcp" => "DHCP",
        "link-local" => "Link-local",
        "shared" => "Shared",
        "disabled" => "Disabled",
        "ignore" => "Ignored",
        _ => "Unknown",
    };

    private static string InputKind(string kind) => kind switch
    {
        "keyboard" => "Keyboard",
        "mouse" => "Mouse",
        "gamepad" => "Gamepad / Joystick",
        "touchpad" => "Touchpad",
        "touchscreen" => "Touchscreen",
        "tablet" => "Graphics tablet",
        _ => "Input device",
    };

    private static void OverviewSection(List<string> lines, Snapshot data, bool includeNetwork)
    {
        var hardware = new List<(string, string)>();
        var cpu = data.Processor;
        var coresText = cpu.Cores > 0 ? cpu.Cores.ToString(CultureInfo.InvariantCulture) : "Unknown";
        var threadsText = cpu.Threads > 0 ? cpu.Threads.ToString(CultureInfo.InvariantCulture) : "Unknown";
        var cpuInfo = string.Join("\n", new[] { cpu.Name, $"{coresText} cores · {threadsText} threads" }.Where(s => !string.IsNullOrEmpty(s)));
        hardware.Add(("Processor", cpuInfo));
        hardware.Add(("Mainboard", string.Join(" ", new[] { data.Mainboard.Vendor, data.Mainboard.Name }.Where(s => !string.IsNullOrEmpty(s)))));

        var graphics = data.Graphics.Select(gpu =>
        {
            var vendor = string.IsNullOrEmpty(gpu.BoardVendor) ? gpu.Vendor : gpu.BoardVendor;
            if (vendor.StartsWith("ASUSTeK", StringComparison.Ordinal))
            {
                vendor = "ASUS";
            }

            return string.Join(" · ", string.IsNullOrEmpty(vendor) ? "Unknown" : vendor, gpu.Name, Capacity(gpu.Memory, binary: true));
        }).ToList();
        if (graphics.Count > 0)
        {
            hardware.Add(("Graphics", string.Join("\n", graphics)));
        }

        var monitors = data.Monitors.Select(monitor =>
            string.Join(" · ", Unknown(monitor.Vendor), Unknown(monitor.Model), Unknown(monitor.PreferredMode), Unknown(monitor.Connector))).ToList();
        if (monitors.Count > 0)
        {
            hardware.Add(("Monitors", string.Join("\n", monitors)));
        }

        var memoryInfo = new List<string>();
        var commonModel = Inventory.CommonMemoryModel(data.Memory);
        if (!string.IsNullOrEmpty(commonModel))
        {
            memoryInfo.Add(commonModel);
        }

        memoryInfo.Add(Capacity(data.Memory.Installed, binary: true));
        var kinds = data.Memory.Modules.Select(m => m.Kind).Where(k => !string.IsNullOrEmpty(k)).Distinct(StringComparer.Ordinal).ToList();
        if (kinds.Count > 0)
        {
            memoryInfo.Add(string.Join(" / ", kinds));
        }

        hardware.Add(("Memory", string.Join(" · ", memoryInfo)));

        var storage = data.Drives.Select(drive => $"{drive.Model} · {Capacity(drive.Bytes)}").ToList();
        if (storage.Count > 0)
        {
            hardware.Add(("Storage", string.Join("\n", storage)));
        }

        if (includeNetwork)
        {
            var connections = data.Connectivity.Devices.Select(device =>
            {
                var lanIp = device.Kind == "ethernet"
                    ? (device.Ipv4.Addresses.FirstOrDefault()?.Split('/')[0] ?? string.Empty)
                    : string.Empty;
                return string.Join(" · ", new[]
                {
                    NetworkKind(device.Kind),
                    device.Interface,
                    NetworkState(device.State),
                    device.Ssid,
                    device.SpeedMbps > 0 ? LinkSpeed(device.SpeedMbps) : string.Empty,
                    lanIp,
                }.Where(s => !string.IsNullOrEmpty(s)));
            }).ToList();

            foreach (var adapter in data.Connectivity.Bluetooth)
            {
                var adapterName = !string.IsNullOrEmpty(adapter.Name) ? adapter.Name : adapter.Id;
                var powerText = adapter.Powered is null ? "Unknown" : (adapter.Powered.Value ? "Active" : "Inactive");
                connections.Add($"Bluetooth · {adapterName} · {powerText}");
            }

            hardware.Add(("Network", connections.Count == 0 ? "None" : string.Join("\n", connections)));
        }

        lines.Add("### Hardware summary");
        AddRows(lines, hardware);
        lines.Add("### System");
        AddRows(lines, [
            ("Operating System", data.Os),
            ("Kernel", data.Kernel),
            ("Desktop Environment", data.Desktop),
            ("Uptime", UptimeText(data.Uptime)),
        ]);
    }

    private static void GraphicsSection(List<string> lines, Snapshot data)
    {
        if (data.Graphics.Count == 0)
        {
            lines.Add("- **Display controller:** Unknown");
        }

        foreach (var gpu in data.Graphics)
        {
            lines.Add($"### {gpu.Name}");
            lines.Add("#### Identification");
            AddRows(lines, [
                ("GPU model", gpu.Model),
                ("GPU manufacturer", gpu.Vendor),
                ("Card manufacturer", gpu.BoardVendor),
                ("Board model", gpu.BoardModel),
                ("Model group", gpu.ModelGroup),
            ]);

            var attached = data.Monitors.Where(m => m.GraphicsAddress == gpu.Address).ToList();
            if (attached.Count > 0)
            {
                var displays = attached.Select(monitor => string.Join(" · ", new[]
                {
                    MonitorTitle(monitor),
                    monitor.Connector,
                    monitor.CurrentMode,
                    monitor.CurrentHz > 0 ? $"{FormatRounded(monitor.CurrentHz, 2)} Hz" : string.Empty,
                }.Where(s => !string.IsNullOrEmpty(s))));
                AddRows(lines, [("Connected monitors", string.Join("\n", displays))]);
            }

            lines.Add("#### PCI and driver");
            AddRows(lines, [
                ("PCI ID", $"{gpu.VendorId}:{gpu.DeviceId}"),
                ("Subsystem ID", gpu.SubsystemId),
                ("Revision", gpu.Revision),
                ("PCI address", gpu.Address),
                ("Kernel driver", gpu.Driver),
                ("Current PCIe link", !string.IsNullOrEmpty(gpu.PcieCurrent) ? gpu.PcieCurrent : "Not reported"),
                ("Maximum PCIe link", !string.IsNullOrEmpty(gpu.PcieMaximum) ? gpu.PcieMaximum : "Not reported"),
            ]);

            lines.Add("#### Memory and clocks");
            AddRows(lines, [
                ("Dedicated video memory", Capacity(gpu.Memory, binary: true)),
                ("Current GPU clock", gpu.ClockMhz > 0 ? $"{gpu.ClockMhz} MHz" : "Not reported"),
                ("Current video memory clock", gpu.MemoryClockMhz > 0 ? $"{gpu.MemoryClockMhz} MHz" : "Not reported"),
                ("GPU utilization", gpu.Utilization.HasValue ? $"{FormatRounded(gpu.Utilization.Value, 1)} %" : "Not reported"),
                ("GPU power", gpu.PowerWatts.HasValue ? $"{FormatRounded(gpu.PowerWatts.Value, 2)} W" : "Not reported"),
            ]);

            lines.Add("#### Graphics APIs");
            var vkKind = gpu.VulkanDeviceType switch
            {
                "PHYSICAL_DEVICE_TYPE_DISCRETE_GPU" => "Discrete GPU",
                "PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU" => "Integrated GPU",
                "PHYSICAL_DEVICE_TYPE_VIRTUAL_GPU" => "Virtual GPU",
                _ => "Not reported",
            };
            AddRows(lines, [
                ("OpenGL", string.IsNullOrEmpty(gpu.OpenGl) ? "Not reported" : gpu.OpenGl),
                ("GLSL", string.IsNullOrEmpty(gpu.Glsl) ? "Not reported" : gpu.Glsl),
                ("OpenGL ES", string.IsNullOrEmpty(gpu.OpenGlEs) ? "Not reported" : gpu.OpenGlEs),
                ("OpenGL renderer", gpu.Renderer),
                ("Vulkan", string.IsNullOrEmpty(gpu.Vulkan) ? "Not reported" : gpu.Vulkan),
                ("Vulkan driver", gpu.VulkanDriver),
                ("Vulkan device type", vkKind),
                ("Vulkan driver version", !string.IsNullOrEmpty(gpu.VulkanDriverVersion) ? gpu.VulkanDriverVersion : "Not reported"),
            ]);
        }
    }

    private static void ProcessorSection(List<string> lines, Snapshot data, FirmwareDetails? firmware)
    {
        var cpu = data.Processor;
        lines.Add("### Identification");
        AddRows(lines, [
            ("Model", cpu.Name),
            ("Manufacturer", cpu.Vendor),
            ("Architecture", cpu.Architecture),
            ("CPU family", cpu.Family),
            ("Model ID", cpu.ModelId),
            ("Stepping", cpu.Stepping),
        ]);

        lines.Add("### Topology and socket");
        AddRows(lines, [
            ("Physical cores", cpu.Cores > 0 ? cpu.Cores.ToString(CultureInfo.InvariantCulture) : "Unknown"),
            ("Logical processors", cpu.Threads > 0 ? cpu.Threads.ToString(CultureInfo.InvariantCulture) : "Unknown"),
            ("Socket count", cpu.Sockets > 0 ? cpu.Sockets.ToString(CultureInfo.InvariantCulture) : "Unknown"),
        ]);

        if (firmware is not null)
        {
            for (var i = 0; i < firmware.Processors.Count; i++)
            {
                var entry = firmware.Processors[i];
                if (firmware.Processors.Count > 1)
                {
                    lines.Add($"### Socket {i + 1}");
                }

                AddRows(lines, [("Socket", entry.Socket), ("Socket type", entry.Upgrade)]);
            }
        }

        lines.Add("### Clock speed");
        var speed = cpu.Clocks;
        var current = Frequency(speed.CurrentMinKhz);
        if (speed.CurrentMaxKhz > speed.CurrentMinKhz)
        {
            current += $" – {Frequency(speed.CurrentMaxKhz)}";
        }

        AddRows(lines, [
            ("Base clock", Frequency(speed.BaseKhz)),
            ("Minimum clock", Frequency(speed.MinimumKhz)),
            ("Maximum clock", Frequency(speed.MaximumKhz)),
            ("Current clock range", current),
        ]);

        lines.Add("### Clock control");
        AddRows(lines, [
            ("Available frequency steps", string.Join(" · ", speed.StepsKhz.Select(Frequency))),
            ("Frequency driver", speed.Driver),
            ("Governor", speed.Governor),
            ("Boost enabled", Enabled(speed.Boost)),
        ]);

        if (firmware is not null)
        {
            for (var i = 0; i < firmware.Processors.Count; i++)
            {
                var entry = firmware.Processors[i];
                var suffix = firmware.Processors.Count > 1 ? $" · Socket {i + 1}" : string.Empty;
                lines.Add($"### Additional processor information{suffix}");
                AddRows(lines, [
                    ("Voltage", entry.Voltage),
                    ("External clock", entry.ExternalClock),
                    ("Configured clock", entry.ConfiguredClock),
                    ("Maximum clock", entry.MaximumClock),
                ]);
            }
        }

        lines.Add("### Caches");
        foreach (var cache in cpu.Caches)
        {
            var kind = cache.Kind switch
            {
                "Data" => "Data",
                "Instruction" => "Instructions",
                "Unified" => "Data and instructions",
                _ => cache.Kind,
            };
            var total = cache.Instances > 0 && cache.Bytes <= ulong.MaxValue / (ulong)cache.Instances
                ? Capacity(cache.Bytes * (ulong)cache.Instances, binary: true)
                : "Unknown";
            var info = new List<string> { $"{cache.Instances} × {Capacity(cache.Bytes, binary: true)} · {total} total" };
            if (cache.LineBytes > 0)
            {
                info.Add($"{Capacity(cache.LineBytes, binary: true)} cache lines");
            }

            if (cache.Ways > 0)
            {
                info.Add($"{cache.Ways}-way associative");
            }

            AddRows(lines, [($"L{cache.Level} cache ({kind})", string.Join("\n", info))]);
        }

        if (firmware is not null)
        {
            for (var i = 0; i < firmware.Processors.Count; i++)
            {
                var entry = firmware.Processors[i];
                var suffix = firmware.Processors.Count > 1 ? $" · Socket {i + 1}" : string.Empty;
                lines.Add($"### Processor features{suffix}");
                AddRows(lines, [
                    ("Processor Features", string.Join("\n", entry.Capabilities)),
                    ("Characteristics", string.Join("\n", entry.Characteristics)),
                ]);
            }
        }
    }

    private static void MainboardSection(List<string> lines, Snapshot data)
    {
        var board = data.Mainboard;
        lines.Add("### Identification");
        AddRows(lines, [("Manufacturer", board.Vendor), ("Model", board.Name), ("Revision", board.Version)]);
        lines.Add("### Firmware");
        AddRows(lines, [("BIOS vendor", board.BiosVendor), ("BIOS version", board.BiosVersion), ("BIOS date", board.BiosDate)]);
        lines.Add("### Boot and security");
        var mode = board.BootMode switch
        {
            "uefi" => "UEFI",
            "legacy" => "Legacy BIOS",
            _ => "Unknown",
        };
        var secureBoot = board.SecureBoot is null ? "Unknown" : (board.SecureBoot.Value ? "Active" : "Inactive");
        string tpm;
        if (board.TpmPresent is null)
        {
            tpm = "Unknown";
        }
        else if (!board.TpmPresent.Value)
        {
            tpm = "Not detected";
        }
        else if (board.TpmVersions.Count == 0)
        {
            tpm = "Detected";
        }
        else
        {
            tpm = string.Join(" · ", board.TpmVersions.Select(v => $"TPM {v}"));
        }

        AddRows(lines, [("Boot mode", mode), ("Secure Boot", secureBoot), ("TPM", tpm)]);
    }

    private static void DrivesSection(List<string> lines, Snapshot data)
    {
        if (data.Drives.Count == 0)
        {
            lines.Add("- **Drives:** Unknown");
        }

        foreach (var drive in data.Drives)
        {
            lines.Add($"### {drive.Model}");
            var updated = DriveHealthDiscovery.UpdatedText(drive.Health.UpdatedAt);
            AddRows(lines, [
                ("Model", drive.Model),
                ("Manufacturer", drive.Vendor),
                ("Capacity", Capacity(drive.Bytes)),
                ("Type", drive.Kind),
                ("Connection", drive.Connection),
                ("Device", $"/dev/{drive.Name}"),
                ("Removable", drive.Removable ? "Yes" : "No"),
                ("Status (SMART)", drive.Health.Failing is null ? "Not reported" : (drive.Health.Failing.Value ? "Warning" : "OK")),
                ("Temperature", drive.Health.Temperature.HasValue ? $"{FormatRounded(drive.Health.Temperature.Value, 1)} °C" : "Not reported"),
                ("Power-on hours", drive.Health.PowerOnHours?.ToString(CultureInfo.InvariantCulture) ?? "Not reported"),
                ("Last updated", !string.IsNullOrEmpty(updated) ? updated : "Not reported"),
            ]);
        }
    }

    private static void MemorySection(List<string> lines, Snapshot data, FirmwareDetails? firmware, bool includeUnmatchedMemory)
    {
        var memory = data.Memory;
        lines.Add("### Memory");
        AddRows(lines, [
            ("Installed RAM", Capacity(memory.Installed, binary: true)),
            ("Usable RAM", Capacity(memory.Total, binary: true)),
            ("Available RAM", Capacity(memory.Available, binary: true)),
            ("Swap", memory.Swap == 0 ? "None" : Capacity(memory.Swap, binary: true)),
        ]);

        var matched = new HashSet<int>();
        for (var index = 0; index < memory.Modules.Count; index++)
        {
            var mod = memory.Modules[index];
            var title = string.IsNullOrEmpty(mod.Slot) ? $"Module {index + 1}" : mod.Slot;
            lines.Add($"### {title}");
            var info = new List<string> { Capacity(mod.Bytes, binary: true) };
            if (!string.IsNullOrEmpty(mod.Kind))
            {
                info.Add(mod.Kind);
            }

            if (mod.SpeedMts > 0)
            {
                info.Add($"{mod.SpeedMts} MT/s");
            }

            var voltage = mod.Voltage > 0 && double.IsFinite(mod.Voltage) ? $"{FormatRounded(mod.Voltage, 3)} V" : string.Empty;
            var minimum = mod.MinimumVoltage > 0 && double.IsFinite(mod.MinimumVoltage) ? $"{FormatRounded(mod.MinimumVoltage, 3)} V" : string.Empty;
            var maximum = mod.MaximumVoltage > 0 && double.IsFinite(mod.MaximumVoltage) ? $"{FormatRounded(mod.MaximumVoltage, 3)} V" : string.Empty;
            var part = mod.PartNumber;
            var manufacturer = mod.Manufacturer;

            if (firmware is not null)
            {
                var matching = firmware.Memory
                    .Select((entry, idx) => (Entry: entry, Index: idx))
                    .Where(item => string.Join(" · ", new[] { item.Entry.Bank, item.Entry.Slot }.Where(s => !string.IsNullOrEmpty(s))) == mod.Slot)
                    .ToList();
                var uniqueSlot = !string.IsNullOrEmpty(mod.Slot) && memory.Modules.Count(other => other.Slot == mod.Slot) == 1;
                if (matching.Count == 1 && (!includeUnmatchedMemory || uniqueSlot))
                {
                    var (entry, firmwareIdx) = matching[0];
                    matched.Add(firmwareIdx);
                    if (!string.IsNullOrEmpty(entry.Voltage)) voltage = entry.Voltage;
                    if (!string.IsNullOrEmpty(entry.MinimumVoltage)) minimum = entry.MinimumVoltage;
                    if (!string.IsNullOrEmpty(entry.MaximumVoltage)) maximum = entry.MaximumVoltage;
                    if (!string.IsNullOrEmpty(entry.PartNumber)) part = entry.PartNumber;
                    if (!string.IsNullOrEmpty(entry.Manufacturer)) manufacturer = entry.Manufacturer;
                }
            }

            var identity = RamIdentifiers.Identify(part, manufacturer);
            var brand = string.Join(" ", new[] { identity.Manufacturer, identity.Series }.Where(s => !string.IsNullOrEmpty(s)));
            var model = string.Join(" · ", new[] { brand, part }.Where(s => !string.IsNullOrEmpty(s)));
            AddRows(lines, [
                ("Model", string.Join("\n", new[] { model, string.Join(" · ", info) }.Where(s => !string.IsNullOrEmpty(s)))),
                ("Timings (CL–tRCD–tRP–tRAS)", "Not reported"),
                ("Voltage", voltage),
                ("Minimum voltage", minimum),
                ("Maximum voltage", maximum),
            ]);
        }

        if (!includeUnmatchedMemory || firmware is null)
        {
            return;
        }

        for (var i = 0; i < firmware.Memory.Count; i++)
        {
            if (matched.Contains(i))
            {
                continue;
            }

            var entry = firmware.Memory[i];
            var location = string.Join(" · ", new[] { entry.Bank, entry.Slot }.Where(s => !string.IsNullOrEmpty(s)));
            lines.Add($"### Firmware memory device {i + 1}");
            AddRows(lines, [
                ("Location", location),
                ("Manufacturer", entry.Manufacturer),
                ("Part number", entry.PartNumber),
                ("Voltage", entry.Voltage),
                ("Minimum voltage", entry.MinimumVoltage),
                ("Maximum voltage", entry.MaximumVoltage),
            ]);
        }
    }

    private static void MonitorsSection(List<string> lines, Snapshot data, bool includeSerial)
    {
        if (data.Monitors.Count == 0)
        {
            lines.Add("- **Monitor:** Unknown");
        }

        for (var i = 0; i < data.Monitors.Count; i++)
        {
            var monitor = data.Monitors[i];
            lines.Add($"### {MonitorTitle(monitor, i + 1)}");
            var rows = new List<(string, string)>
            {
                ("Manufacturer", monitor.Vendor),
                ("Model", monitor.Model),
                ("Product ID", monitor.ProductId),
                ("Connection", monitor.Connector),
                ("Active", monitor.Active ? "Yes" : "No"),
                ("Current resolution", string.IsNullOrEmpty(monitor.CurrentMode) ? "Not reported" : monitor.CurrentMode),
                ("Current refresh rate", monitor.CurrentHz > 0 ? $"{FormatRounded(monitor.CurrentHz, 2)} Hz" : "Not reported"),
                ("Preferred resolution", monitor.PreferredMode),
                ("Preferred refresh rate", monitor.PreferredHz > 0 ? $"{FormatRounded(monitor.PreferredHz, 2)} Hz" : string.Empty),
            };
            if (includeSerial)
            {
                rows.Add(("Serial number", monitor.Serial));
            }

            if (monitor.WidthMm > 0 && monitor.HeightMm > 0)
            {
                var diagonal = Math.Sqrt(monitor.WidthMm * (double)monitor.WidthMm + monitor.HeightMm * (double)monitor.HeightMm) / 25.4;
                rows.Add(("Display size", $"{monitor.WidthMm} × {monitor.HeightMm} mm"));
                rows.Add(("Diagonal", $"{FormatRounded(diagonal, 1)}″"));
            }

            if (monitor.Modes.Count > 0)
            {
                rows.Add(("Supported resolutions", string.Join(" · ", monitor.Modes)));
            }

            AddRows(lines, rows);
        }
    }

    private static string MonitorTitle(Models.Monitor monitor, int fallback = 1)
    {
        var title = $"Monitor {(monitor.Number > 0 ? monitor.Number : fallback)}";
        return monitor.Primary == true ? $"{title} (Primary)" : title;
    }

    private static void AudioSection(List<string> lines, Snapshot data)
    {
        lines.Add("### Audio session");
        AddRows(lines, [
            ("Audio server", !string.IsNullOrEmpty(data.AudioSession.Server) ? data.AudioSession.Server : "Not reported"),
            ("Default output", !string.IsNullOrEmpty(data.AudioSession.Output) ? data.AudioSession.Output : "Not reported"),
            ("Default input", !string.IsNullOrEmpty(data.AudioSession.Input) ? data.AudioSession.Input : "Not reported"),
        ]);
        if (data.Audio.Count == 0)
        {
            lines.Add("- **Audio device:** Unknown");
        }

        foreach (var device in data.Audio)
        {
            lines.Add($"### {device.Name}");
            AddRows(lines, [
                ("Name", device.Name),
                ("Device ID", device.Id),
                ("Driver", device.Driver),
                ("Codecs", string.Join("\n", device.Codecs)),
            ]);
        }
    }

    private static void InputsSection(List<string> lines, Snapshot data)
    {
        if (data.Inputs.Count == 0)
        {
            lines.Add("- **Input device:** Unknown");
        }

        foreach (var device in data.Inputs)
        {
            lines.Add($"### {device.Name}");
            AddRows(lines, [
                ("Type", InputKind(device.Kind)),
                ("Connection", device.Bus),
                ("Vendor ID", device.VendorId),
                ("Product ID", device.ProductId),
            ]);
        }
    }

    private static void NetworkSection(List<string> lines, Snapshot data, bool includeIdentifiers)
    {
        if (data.Connectivity.Devices.Count == 0)
        {
            lines.Add("- **Network adapters:** None");
        }

        foreach (var device in data.Connectivity.Devices)
        {
            var title = string.Join(" · ", new[] { NetworkKind(device.Kind), device.Interface, device.Connection }.Where(s => !string.IsNullOrEmpty(s)));
            lines.Add($"### {title}");
            var rows = new List<(string, string)>();
            if (!string.IsNullOrEmpty(device.Name)) rows.Add(("Model", device.Name));
            rows.Add(("Interface", device.Interface));
            rows.Add(("Status", NetworkState(device.State)));
            if (!string.IsNullOrEmpty(device.Connection)) rows.Add(("Connection profile", device.Connection));
            rows.Add(("Link speed", LinkSpeed(device.SpeedMbps)));
            if (!string.IsNullOrEmpty(device.Duplex) && device.Duplex != "unknown")
            {
                rows.Add(("Duplex", device.Duplex == "full" ? "Full duplex" : (device.Duplex == "half" ? "Half duplex" : device.Duplex)));
            }

            rows.Add(("MAC address", device.Mac));
            if (!string.IsNullOrEmpty(device.PermanentMac)) rows.Add(("Permanent MAC address", device.PermanentMac));
            rows.Add(("MTU", device.Mtu > 0 ? $"{device.Mtu} B" : string.Empty));
            rows.Add(("Kernel driver", device.Driver));
            if (device.Kind == "wifi")
            {
                rows.Add(("SSID", device.Ssid));
                rows.Add(("Access point (BSSID)", device.Bssid));
                rows.Add(("Signal strength", device.Signal.HasValue ? $"{device.Signal.Value}%" : string.Empty));
                rows.Add(("Frequency", device.FrequencyMhz > 0 ? $"{device.FrequencyMhz} MHz" : string.Empty));
                rows.Add(("Security", device.Security == "open" ? "Open network" : device.Security));
            }

            AddRows(lines, rows);
            NetworkAddresses(lines, device.Ipv4, 4, includeIdentifiers);
            NetworkAddresses(lines, device.Ipv6, 6, includeIdentifiers);
        }
    }

    private static void BluetoothSection(List<string> lines, Snapshot data)
    {
        if (data.Connectivity.Bluetooth.Count == 0)
        {
            AddRows(lines, [("Bluetooth adapters", "None")]);
        }

        foreach (var adapter in data.Connectivity.Bluetooth)
        {
            var title = string.IsNullOrEmpty(adapter.Name) || adapter.Name == adapter.Id ? adapter.Id : $"{adapter.Id} · {adapter.Name}";
            lines.Add($"### {title}");
            AddRows(lines, [
                ("Name", adapter.Name),
                ("MAC address", adapter.Address),
                ("Enabled", Enabled(adapter.Powered)),
                ("Bluetooth version", adapter.Version),
                ("Link speed", "Not reported"),
                ("Discoverable", Enabled(adapter.Discoverable)),
                ("Pairable", Enabled(adapter.Pairable)),
                ("Kernel driver", adapter.Driver),
                ("Connected devices", adapter.Devices.Count(d => d.Connected).ToString(CultureInfo.InvariantCulture)),
            ]);

            foreach (var device in adapter.Devices)
            {
                var devTitle = !string.IsNullOrEmpty(device.Name)
                    ? device.Name
                    : (!string.IsNullOrEmpty(device.Address) ? device.Address : "Bluetooth device");
                lines.Add($"### {devTitle}");
                var devRows = new List<(string, string)>
                {
                    ("MAC address", device.Address),
                    ("Connected", Enabled(device.Connected)),
                    ("Paired", Enabled(device.Paired)),
                };
                if (device.Connected && device.Rssi.HasValue)
                {
                    devRows.Add(("Signal strength", $"{device.Rssi.Value} dBm"));
                }

                AddRows(lines, devRows);
            }
        }
    }

    private static void NetworkAddresses(List<string> lines, NetworkAddress config, int version, bool includeIdentifiers)
    {
        var missing = config.Available ? "None" : "Unknown";
        var prefix = $"IPv{version} · ";
        if (!includeIdentifiers)
        {
            AddRows(lines, [
                (prefix + "Address configuration", AddressMethod(config.Method)),
                (prefix + "DHCP", Enabled(config.Dhcp)),
            ]);
            return;
        }

        AddRows(lines, [
            (prefix + "IP addresses", config.Addresses.Count == 0 ? missing : string.Join("\n", config.Addresses)),
            (prefix + "Address configuration", AddressMethod(config.Method)),
            (prefix + "DHCP", Enabled(config.Dhcp)),
            (prefix + "Gateway", string.IsNullOrEmpty(config.Gateway) ? missing : config.Gateway),
            (prefix + "DNS servers", config.Dns.Count == 0 ? missing : string.Join("\n", config.Dns)),
            (prefix + "Search domains", string.Join("\n", config.Domains)),
        ]);
    }

    private static void SystemSection(List<string> lines, Snapshot data)
    {
        lines.Add("### System");
        AddRows(lines, [
            ("Operating System", data.Os),
            ("Kernel", data.Kernel),
            ("Desktop Environment", data.Desktop),
            ("Hostname", data.Hostname),
            ("Uptime", UptimeText(data.Uptime)),
        ]);
        lines.Add("### Runtime environment");
        var runtime = data.Runtime;
        var virtualization = runtime.Virtualization == "virtual-machine" ? "Virtual machine" : runtime.Virtualization;
        AddRows(lines, [
            ("Session type", Unknown(runtime.Session)),
            ("System architecture", Unknown(runtime.Architecture)),
            ("Virtualization", Unknown(virtualization)),
            ("Container", Unknown(runtime.Container)),
            ("Application format", Unknown(runtime.AppFormat)),
        ]);
    }

    [GeneratedRegex(@"^([#]{2,4}) (.*)$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^- \*\*(.*?):\*\* ")]
    private static partial Regex BulletKeyRegex();

    [GeneratedRegex(@"[\x00-\x09\x0b-\x1f\x7f-\x9f]")]
    private static partial Regex ControlCharRegex();

    [GeneratedRegex(@"\D")]
    private static partial Regex NonDigitRegex();
}
