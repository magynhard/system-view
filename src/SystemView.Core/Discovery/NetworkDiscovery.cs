using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public readonly struct NetworkValue
{
    public GLib.Variant RawVariant { get; }

    public NetworkValue(GLib.Variant value)
    {
        RawVariant = value;
    }

    public IReadOnlyList<NetworkValue> Children()
    {
        var typeString = RawVariant.GetTypeString();
        if (string.IsNullOrEmpty(typeString) || (typeString[0] != 'a' && typeString[0] != '(' && typeString[0] != '{'))
        {
            return [];
        }

        var count = (int)RawVariant.NChildren();
        var list = new List<NetworkValue>(count);
        for (var i = 0; i < count; i++)
        {
            list.Add(new NetworkValue(RawVariant.GetChildValue((nuint)i)));
        }

        return list;
    }

    public NetworkValue? this[string key]
    {
        get
        {
            if (!RawVariant.GetTypeString().StartsWith("a{", StringComparison.Ordinal))
            {
                return null;
            }

            var value = RawVariant.LookupValue(key, null);
            return value is null || value.Handle.IsInvalid ? null : new NetworkValue(value);
        }
    }

    public string AsString()
    {
        var typeString = RawVariant.GetTypeString();
        if (typeString != "s" && typeString != "o")
        {
            return string.Empty;
        }

        return RawVariant.GetString(out _);
    }

    public uint AsNumber()
    {
        return RawVariant.GetTypeString() switch
        {
            "u" => RawVariant.GetUint32(),
            "y" => RawVariant.GetByte(),
            _ => 0u,
        };
    }

    public bool? AsBoolean()
    {
        return RawVariant.GetTypeString() == "b" ? RawVariant.GetBoolean() : null;
    }

    public short? AsSigned()
    {
        return RawVariant.GetTypeString() == "n" ? RawVariant.GetInt16() : null;
    }

    public string AsBytesString()
    {
        if (RawVariant.GetTypeString() != "ay")
        {
            return string.Empty;
        }

        var children = Children();
        var bytes = new byte[children.Count];
        for (var i = 0; i < children.Count; i++)
        {
            bytes[i] = (byte)children[i].AsNumber();
        }

        var text = LinuxFiles.DecodeUtf8Scrubbed(bytes);
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            sb.Append(ch is <= '\x1f' or '\x7f' ? '\uFFFD' : ch);
        }

        return sb.ToString();
    }
}

public interface INetworkBus
{
    GLib.Variant? Call(string service, string path, string interfaceName, string method, GLib.Variant? parameters = null);

    NetworkValue? Properties(string service, string path, string interfaceName)
    {
        if (string.IsNullOrEmpty(path) || path == "/")
        {
            return null;
        }

        var parameters = GLib.Variant.NewTuple([GLib.Variant.NewString(interfaceName)]);
        var reply = Call(service, path, "org.freedesktop.DBus.Properties", "GetAll", parameters);
        if (reply is null)
        {
            return null;
        }

        var children = new NetworkValue(reply).Children();
        return children.Count > 0 ? children[0] : null;
    }
}

public sealed class SystemNetworkBus : INetworkBus
{
    private Gio.DBusConnection? _connection;
    private readonly long _deadlineTicks = Environment.TickCount64 + 5_000;

    public GLib.Variant? Call(string service, string path, string interfaceName, string method, GLib.Variant? parameters = null)
    {
        if (Environment.TickCount64 >= _deadlineTicks)
        {
            return null;
        }

        try
        {
            _connection ??= Gio.DBusConnection.Get(Gio.BusType.System);
            return _connection.CallSync(
                service,
                path,
                interfaceName,
                method,
                parameters,
                null,
                Gio.DBusCallFlags.NoAutoStart,
                400,
                null);
        }
        catch
        {
            return null;
        }
    }
}

public static partial class NetworkDiscovery
{
    public const string NmService = "org.freedesktop.NetworkManager";

    private static readonly Dictionary<int, string> BluetoothVersions = new()
    {
        [0] = "1.0b",
        [1] = "1.1",
        [2] = "1.2",
        [3] = "2.0 + EDR",
        [4] = "2.1 + EDR",
        [5] = "3.0 + HS",
        [6] = "4.0",
        [7] = "4.1",
        [8] = "4.2",
        [9] = "5.0",
        [10] = "5.1",
        [11] = "5.2",
        [12] = "5.3",
        [13] = "5.4",
        [14] = "6.0",
        [15] = "6.1",
        [16] = "6.2",
    };

    private static readonly HashSet<string> ManualIpMethods = new(StringComparer.Ordinal)
    {
        "manual",
        "disabled",
        "ignore",
        "link-local",
        "shared",
    };

