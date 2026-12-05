using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SystemView.Core.Json;
using SystemView.Core.Models;

namespace SystemView.Core.Cli;

public sealed class CliSummaryReport
{
    [JsonPropertyName("schema_version")] public int SchemaVersion { get; init; } = 1;
    [JsonPropertyName("report")] public string Report { get; init; } = "summary";
    [JsonPropertyName("system")] public required CliSummarySystem System { get; init; }
    [JsonPropertyName("processor")] public required CliSummaryProcessor Processor { get; init; }
    [JsonPropertyName("mainboard")] public required CliSummaryMainboard Mainboard { get; init; }
    [JsonPropertyName("memory")] public required CliSummaryMemory Memory { get; init; }
    [JsonPropertyName("graphics")] public required IReadOnlyList<CliSummaryGraphics> Graphics { get; init; }
    [JsonPropertyName("drives")] public required IReadOnlyList<CliSummaryDrive> Drives { get; init; }
    [JsonPropertyName("monitors")] public required IReadOnlyList<CliSummaryMonitor> Monitors { get; init; }
}

public sealed record CliSummarySystem(
    [property: JsonPropertyName("os")] string Os,
    [property: JsonPropertyName("kernel")] string Kernel,
    [property: JsonPropertyName("desktop")] string Desktop);

public sealed record CliSummaryProcessor(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("cores")] int Cores,
    [property: JsonPropertyName("threads")] int Threads);

public sealed record CliSummaryMainboard(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("vendor")] string Vendor);

public sealed record CliSummaryMemory(
    [property: JsonPropertyName("installed_bytes")] ulong InstalledBytes);

public sealed record CliSummaryGraphics(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("vendor")] string Vendor,
    [property: JsonPropertyName("board_vendor")] string BoardVendor,
    [property: JsonPropertyName("memory_bytes")] ulong MemoryBytes);

public sealed record CliSummaryDrive(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("bytes")] ulong Bytes);

public sealed record CliSummaryMonitor(
    [property: JsonPropertyName("vendor")] string Vendor,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("connector")] string Connector,
    [property: JsonPropertyName("preferred_mode")] string PreferredMode);

