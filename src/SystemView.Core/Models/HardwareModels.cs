using System.Globalization;
using System.Text.Json.Serialization;

namespace SystemView.Core.Models;

public enum GraphicsModelSource
{
    Unknown,
    Driver,
    AmdDatabase,
}

public sealed record RamIdentity(
    [property: JsonPropertyName("manufacturer")] string Manufacturer = "",
    [property: JsonPropertyName("series")] string Series = "");

public sealed record CpuClocks(
    ulong MinimumKhz = 0,
    ulong MaximumKhz = 0,
    ulong BaseKhz = 0,
    ulong CurrentMinKhz = 0,
    ulong CurrentMaxKhz = 0,
    IReadOnlyList<ulong>? StepsKhz = null,
    string Driver = "",
    string Governor = "",
    bool? Boost = null)
{
    public IReadOnlyList<ulong> StepsKhz { get; init; } = StepsKhz ?? [];
}

public sealed record CpuCache(
    int Level,
    string Kind,
    ulong Bytes,
    int Instances,
    ulong LineBytes,
    int Ways);

public sealed record Processor(
    string Name = "",
    string Vendor = "",
    string Architecture = "",
    int Cores = 0,
    int Threads = 0,
    int Sockets = 0,
    string Family = "",
    string ModelId = "",
    string Stepping = "",
    CpuClocks? Clocks = null,
    IReadOnlyList<CpuCache>? Caches = null,
    IReadOnlyList<string>? Flags = null)
{
    public CpuClocks Clocks { get; init; } = Clocks ?? new CpuClocks();
    public IReadOnlyList<CpuCache> Caches { get; init; } = Caches ?? [];
    public IReadOnlyList<string> Flags { get; init; } = Flags ?? [];
}

public sealed record Mainboard(
    string Vendor = "",
    string Name = "",
    string Version = "",
    string BiosVendor = "",
    string BiosVersion = "",
    string BiosDate = "",
    string BootMode = "",
    bool? SecureBoot = null,
    bool? TpmPresent = null,
    IReadOnlyList<string>? TpmVersions = null)
{
    public IReadOnlyList<string> TpmVersions { get; init; } = TpmVersions ?? [];
}

public sealed record GraphicsCard(
    string Name,
    string VendorId,
    string DeviceId,
    string Driver,
    string Address,
    ulong Memory,
    string Model = "",
    string Vendor = "",
    string BoardVendor = "",
    string BoardModel = "",
    string ModelGroup = "",
    string SubsystemId = "",
    string Revision = "",
    GraphicsModelSource ModelSource = GraphicsModelSource.Unknown,
    ulong ClockMhz = 0,
    ulong MemoryClockMhz = 0,
    string OpenGl = "",
    string Glsl = "",
    string OpenGlEs = "",
    string Renderer = "",
    string Vulkan = "",
    string VulkanDriver = "",
    string VulkanDeviceType = "",
    string VulkanDriverVersion = "",
    string PcieCurrent = "",
    string PcieMaximum = "",
    double? Utilization = null,
    double? PowerWatts = null);

public sealed record PciNames(
    IReadOnlyDictionary<string, string> Vendors,
    IReadOnlyDictionary<string, string> Devices,
    IReadOnlyDictionary<string, string> Subsystems);

public sealed record DriveHealth(
    bool? Failing = null,
    double? Temperature = null,
    ulong? PowerOnHours = null,
    ulong? UpdatedAt = null);

public sealed record Drive(
    string Name,
    string Model,
    string Vendor,
    ulong Bytes,
    string Kind,
    bool Removable,
    string Connection = "",
    DriveHealth? Health = null)
{
    public DriveHealth Health { get; init; } = Health ?? new DriveHealth();
}

public sealed record MemoryModule(
    string Slot,
    ulong Bytes,
    string PartNumber,
    string Kind,
    ulong SpeedMts,
    double Voltage = 0.0,
    double MinimumVoltage = 0.0,
    double MaximumVoltage = 0.0,
    string Manufacturer = "",
    string Series = "");