    public static Connectivity Scan(LinuxFiles files, INetworkBus? bus = null)
    {
        var devices = new Dictionary<string, NetworkValue>(StringComparer.Ordinal);
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);

        var reply = bus?.Call(NmService, "/org/freedesktop/NetworkManager", NmService, "GetDevices");
        if (reply is not null)
        {
            var top = new NetworkValue(reply).Children();
            if (top.Count > 0)
            {
                foreach (var pathVal in top[0].Children())
                {
                    var pathStr = pathVal.AsString();
                    var props = bus?.Properties(NmService, pathStr, $"{NmService}.Device");
                    if (props is null)
                    {
                        continue;
                    }

                    var name = Text(props, "Interface");
                    if (!string.IsNullOrEmpty(name))
                    {
                        devices[name] = props.Value;
                        paths[name] = pathStr;
                    }
                }
            }
        }

        var interfaces = files.Children("/sys/class/net")
            .Concat(devices.Keys)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(i => i, StringComparer.Ordinal)
            .ToList();

        var network = new List<NetworkDevice>();
        foreach (var name in interfaces)
        {
            var basePath = $"/sys/class/net/{name}";
            if (name == "lo")
            {
                continue;
            }

            NetworkValue? properties = devices.TryGetValue(name, out var propVal) ? propVal : null;
            var type = Number(properties, "DeviceType");
            var wireless = type == 2 || files.Exists($"{basePath}/wireless") || files.Exists($"{basePath}/phy80211");
            if (!(wireless || type is 1u or 5u || files.Exists($"{basePath}/device")))
            {
                continue;
            }

            if (type is not (0u or 1u or 2u or 5u))
            {
                continue;
            }

            var kind = wireless ? "wifi" : (type == 5u ? "bluetooth" : "ethernet");
            NetworkValue? details = type is 1u or 2u
                ? bus?.Properties(NmService, paths.GetValueOrDefault(name) ?? string.Empty, $"{NmService}.Device.{(wireless ? "Wireless" : "Wired")}")
                : null;
            var active = bus?.Properties(NmService, Text(properties, "ActiveConnection"), $"{NmService}.Connection.Active");
            var settings = ConnectionSettings(bus, Text(active, "Connection"));
            var accessPoint = wireless
                ? bus?.Properties(NmService, Text(details, "ActiveAccessPoint"), $"{NmService}.AccessPoint")
                : null;

            var index = files.Read($"{basePath}/ifindex");
            var udev = Inventory.UdevProperties(files, $"/run/udev/data/n{index}");
            var model = udev.GetValueOrDefault("ID_MODEL_FROM_DATABASE")
                ?? (udev.GetValueOrDefault("ID_MODEL") ?? string.Empty).Replace('_', ' ');
            var vendor = udev.GetValueOrDefault("ID_VENDOR_FROM_DATABASE") ?? string.Empty;

            double speed;
            if (wireless)
            {
                speed = Number(details, "Bitrate") / 1000.0;
            }
            else
            {
                speed = long.TryParse(files.Read($"{basePath}/speed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rawSpeed)
                    ? Math.Clamp(rawSpeed, 0L, long.MaxValue)
                    : 0.0;
            }

            if (!wireless && Number(details, "Speed") > 0)
            {
                speed = Number(details, "Speed");
            }

            var state = DeviceState(Number(properties, "State"), files.Read($"{basePath}/operstate"), files.Read($"{basePath}/carrier"));
            if (state is "disconnected" or "unavailable" or "failed" || files.Read($"{basePath}/carrier") == "0")
            {
                speed = 0.0;
            }

            var mac = Text(properties, "HwAddress");
            if (string.IsNullOrEmpty(mac))
            {
                mac = Text(details, "HwAddress");
            }

            if (string.IsNullOrEmpty(mac))
            {
                mac = files.Read($"{basePath}/address");
            }

            var driver = Text(properties, "Driver");
            if (string.IsNullOrEmpty(driver))
            {
                driver = files.LinkName($"{basePath}/device/driver");
            }

            var nmMtu = Number(properties, "Mtu");
            var mtu = nmMtu > 0
                ? nmMtu
                : (uint.TryParse(files.Read($"{basePath}/mtu"), NumberStyles.None, CultureInfo.InvariantCulture, out var sysMtu) ? sysMtu : 0u);

            int? signal = accessPoint?["Strength"] is { } strength ? (int)strength.AsNumber() : null;

            network.Add(new NetworkDevice(
                Interface: name,
                Kind: kind,
                Name: string.Join(" ", new[] { vendor, model }.Where(s => !string.IsNullOrEmpty(s))),
                Driver: driver,
                Mac: mac,
                PermanentMac: Text(details, "PermHwAddress"),
                State: state,
                SpeedMbps: speed,
                Mtu: mtu,
                Duplex: wireless ? string.Empty : files.Read($"{basePath}/duplex"),
                Connection: Text(active, "Id"),
                Ipv4: IpConfig(bus, properties, settings, 4),
                Ipv6: IpConfig(bus, properties, settings, 6),
                Ssid: accessPoint?["Ssid"]?.AsBytesString() ?? string.Empty,
                Bssid: Text(accessPoint, "HwAddress"),
                Signal: signal,
                FrequencyMhz: Number(accessPoint, "Frequency"),
                Security: WifiSecurity(accessPoint)));
        }

        return new Connectivity(network, ScanBluetooth(files, bus));
    }

    private static NetworkValue? ConnectionSettings(INetworkBus? bus, string path)
    {
        if (string.IsNullOrEmpty(path) || path == "/")
        {
            return null;
        }

        var reply = bus?.Call(NmService, path, $"{NmService}.Settings.Connection", "GetSettings");
        if (reply is null)
        {
            return null;
        }

        var children = new NetworkValue(reply).Children();
        return children.Count > 0 ? children[0] : null;
    }

    private static NetworkAddress IpConfig(INetworkBus? bus, NetworkValue? device, NetworkValue? settings, int version)
    {
        var properties = bus?.Properties(NmService, Text(device, $"Ip{version}Config"), $"{NmService}.IP{version}Config");
        var method = settings?[$"ipv{version}"]?["method"]?.AsString() ?? string.Empty;

        var addresses = new List<string>();
        if (properties?["AddressData"] is { } addrData)
        {
            foreach (var entry in addrData.Children())
            {
                var address = Text(entry, "address");
                if (!string.IsNullOrEmpty(address))
                {
                    addresses.Add($"{address}/{Number(entry, "prefix")}");
                }
            }
        }

        var dns = new List<string>();
        if (properties?["NameserverData"] is { } nsData)
        {
            foreach (var entry in nsData.Children())
            {
                var address = Text(entry, "address");
                if (!string.IsNullOrEmpty(address))
                {
                    dns.Add(address);
                }
            }
        }

        if (dns.Count == 0 && version == 6 && properties?["Nameservers"] is { } nameservers)
        {
            foreach (var entry in nameservers.Children())
            {
                var bytes = entry.Children().Select(c => c.AsNumber()).ToList();
                if (bytes.Count != 16)
                {
                    continue;
                }

                var groups = new string[8];
                for (var i = 0; i < 8; i++)
                {
                    var word = (bytes[i * 2] << 8) | bytes[i * 2 + 1];
                    groups[i] = word.ToString("x", CultureInfo.InvariantCulture);
                }

                dns.Add(string.Join(":", groups));
            }
        }

        bool? dhcp = null;
        var dhcpPath = Text(device, $"Dhcp{version}Config");
        if (!string.IsNullOrEmpty(dhcpPath) && dhcpPath != "/")
        {
            dhcp = true;
        }
        else if (ManualIpMethods.Contains(method))
        {
            dhcp = false;
        }
        else if (version == 4 && method == "auto")
        {
            dhcp = true;
        }
        else if (version == 6 && method == "dhcp")
        {
            dhcp = true;
        }

        var domains = new List<string>();
        if (properties?["Domains"] is { } domVal)
        {
            domains.AddRange(domVal.Children().Select(c => c.AsString()));
        }

        if (properties?["Searches"] is { } searchVal)
        {
            domains.AddRange(searchVal.Children().Select(c => c.AsString()));
        }

        var available = properties.HasValue || (device.HasValue && Text(device, $"Ip{version}Config") == "/");
        return new NetworkAddress(
            Addresses: addresses,
            Gateway: Text(properties, "Gateway"),
            Dns: dns.Distinct(StringComparer.Ordinal).ToList(),
            Domains: domains.Distinct(StringComparer.Ordinal).ToList(),
            Method: method,
            Dhcp: dhcp,
            Available: available);
    }

    public static string DeviceState(uint state, string operstate, string carrier)
    {
        return state switch
        {
            100 => "connected",
            >= 40 and <= 90 => "connecting",
            110 => "disconnecting",
            120 => "failed",
            30 => "disconnected",
            20 => "unavailable",
            10 => "unmanaged",
            _ => operstate == "up" && carrier == "1"
                ? "connected"
                : (operstate is "down" or "lowerlayerdown" || carrier == "0" ? "disconnected" : string.Empty),
        };
    }

    private static string WifiSecurity(NetworkValue? point)
    {
        if (!point.HasValue)
        {
            return string.Empty;
        }

        var wpa = Number(point, "WpaFlags");
        var rsn = Number(point, "RsnFlags");
        var protocols = new List<string>();
        if (wpa > 0)
        {
            protocols.Add("WPA");
        }

        if ((rsn & 0x300u) != 0)
        {
            protocols.Add("WPA2");
        }

        if ((rsn & 0x2400u) != 0)
        {
            protocols.Add("WPA3");
        }

        if ((rsn & 0x1800u) != 0)
        {
            protocols.Add("OWE");
        }

        if (protocols.Count > 0)
        {
            return string.Join(" / ", protocols);
        }

        return (Number(point, "Flags") & 1u) == 0 ? "open" : "WEP";
    }

    private static IReadOnlyList<BluetoothAdapter> ScanBluetooth(LinuxFiles files, INetworkBus? bus)
    {
        var objectsReply = bus?.Call("org.bluez", "/", "org.freedesktop.DBus.ObjectManager", "GetManagedObjects");
        NetworkValue? objects = null;
        if (objectsReply is not null)
        {
            var top = new NetworkValue(objectsReply).Children();
            if (top.Count > 0)
            {
                objects = top[0];
            }
        }

        var adapters = new Dictionary<string, NetworkValue>(StringComparer.Ordinal);
        var remote = new Dictionary<string, List<BluetoothDevice>>(StringComparer.Ordinal);

        if (objects.HasValue)
        {
            foreach (var entry in objects.Value.Children())
            {
                var pair = entry.Children();
                if (pair.Count != 2)
                {
                    continue;
                }

                var path = pair[0].AsString();
                var interfaces = pair[1];
                if (interfaces["org.bluez.Adapter1"] is { } adapter)
                {
                    adapters[path] = adapter;
                }

                if (interfaces["org.bluez.Device1"] is { } device)
                {
                    var connected = device["Connected"]?.AsBoolean() == true;
                    var paired = device["Paired"]?.AsBoolean() == true;
                    if (!connected && !paired)
                    {
                        continue;
                    }

                    var adapterPath = Text(device, "Adapter");
                    if (!remote.TryGetValue(adapterPath, out var list))
                    {
                        list = [];
                        remote[adapterPath] = list;
                    }

                    var devName = Text(device, "Alias");
                    if (string.IsNullOrEmpty(devName))
                    {
                        devName = Text(device, "Name");
                    }

                    list.Add(new BluetoothDevice(devName, Text(device, "Address"), connected, paired, device["RSSI"]?.AsSigned()));
                }
            }
        }

        var ids = files.Children("/sys/class/bluetooth")
            .Where(name => HciNameRegex().IsMatch(name))
            .Concat(adapters.Keys.Select(Path.GetFileName).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        var result = new List<BluetoothAdapter>(ids.Count);
        foreach (var id in ids)
        {
            var path = adapters.Keys.FirstOrDefault(key => Path.GetFileName(key) == id) ?? string.Empty;
            NetworkValue? properties = adapters.TryGetValue(path, out var p) ? p : null;
            uint? versionCode = properties?["Version"]?.AsNumber();
            var version = versionCode.HasValue && BluetoothVersions.TryGetValue((int)versionCode.Value, out var verStr)
                ? verStr
                : string.Empty;

            var name = Text(properties, "Alias");
            if (string.IsNullOrEmpty(name))
            {
                name = Text(properties, "Name");
            }

            var address = Text(properties, "Address");
            if (string.IsNullOrEmpty(address))
            {
                address = files.Read($"/sys/class/bluetooth/{id}/address");
            }

            var roles = properties?["Roles"]?.Children().Select(c => c.AsString()).ToList() ?? [];
            var devs = remote.TryGetValue(path, out var devList)
                ? devList.OrderBy(d => d.Connected ? 0 : 1)
                    .ThenBy(d => d.Name, StringComparer.Ordinal)
                    .ThenBy(d => d.Address, StringComparer.Ordinal)
                    .ToList()
                : [];

            result.Add(new BluetoothAdapter(
                Id: id,
                Name: name,
                Address: address,
                Powered: properties?["Powered"]?.AsBoolean(),
                Discoverable: properties?["Discoverable"]?.AsBoolean(),
                Pairable: properties?["Pairable"]?.AsBoolean(),
                Version: version,
                Driver: files.LinkName($"/sys/class/bluetooth/{id}/device/driver"),
                Roles: roles,
                Devices: devs));
        }

        return result;
    }

    private static string Text(NetworkValue? value, string key) =>
        value?[key]?.AsString() ?? string.Empty;

    private static uint Number(NetworkValue? value, string key) =>
        value?[key]?.AsNumber() ?? 0u;

    [GeneratedRegex(@"^hci\d+$")]
    private static partial Regex HciNameRegex();
}