public sealed class CliDetailsReport
{
    [JsonPropertyName("schema_version")] public int SchemaVersion { get; init; } = 1;
    [JsonPropertyName("report")] public string Report { get; init; } = "details";
    [JsonPropertyName("system")] public required CliDetailsSystem System { get; init; }
    [JsonPropertyName("runtime")] public required CliDetailsRuntime Runtime { get; init; }
    [JsonPropertyName("processor")] public required CliDetailsProcessor Processor { get; init; }
    [JsonPropertyName("mainboard")] public required CliDetailsMainboard Mainboard { get; init; }
    [JsonPropertyName("memory")] public required CliDetailsMemory Memory { get; init; }
    [JsonPropertyName("graphics")] public required IReadOnlyList<CliDetailsGraphics> Graphics { get; init; }
    [JsonPropertyName("drives")] public required IReadOnlyList<CliDetailsDrive> Drives { get; init; }
    [JsonPropertyName("monitors")] public required IReadOnlyList<CliDetailsMonitor> Monitors { get; init; }
    [JsonPropertyName("audio")] public required IReadOnlyList<CliDetailsAudio> Audio { get; init; }
    [JsonPropertyName("audio_session")] public required CliDetailsAudioSession AudioSession { get; init; }
    [JsonPropertyName("input_devices")] public required IReadOnlyList<CliDetailsInput> InputDevices { get; init; }
    [JsonPropertyName("cameras")] public required IReadOnlyList<CliDetailsCamera> Cameras { get; init; }
    [JsonPropertyName("printers")] public required CliDetailsPrinters Printers { get; init; }
    [JsonPropertyName("network")] public required IReadOnlyList<CliDetailsNetwork> Network { get; init; }
    [JsonPropertyName("bluetooth")] public required IReadOnlyList<CliDetailsBluetoothAdapter> Bluetooth { get; init; }
    [JsonPropertyName("power")] public required CliDetailsPower Power { get; init; }
    [JsonPropertyName("sensors")] public required IReadOnlyList<CliDetailsSensor> Sensors { get; init; }
    [JsonPropertyName("firmware")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CliDetailsFirmware? Firmware { get; init; }
}

public sealed class CliDetailsSystem
{
    [JsonPropertyName("os")] public required string Os { get; init; }
    [JsonPropertyName("kernel")] public required string Kernel { get; init; }
    [JsonPropertyName("desktop")] public required string Desktop { get; init; }
    [JsonPropertyName("product")] public required string Product { get; init; }
    [JsonPropertyName("uptime_seconds")] public double UptimeSeconds { get; init; }
    [JsonPropertyName("hostname")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hostname { get; init; }
}

public sealed record CliDetailsRuntime(
    [property: JsonPropertyName("session")] string Session,
    [property: JsonPropertyName("architecture")] string Architecture,
    [property: JsonPropertyName("virtualization")] string Virtualization,
    [property: JsonPropertyName("container")] string Container,
    [property: JsonPropertyName("app_format")] string AppFormat);

public sealed record CliDetailsClocks(
    [property: JsonPropertyName("minimum_khz")] ulong MinimumKhz,
    [property: JsonPropertyName("maximum_khz")] ulong MaximumKhz,
    [property: JsonPropertyName("base_khz")] ulong BaseKhz,
    [property: JsonPropertyName("current_min_khz")] ulong CurrentMinKhz,
    [property: JsonPropertyName("current_max_khz")] ulong CurrentMaxKhz,
    [property: JsonPropertyName("steps_khz")] IReadOnlyList<ulong> StepsKhz,
    [property: JsonPropertyName("driver")] string Driver,
    [property: JsonPropertyName("governor")] string Governor,
    [property: JsonPropertyName("boost")] bool? Boost);

public sealed record CliDetailsCache(
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("bytes")] ulong Bytes,
    [property: JsonPropertyName("instances")] int Instances,
    [property: JsonPropertyName("line_bytes")] ulong LineBytes,
    [property: JsonPropertyName("ways")] int Ways);

public sealed record CliDetailsProcessor(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("vendor")] string Vendor,
    [property: JsonPropertyName("architecture")] string Architecture,
    [property: JsonPropertyName("cores")] int Cores,
    [property: JsonPropertyName("threads")] int Threads,
    [property: JsonPropertyName("sockets")] int Sockets,
    [property: JsonPropertyName("family")] string Family,
    [property: JsonPropertyName("model_id")] string ModelId,
    [property: JsonPropertyName("stepping")] string Stepping,
    [property: JsonPropertyName("flags")] IReadOnlyList<string> Flags,
    [property: JsonPropertyName("clocks")] CliDetailsClocks Clocks,
    [property: JsonPropertyName("caches")] IReadOnlyList<CliDetailsCache> Caches);

public sealed record CliDetailsMainboard(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("vendor")] string Vendor,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("bios_vendor")] string BiosVendor,
    [property: JsonPropertyName("bios_version")] string BiosVersion,
    [property: JsonPropertyName("bios_date")] string BiosDate,
    [property: JsonPropertyName("boot_mode")] string BootMode,
    [property: JsonPropertyName("secure_boot")] bool? SecureBoot,
    [property: JsonPropertyName("tpm_present")] bool? TpmPresent,
    [property: JsonPropertyName("tpm_versions")] IReadOnlyList<string> TpmVersions);

public sealed record CliDetailsMemoryModule(
    [property: JsonPropertyName("slot")] string Slot,
    [property: JsonPropertyName("bytes")] ulong Bytes,
    [property: JsonPropertyName("part_number")] string PartNumber,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("speed_mts")] ulong SpeedMts,
    [property: JsonPropertyName("manufacturer")] string Manufacturer,
    [property: JsonPropertyName("series")] string Series,
    [property: JsonPropertyName("voltage_volts")] double VoltageVolts,
    [property: JsonPropertyName("minimum_voltage_volts")] double MinimumVoltageVolts,
    [property: JsonPropertyName("maximum_voltage_volts")] double MaximumVoltageVolts);

public sealed record CliDetailsMemory(
    [property: JsonPropertyName("installed_bytes")] ulong InstalledBytes,
    [property: JsonPropertyName("usable_bytes")] ulong UsableBytes,
    [property: JsonPropertyName("available_bytes")] ulong AvailableBytes,
    [property: JsonPropertyName("swap_bytes")] ulong SwapBytes,
    [property: JsonPropertyName("modules")] IReadOnlyList<CliDetailsMemoryModule> Modules);

