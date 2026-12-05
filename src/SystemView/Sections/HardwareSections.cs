using System.Globalization;
using SystemView.Core.Discovery;
using SystemView.Core.Models;
using SystemView.Widgets;
using static SystemView.Core.I18n.I18n;

namespace SystemView.Sections;

public static class HardwareSections
{
    public static void BuildProcessor(UiBuilder ui, Snapshot data, FirmwareDetails? firmware, Action appendFirmwareStatus)
    {
        ui.Heading(Translate("Processor"), data.Processor.Name);
        appendFirmwareStatus();

        var columns = ui.GroupColumns();
        var details = ui.Group(Translate("Identification"), columns);
        var cpu = data.Processor;
        ui.Row(details, Translate("Model"), cpu.Name);
        ui.Row(details, Translate("Manufacturer"), cpu.Vendor);
        ui.Row(details, Translate("Architecture"), cpu.Architecture);
        ui.Row(details, Translate("CPU family"), cpu.Family);
        ui.Row(details, Translate("Model ID"), cpu.ModelId);
        ui.Row(details, Translate("Stepping"), cpu.Stepping);

        var topology = ui.Group(Translate("Topology and socket"), columns);
        ui.Row(topology, Translate("Physical cores"), UiBuilder.Count(cpu.Cores));
        ui.Row(topology, Translate("Logical processors"), UiBuilder.Count(cpu.Threads));
        ui.Row(topology, Translate("Socket count"), UiBuilder.Count(cpu.Sockets));

        var processors = new List<FirmwareProcessor?>();
        if (firmware is not null)
        {
            foreach (var entry in firmware.Processors)
            {
                processors.Add(entry);
            }
        }

        if (processors.Count == 0)
        {
            var slots = Math.Max(cpu.Sockets, 1);
            for (var i = 0; i < slots; i++)
            {
                processors.Add(null);
            }
        }

        var locked = firmware is null;
        if (processors.Count == 1)
        {
            var entry = processors[0];
            ui.Row(topology, Translate("Socket"), entry?.Socket ?? string.Empty, locked: locked);
            ui.Row(topology, Translate("Socket type"), entry?.Upgrade ?? string.Empty, locked: locked);
        }
        else
        {
            for (var i = 0; i < processors.Count; i++)
            {
                var entry = processors[i];
                var socket = ui.Group(Translate("Socket %{number}", ("number", i + 1)), columns);
                ui.Row(socket, Translate("Socket"), entry?.Socket ?? string.Empty, locked: locked);
                ui.Row(socket, Translate("Socket type"), entry?.Upgrade ?? string.Empty, locked: locked);
            }
        }

        var clocks = ui.Group(Translate("Clock speed"), columns);
        var speed = cpu.Clocks;
        ui.Row(clocks, Translate("Base clock"), UiBuilder.Frequency(speed.BaseKhz));
        ui.Row(clocks, Translate("Minimum clock"), UiBuilder.Frequency(speed.MinimumKhz));
        ui.Row(clocks, Translate("Maximum clock"), UiBuilder.Frequency(speed.MaximumKhz));
        var current = ui.Row(clocks, Translate("Current clock range"), UiBuilder.CurrentClock(speed));
        ui.Track(current, snapshot => UiBuilder.CurrentClock(snapshot.Processor.Clocks));

        var control = ui.Group(Translate("Clock control"), columns);
        ui.Row(control, Translate("Available frequency steps"), string.Join(" · ", speed.StepsKhz.Select(UiBuilder.Frequency)));
        ui.Row(control, Translate("Frequency driver"), speed.Driver);
        var governor = ui.Row(control, Translate("Governor"), speed.Governor);
        ui.Track(governor, snapshot => snapshot.Processor.Clocks.Governor);
        ui.Row(control, Translate("Boost enabled"), UiBuilder.Enabled(speed.Boost));

        for (var i = 0; i < processors.Count; i++)
        {
            var entry = processors[i];
            var extraTitle = Translate("Additional processor information");
            if (processors.Count > 1)
            {
                extraTitle = Translate("%{section} · Socket %{number}", ("section", extraTitle), ("number", i + 1));
            }

            var extra = ui.Group(extraTitle, columns);
            ui.Row(extra, Translate("Voltage"), entry?.Voltage ?? string.Empty, locked: locked);
            ui.Row(extra, Translate("External clock"), entry?.ExternalClock ?? string.Empty, locked: locked);
            ui.Row(extra, Translate("Configured clock"), entry?.ConfiguredClock ?? string.Empty, locked: locked);
            ui.Row(extra, Translate("Maximum clock"), entry?.MaximumClock ?? string.Empty, locked: locked);
        }

        var caches = ui.Group(Translate("Caches"), columns);
        if (cpu.Caches.Count == 0)
        {
            ui.Row(caches, Translate("Cache information"), string.Empty);
        }

        foreach (var cache in cpu.Caches)
        {
            var kind = cache.Kind switch
            {
                "Data" => Translate("Data"),
                "Instruction" => Translate("Instructions"),
                "Unified" => Translate("Data and instructions"),
                _ => cache.Kind,
            };
            var title = Translate("L%{level} cache (%{type})", ("level", cache.Level), ("type", kind));
            var total = cache.Instances > 0 && cache.Bytes <= ulong.MaxValue / (ulong)cache.Instances
                ? UiBuilder.Capacity(cache.Bytes * (ulong)cache.Instances, binary: true)
                : Translate("Unknown");
            var info = new List<string>
            {
                Translate("%{count} × %{size} · %{total} total",
                    ("count", cache.Instances),
                    ("size", UiBuilder.Capacity(cache.Bytes, binary: true)),
                    ("total", total)),
            };
            if (cache.LineBytes > 0)
            {
                info.Add(Translate("%{size} cache lines", ("size", UiBuilder.Capacity(cache.LineBytes, binary: true))));
            }

            if (cache.Ways > 0)
            {
                info.Add(Translate("%{ways}-way associative", ("ways", cache.Ways)));
            }

            ui.Row(caches, title, string.Join("\n", info));
        }

        for (var i = 0; i < processors.Count; i++)
        {
            var entry = processors[i];
            var featuresTitle = Translate("Processor features");
            if (processors.Count > 1)
            {
                featuresTitle = Translate("%{section} · Socket %{number}", ("section", featuresTitle), ("number", i + 1));
            }

            var features = ui.Group(featuresTitle, columns);
            ui.Row(features, Translate("Processor Features"), entry is not null ? string.Join("\n", entry.Capabilities) : string.Empty, locked: locked);
            ui.Row(features, Translate("Characteristics"), entry is not null ? string.Join("\n", entry.Characteristics) : string.Empty, locked: locked);
        }
    }