public sealed record Memory(
    ulong Total = 0,
    ulong Available = 0,
    ulong Swap = 0,
    ulong Installed = 0,
    IReadOnlyList<MemoryModule>? Modules = null)
{
    public IReadOnlyList<MemoryModule> Modules { get; init; } = Modules ?? [];
}

public sealed record Battery(
    string Name,
    string Vendor = "",
    string Model = "",
    string Status = "",
    double? Percent = null,
    double? Full = null,
    double? Design = null,
    string Unit = "",
    ulong? Cycles = null,
    double? Power = null,
    ulong? RemainingSeconds = null);

public sealed record PowerAdapter(string Name, bool? Online = null);

public sealed record PowerSupply(
    IReadOnlyList<Battery>? Batteries = null,
    IReadOnlyList<PowerAdapter>? Adapters = null)
{
    public IReadOnlyList<Battery> Batteries { get; init; } = Batteries ?? [];
    public IReadOnlyList<PowerAdapter> Adapters { get; init; } = Adapters ?? [];
}

public sealed record RuntimeInfo(
    string Session = "",
    string Architecture = "",
    string Virtualization = "",
    string Container = "",
    string AppFormat = "");

public sealed record Monitor(
    string Connector,
    string Model,
    string Vendor,
    string ProductId,
    int WidthMm,
    int HeightMm,
    string PreferredMode,
    double PreferredHz,
    IReadOnlyList<string> Modes,
    bool Active,
    string VendorCode = "",
    string Serial = "",
    string GraphicsAddress = "",
    int Number = 0,
    bool? Primary = null,
    string CurrentMode = "",
    double CurrentHz = 0.0);

public sealed record DesktopMonitor(
    string Connector,
    string Vendor,
    string Model,
    string Serial,
    int Number,
    bool Primary,
    bool Active,
    string Mode,
    double Hz);

public sealed record AudioDevice(
    string Name,
    string Id,
    string Driver,
    IReadOnlyList<string> Codecs);

public sealed record AudioSession(
    string Server = "",
    string Output = "",
    string Input = "");

public sealed record InputDevice(
    string Name,
    string Kind,
    string Bus,
    string VendorId,
    string ProductId,
    string Handlers);

public sealed record Sensor(
    string Id,
    string Chip,
    string Label,
    string Kind,
    double? Value);

public sealed record VideoDevice(
    string Name,
    string Device,
    string Kind = "");

public sealed record Printers(
    IReadOnlyList<string>? Names = null,
    bool Available = false)
{
    public IReadOnlyList<string> Names { get; init; } = Names ?? [];
}

public sealed record NetworkAddress(
    IReadOnlyList<string>? Addresses = null,
    string Gateway = "",
    IReadOnlyList<string>? Dns = null,
    IReadOnlyList<string>? Domains = null,
    string Method = "",
    bool? Dhcp = null,
    bool Available = false)
{
    public IReadOnlyList<string> Addresses { get; init; } = Addresses ?? [];
    public IReadOnlyList<string> Dns { get; init; } = Dns ?? [];
    public IReadOnlyList<string> Domains { get; init; } = Domains ?? [];
}

public sealed record NetworkDevice(
    string Interface,
    string Kind,
    string Name = "",
    string Driver = "",
    string Mac = "",
    string PermanentMac = "",
    string State = "",
    double SpeedMbps = 0.0,
    uint Mtu = 0,
    string Duplex = "",
    string Connection = "",
    NetworkAddress? Ipv4 = null,
    NetworkAddress? Ipv6 = null,
    string Ssid = "",
    string Bssid = "",
    int? Signal = null,
    uint FrequencyMhz = 0,
    string Security = "")
{
    public NetworkAddress Ipv4 { get; init; } = Ipv4 ?? new NetworkAddress();
    public NetworkAddress Ipv6 { get; init; } = Ipv6 ?? new NetworkAddress();
}

public sealed record BluetoothDevice(
    string Name,
    string Address,
    bool Connected,
    bool Paired,
    short? Rssi = null);