public sealed record CliDetailsGraphics(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("vendor_id")] string VendorId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("driver")] string Driver,
    [property: JsonPropertyName("address")] string Address,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("vendor")] string Vendor,
    [property: JsonPropertyName("board_vendor")] string BoardVendor,
    [property: JsonPropertyName("board_model")] string BoardModel,
    [property: JsonPropertyName("model_group")] string ModelGroup,
    [property: JsonPropertyName("subsystem_id")] string SubsystemId,
    [property: JsonPropertyName("revision")] string Revision,
    [property: JsonPropertyName("clock_mhz")] ulong ClockMhz,
    [property: JsonPropertyName("memory_clock_mhz")] ulong MemoryClockMhz,
    [property: JsonPropertyName("pcie_current")] string PcieCurrent,
    [property: JsonPropertyName("pcie_maximum")] string PcieMaximum,
    [property: JsonPropertyName("power_watts")] double? PowerWatts,
    [property: JsonPropertyName("memory_bytes")] ulong MemoryBytes,
    [property: JsonPropertyName("utilization_percent")] double? UtilizationPercent);

public sealed record CliDetailsDriveHealth(
    [property: JsonPropertyName("failing")] bool? Failing,
    [property: JsonPropertyName("power_on_hours")] ulong? PowerOnHours,
    [property: JsonPropertyName("temperature_celsius")] double? TemperatureCelsius,
    [property: JsonPropertyName("updated_at_unix_seconds")] ulong? UpdatedAtUnixSeconds);

public sealed record CliDetailsDrive(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("vendor")] string Vendor,
    [property: JsonPropertyName("bytes")] ulong Bytes,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("removable")] bool Removable,
    [property: JsonPropertyName("connection")] string Connection,
    [property: JsonPropertyName("health")] CliDetailsDriveHealth Health);

public sealed class CliDetailsMonitor
{
    [JsonPropertyName("connector")] public required string Connector { get; init; }
    [JsonPropertyName("model")] public required string Model { get; init; }
    [JsonPropertyName("vendor")] public required string Vendor { get; init; }
    [JsonPropertyName("product_id")] public required string ProductId { get; init; }
    [JsonPropertyName("width_mm")] public int WidthMm { get; init; }
    [JsonPropertyName("height_mm")] public int HeightMm { get; init; }
    [JsonPropertyName("preferred_mode")] public required string PreferredMode { get; init; }
    [JsonPropertyName("preferred_hz")] public double PreferredHz { get; init; }
    [JsonPropertyName("modes")] public required IReadOnlyList<string> Modes { get; init; }
    [JsonPropertyName("active")] public bool Active { get; init; }
    [JsonPropertyName("number")] public int Number { get; init; }
    [JsonPropertyName("primary")] public bool? Primary { get; init; }
    [JsonPropertyName("current_mode")] public required string CurrentMode { get; init; }
    [JsonPropertyName("current_hz")] public double CurrentHz { get; init; }
    [JsonPropertyName("graphics_address")] public required string GraphicsAddress { get; init; }
    [JsonPropertyName("serial")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Serial { get; init; }
}

public sealed record CliDetailsAudio(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("driver")] string Driver,
    [property: JsonPropertyName("codecs")] IReadOnlyList<string> Codecs);

public sealed class CliDetailsAudioSession
{
    [JsonPropertyName("server")] public required string Server { get; init; }
    [JsonPropertyName("output")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Output { get; init; }
    [JsonPropertyName("input")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Input { get; init; }
}

public sealed record CliDetailsInput(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("bus")] string Bus,
    [property: JsonPropertyName("vendor_id")] string VendorId,
    [property: JsonPropertyName("product_id")] string ProductId);

public sealed record CliDetailsCamera(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("device")] string Device,
    [property: JsonPropertyName("kind")] string Kind);