    public static void BuildMainboard(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Mainboard"), data.Mainboard.Name);
        var board = data.Mainboard;
        var columns = ui.GroupColumns(2);
        var details = ui.Group(Translate("Identification"), columns);
        ui.Row(details, Translate("Manufacturer"), board.Vendor);
        ui.Row(details, Translate("Model"), board.Name);
        ui.Row(details, Translate("Revision"), board.Version);

        var firmware = ui.Group(Translate("Firmware"), columns);
        ui.Row(firmware, Translate("BIOS vendor"), board.BiosVendor);
        ui.Row(firmware, Translate("BIOS version"), board.BiosVersion);
        ui.Row(firmware, Translate("BIOS date"), board.BiosDate);

        var security = ui.Group(Translate("Boot and security"), columns);
        var mode = board.BootMode switch
        {
            "uefi" => "UEFI",
            "legacy" => Translate("Legacy BIOS"),
            _ => Translate("Unknown"),
        };
        ui.Row(security, Translate("Boot mode"), mode);
        ui.Row(security, Translate("Secure Boot"), UiBuilder.PowerState(board.SecureBoot));
        string tpm;
        if (board.TpmPresent is null)
        {
            tpm = Translate("Unknown");
        }
        else if (!board.TpmPresent.Value)
        {
            tpm = Translate("Not detected");
        }
        else if (board.TpmVersions.Count == 0)
        {
            tpm = Translate("Detected");
        }
        else
        {
            tpm = string.Join(" · ", board.TpmVersions.Select(v => $"TPM {v}"));
        }

        ui.Row(security, Translate("TPM"), tpm);
    }