public sealed record BluetoothAdapter(
    string Id,
    string Name = "",
    string Address = "",
    bool? Powered = null,
    bool? Discoverable = null,
    bool? Pairable = null,
    string Version = "",
    string Driver = "",
    IReadOnlyList<string>? Roles = null,
    IReadOnlyList<BluetoothDevice>? Devices = null)
{
    public IReadOnlyList<string> Roles { get; init; } = Roles ?? [];
    public IReadOnlyList<BluetoothDevice> Devices { get; init; } = Devices ?? [];
}

public sealed record Connectivity(
    IReadOnlyList<NetworkDevice>? Devices = null,
    IReadOnlyList<BluetoothAdapter>? Bluetooth = null)
{
    public IReadOnlyList<NetworkDevice> Devices { get; init; } = Devices ?? [];
    public IReadOnlyList<BluetoothAdapter> Bluetooth { get; init; } = Bluetooth ?? [];
}

public sealed record FirmwareProcessor(
    string Socket,
    string Voltage,
    string ExternalClock,
    string MaximumClock,
    string ConfiguredClock,
    string Upgrade,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> Characteristics);

public sealed record FirmwareMemory(
    string Slot,
    string Bank,
    string Voltage,
    string MinimumVoltage,
    string MaximumVoltage,
    string Manufacturer = "",
    string PartNumber = "");

public sealed record FirmwareDetails(
    IReadOnlyList<FirmwareProcessor> Processors,
    IReadOnlyList<FirmwareMemory> Memory);

public sealed record FirmwareResult(
    FirmwareDetails? Details = null,
    bool Cancelled = false);

public sealed record Snapshot(
    string Hostname,
    string Os,
    string Kernel,
    string Product,
    Processor Processor,
    Mainboard Mainboard,
    IReadOnlyList<GraphicsCard> Graphics,
    IReadOnlyList<Drive> Drives,
    Memory Memory,
    IReadOnlyList<Monitor>? Monitors = null,
    IReadOnlyList<AudioDevice>? Audio = null,
    IReadOnlyList<InputDevice>? Inputs = null,
    string Desktop = "",
    Connectivity? Connectivity = null,
    double Uptime = 0.0,
    PowerSupply? PowerSupply = null,
    RuntimeInfo? Runtime = null,
    AudioSession? AudioSession = null,
    IReadOnlyList<Sensor>? Sensors = null,
    IReadOnlyList<VideoDevice>? VideoDevices = null,
    Printers? Printers = null)
{
    public IReadOnlyList<Monitor> Monitors { get; init; } = Monitors ?? [];
    public IReadOnlyList<AudioDevice> Audio { get; init; } = Audio ?? [];
    public IReadOnlyList<InputDevice> Inputs { get; init; } = Inputs ?? [];
    public Connectivity Connectivity { get; init; } = Connectivity ?? new Connectivity();
    public PowerSupply PowerSupply { get; init; } = PowerSupply ?? new PowerSupply();
    public RuntimeInfo Runtime { get; init; } = Runtime ?? new RuntimeInfo();
    public AudioSession AudioSession { get; init; } = AudioSession ?? new AudioSession();
    public IReadOnlyList<Sensor> Sensors { get; init; } = Sensors ?? [];
    public IReadOnlyList<VideoDevice> VideoDevices { get; init; } = VideoDevices ?? [];
    public Printers Printers { get; init; } = Printers ?? new Printers();
}

public static class ByteFormatter
{
    private static readonly string[] BinaryUnits = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];
    private static readonly string[] DecimalUnits = ["B", "kB", "MB", "GB", "TB", "PB"];

    public static string FormatBytes(ulong bytes, bool binary = false)
    {
        double value = bytes;
        var units = binary ? BinaryUnits : DecimalUnits;
        double baseValue = binary ? 1024.0 : 1000.0;
        var index = 0;
        while (value >= baseValue && index < units.Length - 1)
        {
            value /= baseValue;
            index++;
        }

        var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        return $"{rounded.ToString("0.0", CultureInfo.InvariantCulture)} {units[index]}";
    }
}