public sealed class CliDetailsPrinters
{
    [JsonPropertyName("available")] public bool Available { get; init; }
    [JsonPropertyName("count")] public int Count { get; init; }
    [JsonPropertyName("names")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Names { get; init; }
}

public sealed class CliDetailsNetworkAddress
{
    [JsonPropertyName("available")] public bool Available { get; init; }
    [JsonPropertyName("method")] public required string Method { get; init; }
    [JsonPropertyName("dhcp")] public bool? Dhcp { get; init; }
    [JsonPropertyName("addresses")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Addresses { get; init; }
    [JsonPropertyName("gateway")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Gateway { get; init; }
    [JsonPropertyName("dns")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Dns { get; init; }
    [JsonPropertyName("domains")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Domains { get; init; }
}

public sealed class CliDetailsNetwork
{
    [JsonPropertyName("interface")] public required string Interface { get; init; }
    [JsonPropertyName("kind")] public required string Kind { get; init; }
    [JsonPropertyName("name")] public required string Name { get; init; }
    [JsonPropertyName("driver")] public required string Driver { get; init; }
    [JsonPropertyName("state")] public required string State { get; init; }
    [JsonPropertyName("speed_mbps")] public double SpeedMbps { get; init; }
    [JsonPropertyName("duplex")] public required string Duplex { get; init; }
    [JsonPropertyName("frequency_mhz")] public uint FrequencyMhz { get; init; }
    [JsonPropertyName("security")] public required string Security { get; init; }
    [JsonPropertyName("mtu_bytes")] public uint MtuBytes { get; init; }
    [JsonPropertyName("signal_percent")] public int? SignalPercent { get; init; }
    [JsonPropertyName("ipv4")] public required CliDetailsNetworkAddress Ipv4 { get; init; }
    [JsonPropertyName("ipv6")] public required CliDetailsNetworkAddress Ipv6 { get; init; }
    [JsonPropertyName("mac")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Mac { get; init; }
    [JsonPropertyName("permanent_mac")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PermanentMac { get; init; }
    [JsonPropertyName("connection")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Connection { get; init; }
    [JsonPropertyName("ssid")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Ssid { get; init; }
    [JsonPropertyName("bssid")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Bssid { get; init; }
}

public sealed class CliDetailsBluetoothDevice
{
    [JsonPropertyName("connected")] public bool Connected { get; init; }
    [JsonPropertyName("paired")] public bool Paired { get; init; }
    [JsonPropertyName("rssi_dbm")] public short? RssiDbm { get; init; }
    [JsonPropertyName("name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }
    [JsonPropertyName("address")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Address { get; init; }
}

public sealed class CliDetailsBluetoothAdapter
{
    [JsonPropertyName("id")] public required string Id { get; init; }
    [JsonPropertyName("powered")] public bool? Powered { get; init; }
    [JsonPropertyName("discoverable")] public bool? Discoverable { get; init; }
    [JsonPropertyName("pairable")] public bool? Pairable { get; init; }
    [JsonPropertyName("version")] public required string Version { get; init; }
    [JsonPropertyName("driver")] public required string Driver { get; init; }
    [JsonPropertyName("roles")] public required IReadOnlyList<string> Roles { get; init; }
    [JsonPropertyName("devices")] public required IReadOnlyList<CliDetailsBluetoothDevice> Devices { get; init; }
    [JsonPropertyName("name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }
    [JsonPropertyName("address")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Address { get; init; }
}

public sealed record CliDetailsBattery(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("vendor")] string Vendor,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("percent")] double? Percent,
    [property: JsonPropertyName("full")] double? Full,
    [property: JsonPropertyName("design")] double? Design,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("cycles")] ulong? Cycles,
    [property: JsonPropertyName("remaining_seconds")] ulong? RemainingSeconds,
    [property: JsonPropertyName("power_watts")] double? PowerWatts);

public sealed record CliDetailsAdapter(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("online")] bool? Online);

public sealed record CliDetailsPower(
    [property: JsonPropertyName("batteries")] IReadOnlyList<CliDetailsBattery> Batteries,
    [property: JsonPropertyName("adapters")] IReadOnlyList<CliDetailsAdapter> Adapters);

public sealed record CliDetailsSensor(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("chip")] string Chip,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("value")] double? Value,
    [property: JsonPropertyName("unit")] string Unit);

public sealed record CliDetailsFirmwareProcessor(
    [property: JsonPropertyName("socket")] string Socket,
    [property: JsonPropertyName("upgrade")] string Upgrade,
    [property: JsonPropertyName("capabilities")] IReadOnlyList<string> Capabilities,
    [property: JsonPropertyName("characteristics")] IReadOnlyList<string> Characteristics,
    [property: JsonPropertyName("voltage_volts")] double? VoltageVolts,
    [property: JsonPropertyName("external_clock_mhz")] double? ExternalClockMhz,
    [property: JsonPropertyName("maximum_clock_mhz")] double? MaximumClockMhz,
    [property: JsonPropertyName("configured_clock_mhz")] double? ConfiguredClockMhz);

public sealed record CliDetailsFirmwareMemory(
    [property: JsonPropertyName("slot")] string Slot,
    [property: JsonPropertyName("bank")] string Bank,
    [property: JsonPropertyName("manufacturer")] string Manufacturer,
    [property: JsonPropertyName("part_number")] string PartNumber,
    [property: JsonPropertyName("voltage_volts")] double? VoltageVolts,
    [property: JsonPropertyName("minimum_voltage_volts")] double? MinimumVoltageVolts,
    [property: JsonPropertyName("maximum_voltage_volts")] double? MaximumVoltageVolts);

public sealed record CliDetailsFirmware(
    [property: JsonPropertyName("processors")] IReadOnlyList<CliDetailsFirmwareProcessor> Processors,
    [property: JsonPropertyName("memory")] IReadOnlyList<CliDetailsFirmwareMemory> Memory);

public sealed record CliUpdateCheckJson(
    [property: JsonPropertyName("current_version")] string CurrentVersion,
    [property: JsonPropertyName("latest_version")] string? LatestVersion,
    [property: JsonPropertyName("update_available")] bool UpdateAvailable,
    [property: JsonPropertyName("runtime")] string Runtime,
    [property: JsonPropertyName("can_self_update")] bool CanSelfUpdate,
    [property: JsonPropertyName("release_url")] string? ReleaseUrl,
    [property: JsonPropertyName("asset_name")] string? AssetName,
    [property: JsonPropertyName("notes")] string? Notes);

public sealed record CliSelfUpdateUpToDateJson(
    [property: JsonPropertyName("updated")] bool Updated,
    [property: JsonPropertyName("current_version")] string CurrentVersion,
    [property: JsonPropertyName("message")] string Message);

public sealed record CliSelfUpdateInstalledJson(
    [property: JsonPropertyName("updated")] bool Updated,
    [property: JsonPropertyName("previous_version")] string PreviousVersion,
    [property: JsonPropertyName("new_version")] string NewVersion,
    [property: JsonPropertyName("appimage_path")] string AppImagePath);

public static class CliJson
{
    public static string SerializeSummary(Snapshot data)
    {
        var report = new CliSummaryReport
        {
            System = new CliSummarySystem(data.Os, data.Kernel, data.Desktop),
            Processor = new CliSummaryProcessor(data.Processor.Name, data.Processor.Cores, data.Processor.Threads),
            Mainboard = new CliSummaryMainboard(data.Mainboard.Name, data.Mainboard.Vendor),
            Memory = new CliSummaryMemory(data.Memory.Installed),
            Graphics = data.Graphics.Select(gpu => new CliSummaryGraphics(gpu.Name, gpu.Vendor, gpu.BoardVendor, gpu.Memory)).ToList(),
            Drives = data.Drives.Select(drive => new CliSummaryDrive(drive.Model, drive.Bytes)).ToList(),
            Monitors = data.Monitors.Select(monitor => new CliSummaryMonitor(monitor.Vendor, monitor.Model, monitor.Connector, monitor.PreferredMode)).ToList(),
        };
        return JsonSerializer.Serialize(report, SystemViewJsonContext.Default.CliSummaryReport);
    }

    public static string SerializeDetails(Snapshot data, bool includeIdentifiers, FirmwareDetails? firmware = null)
    {
        var cpu = data.Processor;
        var memory = data.Memory;

        var report = new CliDetailsReport
        {
            System = new CliDetailsSystem
            {
                Os = data.Os,
                Kernel = data.Kernel,
                Desktop = data.Desktop,
                Product = data.Product,
                UptimeSeconds = data.Uptime,
                Hostname = includeIdentifiers ? data.Hostname : null,
            },
            Runtime = new CliDetailsRuntime(
                data.Runtime.Session,
                data.Runtime.Architecture,
                data.Runtime.Virtualization,
                data.Runtime.Container,
                data.Runtime.AppFormat),
            Processor = new CliDetailsProcessor(
                cpu.Name,
                cpu.Vendor,
                cpu.Architecture,
                cpu.Cores,
                cpu.Threads,
                cpu.Sockets,
                cpu.Family,
                cpu.ModelId,
                cpu.Stepping,
                cpu.Flags,
                new CliDetailsClocks(
                    cpu.Clocks.MinimumKhz,
                    cpu.Clocks.MaximumKhz,
                    cpu.Clocks.BaseKhz,
                    cpu.Clocks.CurrentMinKhz,
                    cpu.Clocks.CurrentMaxKhz,
                    cpu.Clocks.StepsKhz,
                    cpu.Clocks.Driver,
                    cpu.Clocks.Governor,
                    cpu.Clocks.Boost),
                cpu.Caches.Select(c => new CliDetailsCache(c.Level, c.Kind, c.Bytes, c.Instances, c.LineBytes, c.Ways)).ToList()),
            Mainboard = new CliDetailsMainboard(
                data.Mainboard.Name,
                data.Mainboard.Vendor,
                data.Mainboard.Version,
                data.Mainboard.BiosVendor,
                data.Mainboard.BiosVersion,
                data.Mainboard.BiosDate,
                data.Mainboard.BootMode,
                data.Mainboard.SecureBoot,
                data.Mainboard.TpmPresent,
                data.Mainboard.TpmVersions),
            Memory = new CliDetailsMemory(
                memory.Installed,
                memory.Total,
                memory.Available,
                memory.Swap,
                memory.Modules.Select(m => new CliDetailsMemoryModule(
                    m.Slot,
                    m.Bytes,
                    m.PartNumber,
                    m.Kind,
                    m.SpeedMts,
                    m.Manufacturer,
                    m.Series,
                    m.Voltage,
                    m.MinimumVoltage,
                    m.MaximumVoltage)).ToList()),
            Graphics = data.Graphics.Select(gpu => new CliDetailsGraphics(
                gpu.Name,
                gpu.VendorId,
                gpu.DeviceId,
                gpu.Driver,
                gpu.Address,
                gpu.Model,
                gpu.Vendor,
                gpu.BoardVendor,
                gpu.BoardModel,
                gpu.ModelGroup,
                gpu.SubsystemId,
                gpu.Revision,
                gpu.ClockMhz,
                gpu.MemoryClockMhz,
                gpu.PcieCurrent,
                gpu.PcieMaximum,
                gpu.PowerWatts,
                gpu.Memory,
                gpu.Utilization)).ToList(),
            Drives = data.Drives.Select(drive => new CliDetailsDrive(
                drive.Name,
                drive.Model,
                drive.Vendor,
                drive.Bytes,
                drive.Kind,
                drive.Removable,
                drive.Connection,
                new CliDetailsDriveHealth(
                    drive.Health.Failing,
                    drive.Health.PowerOnHours,
                    drive.Health.Temperature,
                    drive.Health.UpdatedAt))).ToList(),
            Monitors = data.Monitors.Select(monitor => new CliDetailsMonitor
            {
                Connector = monitor.Connector,
                Model = monitor.Model,
                Vendor = monitor.Vendor,
                ProductId = monitor.ProductId,
                WidthMm = monitor.WidthMm,
                HeightMm = monitor.HeightMm,
                PreferredMode = monitor.PreferredMode,
                PreferredHz = monitor.PreferredHz,
                Modes = monitor.Modes,
                Active = monitor.Active,
                Number = monitor.Number,
                Primary = monitor.Primary,
                CurrentMode = monitor.CurrentMode,
                CurrentHz = monitor.CurrentHz,
                GraphicsAddress = monitor.GraphicsAddress,
                Serial = includeIdentifiers ? monitor.Serial : null,
            }).ToList(),
            Audio = data.Audio.Select(d => new CliDetailsAudio(d.Name, d.Id, d.Driver, d.Codecs)).ToList(),
            AudioSession = new CliDetailsAudioSession
            {
                Server = data.AudioSession.Server,
                Output = includeIdentifiers ? data.AudioSession.Output : null,
                Input = includeIdentifiers ? data.AudioSession.Input : null,
            },
            InputDevices = data.Inputs.Select(d => new CliDetailsInput(d.Name, d.Kind, d.Bus, d.VendorId, d.ProductId)).ToList(),
            Cameras = data.VideoDevices.Select(d => new CliDetailsCamera(d.Name, d.Device, d.Kind)).ToList(),
            Printers = new CliDetailsPrinters
            {
                Available = data.Printers.Available,
                Count = data.Printers.Names.Count,
                Names = includeIdentifiers ? data.Printers.Names : null,
            },
            Network = data.Connectivity.Devices.Select(d => BuildNetwork(d, includeIdentifiers)).ToList(),
            Bluetooth = data.Connectivity.Bluetooth.Select(a => BuildBluetooth(a, includeIdentifiers)).ToList(),
            Power = new CliDetailsPower(
                data.PowerSupply.Batteries.Select(b => new CliDetailsBattery(
                    b.Name, b.Vendor, b.Model, b.Status, b.Percent, b.Full, b.Design, b.Unit, b.Cycles, b.RemainingSeconds, b.Power)).ToList(),
                data.PowerSupply.Adapters.Select(a => new CliDetailsAdapter(a.Name, a.Online)).ToList()),
            Sensors = data.Sensors.Select(s => new CliDetailsSensor(s.Id, s.Chip, s.Label, s.Kind, s.Value, s.Kind == "temp" ? "celsius" : "rpm")).ToList(),
            Firmware = firmware is null
                ? null
                : new CliDetailsFirmware(
                    firmware.Processors.Select(p => new CliDetailsFirmwareProcessor(
                        p.Socket,
                        p.Upgrade,
                        p.Capabilities,
                        p.Characteristics,
                        ParseMeasurement(p.Voltage, " V"),
                        ParseMeasurement(p.ExternalClock, " MHz"),
                        ParseMeasurement(p.MaximumClock, " MHz"),
                        ParseMeasurement(p.ConfiguredClock, " MHz"))).ToList(),
                    firmware.Memory.Select(m => new CliDetailsFirmwareMemory(
                        m.Slot,
                        m.Bank,
                        m.Manufacturer,
                        m.PartNumber,
                        ParseMeasurement(m.Voltage, " V"),
                        ParseMeasurement(m.MinimumVoltage, " V"),
                        ParseMeasurement(m.MaximumVoltage, " V"))).ToList()),
        };

        return JsonSerializer.Serialize(report, SystemViewJsonContext.Default.CliDetailsReport);
    }

    private static CliDetailsNetwork BuildNetwork(NetworkDevice device, bool includeIdentifiers) => new()
    {
        Interface = device.Interface,
        Kind = device.Kind,
        Name = device.Name,
        Driver = device.Driver,
        State = device.State,
        SpeedMbps = device.SpeedMbps,
        Duplex = device.Duplex,
        FrequencyMhz = device.FrequencyMhz,
        Security = device.Security,
        MtuBytes = device.Mtu,
        SignalPercent = device.Signal,
        Ipv4 = BuildAddress(device.Ipv4, includeIdentifiers),
        Ipv6 = BuildAddress(device.Ipv6, includeIdentifiers),
        Mac = includeIdentifiers ? device.Mac : null,
        PermanentMac = includeIdentifiers ? device.PermanentMac : null,
        Connection = includeIdentifiers ? device.Connection : null,
        Ssid = includeIdentifiers ? device.Ssid : null,
        Bssid = includeIdentifiers ? device.Bssid : null,
    };

    private static CliDetailsNetworkAddress BuildAddress(NetworkAddress config, bool includeIdentifiers) => new()
    {
        Available = config.Available,
        Method = config.Method,
        Dhcp = config.Dhcp,
        Addresses = includeIdentifiers ? config.Addresses : null,
        Gateway = includeIdentifiers ? config.Gateway : null,
        Dns = includeIdentifiers ? config.Dns : null,
        Domains = includeIdentifiers ? config.Domains : null,
    };

    private static CliDetailsBluetoothAdapter BuildBluetooth(BluetoothAdapter adapter, bool includeIdentifiers) => new()
    {
        Id = adapter.Id,
        Powered = adapter.Powered,
        Discoverable = adapter.Discoverable,
        Pairable = adapter.Pairable,
        Version = adapter.Version,
        Driver = adapter.Driver,
        Roles = adapter.Roles,
        Devices = adapter.Devices.Select(d => new CliDetailsBluetoothDevice
        {
            Connected = d.Connected,
            Paired = d.Paired,
            RssiDbm = d.Rssi,
            Name = includeIdentifiers ? d.Name : null,
            Address = includeIdentifiers ? d.Address : null,
        }).ToList(),
        Name = includeIdentifiers ? adapter.Name : null,
        Address = includeIdentifiers ? adapter.Address : null,
    };

    private static double? ParseMeasurement(string value, string suffix)
    {
        if (!value.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var span = value.AsSpan(0, value.Length - suffix.Length);
        return double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) && number > 0
            ? number
            : null;
    }
}