    public static void BuildGraphics(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Graphics"));
        if (data.Graphics.Count == 0)
        {
            ui.Row(ui.Group(Translate("Graphics")), Translate("Display controller"), string.Empty);
        }

        foreach (var gpu in data.Graphics)
        {
            ui.SectionSubheading(gpu.Name);
            var columns = ui.GroupColumns(2);
            columns.SetMinChildrenPerLine(ui.IsSplitCollapsed ? 1u : 2u);
            ui.RegisterTwoColumnLayout(columns);

            var details = ui.Group(Translate("Identification"), columns);
            ui.Row(details, Translate("GPU model"), gpu.Model);
            ui.Row(details, Translate("GPU manufacturer"), gpu.Vendor);
            ui.Row(details, Translate("Card manufacturer"), gpu.BoardVendor);
            ui.Row(details, Translate("Board model"), gpu.BoardModel);
            ui.Row(details, Translate("Model group"), gpu.ModelGroup);

            var attached = data.Monitors.Where(m => m.GraphicsAddress == gpu.Address).ToList();
            if (attached.Count > 0)
            {
                var displays = attached.Select(monitor => string.Join(" · ", new[]
                {
                    UiBuilder.MonitorTitle(monitor),
                    monitor.Connector,
                    monitor.CurrentMode,
                    monitor.CurrentHz > 0 ? $"{UiBuilder.FormatRounded(monitor.CurrentHz, 2)} Hz" : string.Empty,
                }.Where(s => !string.IsNullOrEmpty(s))));
                ui.Row(details, Translate("Connected monitors"), string.Join("\n", displays), target: "monitors");
            }

            var pciGroup = ui.Group(Translate("PCI and driver"), columns);
            ui.Row(pciGroup, Translate("PCI ID"), $"{gpu.VendorId}:{gpu.DeviceId}");
            ui.Row(pciGroup, Translate("Subsystem ID"), gpu.SubsystemId);
            ui.Row(pciGroup, Translate("Revision"), gpu.Revision);
            ui.Row(pciGroup, Translate("PCI address"), gpu.Address);
            ui.Row(pciGroup, Translate("Kernel driver"), gpu.Driver);
            var gpuAddress = gpu.Address;
            var pcie = ui.Row(pciGroup, Translate("Current PCIe link"), !string.IsNullOrEmpty(gpu.PcieCurrent) ? gpu.PcieCurrent : Translate("Not reported"));
            ui.Track(pcie, snapshot =>
            {
                var value = snapshot.Graphics.FirstOrDefault(c => c.Address == gpuAddress)?.PcieCurrent;
                return !string.IsNullOrEmpty(value) ? value : Translate("Not reported");
            });
            ui.Row(pciGroup, Translate("Maximum PCIe link"), !string.IsNullOrEmpty(gpu.PcieMaximum) ? gpu.PcieMaximum : Translate("Not reported"));

            var memGroup = ui.Group(Translate("Memory and clocks"), columns);
            ui.Row(memGroup, Translate("Dedicated video memory"), UiBuilder.Capacity(gpu.Memory, binary: true));
            var gpuClock = ui.Row(memGroup, Translate("Current GPU clock"), gpu.ClockMhz > 0 ? $"{gpu.ClockMhz} MHz" : Translate("Not reported"));
            ui.Track(gpuClock, snapshot =>
            {
                var clock = snapshot.Graphics.FirstOrDefault(c => c.Address == gpuAddress)?.ClockMhz ?? 0;
                return clock > 0 ? $"{clock} MHz" : Translate("Not reported");
            });
            var memClock = ui.Row(memGroup, Translate("Current video memory clock"), gpu.MemoryClockMhz > 0 ? $"{gpu.MemoryClockMhz} MHz" : Translate("Not reported"));
            ui.Track(memClock, snapshot =>
            {
                var clock = snapshot.Graphics.FirstOrDefault(c => c.Address == gpuAddress)?.MemoryClockMhz ?? 0;
                return clock > 0 ? $"{clock} MHz" : Translate("Not reported");
            });
            var util = ui.Row(memGroup, Translate("GPU utilization"), gpu.Utilization.HasValue ? $"{UiBuilder.FormatRounded(gpu.Utilization.Value, 1)} %" : Translate("Not reported"));
            ui.Track(util, snapshot =>
            {
                var v = snapshot.Graphics.FirstOrDefault(c => c.Address == gpuAddress)?.Utilization;
                return v.HasValue ? $"{UiBuilder.FormatRounded(v.Value, 1)} %" : Translate("Not reported");
            });
            var power = ui.Row(memGroup, Translate("GPU power"), gpu.PowerWatts.HasValue ? $"{UiBuilder.FormatRounded(gpu.PowerWatts.Value, 2)} W" : Translate("Not reported"));
            ui.Track(power, snapshot =>
            {
                var v = snapshot.Graphics.FirstOrDefault(c => c.Address == gpuAddress)?.PowerWatts;
                return v.HasValue ? $"{UiBuilder.FormatRounded(v.Value, 2)} W" : Translate("Not reported");
            });

            var apiGroup = ui.Group(Translate("Graphics APIs"), columns);
            ui.Row(apiGroup, Translate("OpenGL"), string.IsNullOrEmpty(gpu.OpenGl) ? Translate("Not reported") : gpu.OpenGl);
            ui.Row(apiGroup, Translate("GLSL"), string.IsNullOrEmpty(gpu.Glsl) ? Translate("Not reported") : gpu.Glsl);
            ui.Row(apiGroup, Translate("OpenGL ES"), string.IsNullOrEmpty(gpu.OpenGlEs) ? Translate("Not reported") : gpu.OpenGlEs);
            if (!string.IsNullOrEmpty(gpu.Renderer))
            {
                ui.Row(apiGroup, Translate("OpenGL renderer"), gpu.Renderer);
            }

            ui.Row(apiGroup, Translate("Vulkan"), string.IsNullOrEmpty(gpu.Vulkan) ? Translate("Not reported") : gpu.Vulkan);
            if (!string.IsNullOrEmpty(gpu.VulkanDriver))
            {
                ui.Row(apiGroup, Translate("Vulkan driver"), gpu.VulkanDriver);
            }

            var kind = gpu.VulkanDeviceType switch
            {
                "PHYSICAL_DEVICE_TYPE_DISCRETE_GPU" => Translate("Discrete GPU"),
                "PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU" => Translate("Integrated GPU"),
                "PHYSICAL_DEVICE_TYPE_VIRTUAL_GPU" => Translate("Virtual GPU"),
                _ => Translate("Not reported"),
            };
            ui.Row(apiGroup, Translate("Vulkan device type"), kind);
            ui.Row(apiGroup, Translate("Vulkan driver version"), !string.IsNullOrEmpty(gpu.VulkanDriverVersion) ? gpu.VulkanDriverVersion : Translate("Not reported"));
        }
    }

    public static void BuildDrives(UiBuilder ui, Snapshot data, bool diskViewAvailable, Action? diskViewOpener)
    {
        Gtk.Widget? action = null;
        if (diskViewAvailable)
        {
            var button = Gtk.Button.NewFromIconName("system-view-system-symbolic");
            button.SetTooltipText(Translate("Open Disk View"));
            button.SetValign(Gtk.Align.Center);
            button.AddCssClass("flat");
            button.OnClicked += (_, _) =>
            {
                if (diskViewOpener is not null)
                {
                    diskViewOpener();
                }
                else
                {
                    Task.Run(DiskViewLauncher.Launch);
                }
            };
            action = button;
        }

        ui.Heading(Translate("Drives"), action: action);
        if (data.Drives.Count == 0)
        {
            ui.Row(ui.Group(Translate("Storage")), Translate("Drives"), string.Empty);
        }

        foreach (var drive in data.Drives)
        {
            ui.SectionSubheading(drive.Model);
            var columns = ui.GroupColumns();
            var identification = ui.Group(string.Empty, columns);
            ui.Row(identification, Translate("Model"), drive.Model);
            ui.Row(identification, Translate("Manufacturer"), drive.Vendor);

            var properties = ui.Group(string.Empty, columns);
            ui.Row(properties, Translate("Capacity"), UiBuilder.Capacity(drive.Bytes));
            ui.Row(properties, Translate("Type"), drive.Kind);

            var connection = ui.Group(string.Empty, columns);
            ui.Row(connection, Translate("Connection"), drive.Connection);
            ui.Row(connection, Translate("Device"), $"/dev/{drive.Name}");
            ui.Row(connection, Translate("Removable"), drive.Removable ? Translate("Yes") : Translate("No"));

            var health = ui.Group(string.Empty, columns);
            var status = drive.Health.Failing is null
                ? Translate("Not reported")
                : (drive.Health.Failing.Value ? Translate("Warning") : Translate("OK"));
            var updated = DriveHealthDiscovery.UpdatedText(drive.Health.UpdatedAt);
            ui.Row(health, Translate("Status (SMART)"), status);
            ui.Row(health, Translate("Temperature"), drive.Health.Temperature.HasValue ? $"{UiBuilder.FormatRounded(drive.Health.Temperature.Value, 1)} °C" : Translate("Not reported"));
            ui.Row(health, Translate("Power-on hours"), drive.Health.PowerOnHours?.ToString(CultureInfo.InvariantCulture) ?? Translate("Not reported"));
            ui.Row(health, Translate("Last updated"), !string.IsNullOrEmpty(updated) ? updated : Translate("Not reported"));
        }
    }

    public static void BuildMemory(UiBuilder ui, Snapshot data, FirmwareDetails? firmware, Action appendFirmwareStatus)
    {
        ui.Heading(Translate("Memory"));
        appendFirmwareStatus();

        var details = ui.Group(Translate("Memory"));
        ui.Row(details, Translate("Installed RAM"), UiBuilder.Capacity(data.Memory.Installed, binary: true));
        ui.Row(details, Translate("Usable RAM"), UiBuilder.Capacity(data.Memory.Total, binary: true));
        var available = ui.Row(details, Translate("Available RAM"), UiBuilder.Capacity(data.Memory.Available, binary: true));
        ui.Track(available, snapshot => UiBuilder.Capacity(snapshot.Memory.Available, binary: true));
        ui.Row(details, Translate("Swap"), data.Memory.Swap == 0 ? Translate("None") : UiBuilder.Capacity(data.Memory.Swap, binary: true));

        if (data.Memory.Modules.Count == 0)
        {
            return;
        }

        var columns = ui.GroupColumns();
        for (var i = 0; i < data.Memory.Modules.Count; i++)
        {
            var mod = data.Memory.Modules[i];
            var title = string.IsNullOrEmpty(mod.Slot) ? Translate("Module %{number}", ("number", i + 1)) : mod.Slot;
            var modGroup = ui.Group(title, columns);
            var info = new List<string> { UiBuilder.Capacity(mod.Bytes, binary: true) };
            if (!string.IsNullOrEmpty(mod.Kind))
            {
                info.Add(mod.Kind);
            }

            if (mod.SpeedMts > 0)
            {
                info.Add($"{mod.SpeedMts} MT/s");
            }

            var voltage = mod.Voltage > 0 && double.IsFinite(mod.Voltage) ? $"{UiBuilder.FormatRounded(mod.Voltage, 3)} V" : string.Empty;
            var minimum = mod.MinimumVoltage > 0 && double.IsFinite(mod.MinimumVoltage) ? $"{UiBuilder.FormatRounded(mod.MinimumVoltage, 3)} V" : string.Empty;
            var maximum = mod.MaximumVoltage > 0 && double.IsFinite(mod.MaximumVoltage) ? $"{UiBuilder.FormatRounded(mod.MaximumVoltage, 3)} V" : string.Empty;
            var part = mod.PartNumber;
            var manufacturer = mod.Manufacturer;

            if (firmware is not null)
            {
                var matching = firmware.Memory
                    .Where(entry => string.Join(" · ", new[] { entry.Bank, entry.Slot }.Where(s => !string.IsNullOrEmpty(s))) == mod.Slot)
                    .ToList();
                if (matching.Count == 1)
                {
                    var entry = matching[0];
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
            var value = string.Join("\n", new[] { model, string.Join(" · ", info) }.Where(s => !string.IsNullOrEmpty(s)));
            ui.Row(modGroup, Translate("Model"), value);
            ui.Row(modGroup, Translate("Timings (CL–tRCD–tRP–tRAS)"), Translate("Not reported"));
            ui.Row(modGroup, Translate("Voltage"), voltage, locked: firmware is null);
            ui.Row(modGroup, Translate("Minimum voltage"), minimum, locked: firmware is null);
            ui.Row(modGroup, Translate("Maximum voltage"), maximum, locked: firmware is null);
        }
    }
}
