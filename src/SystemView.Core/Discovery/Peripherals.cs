using System.Globalization;
using System.Text.RegularExpressions;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static partial class Peripherals
{
    private static readonly byte[] EdidHeader = [0, 255, 255, 255, 255, 255, 255, 0];

    private static readonly Dictionary<string, string> MonitorVendors = new(StringComparer.Ordinal)
    {
        ["DEL"] = "Dell",
        ["SAM"] = "Samsung",
        ["GSM"] = "LG",
        ["ACI"] = "ASUS",
        ["AUS"] = "ASUS",
        ["ACR"] = "Acer",
        ["BNQ"] = "BenQ",
        ["PHL"] = "Philips",
        ["HWP"] = "HP",
        ["LEN"] = "Lenovo",
        ["MSI"] = "MSI",
        ["IVM"] = "iiyama",
        ["EIZ"] = "EIZO",
        ["VSC"] = "ViewSonic",
    };

    private static readonly (string Key, string Kind)[] InputKinds =
    [
        ("ID_INPUT_JOYSTICK", "gamepad"),
        ("ID_INPUT_TOUCHPAD", "touchpad"),
        ("ID_INPUT_TOUCHSCREEN", "touchscreen"),
        ("ID_INPUT_TABLET", "tablet"),
        ("ID_INPUT_KEYBOARD", "keyboard"),
        ("ID_INPUT_MOUSE", "mouse"),
    ];

    public static IReadOnlyList<Sensor> ScanSensors(LinuxFiles files)
    {
        var sensors = new List<Sensor>();
        foreach (var chip in files.Children("/sys/class/hwmon"))
        {
            var basePath = $"/sys/class/hwmon/{chip}";
            var chipName = files.Read($"{basePath}/name");
            if (string.IsNullOrEmpty(chipName))
            {
                chipName = chip;
            }

            foreach (var entry in files.Children(basePath))
            {
                var match = SensorInputRegex().Match(entry);
                if (!match.Success)
                {
                    continue;
                }

                var kind = match.Groups[1].Value;
                var number = match.Groups[2].Value;
                double? value = null;
                if (long.TryParse(files.Read($"{basePath}/{entry}"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var raw))
                {
                    value = kind == "temp" ? raw / 1000.0 : (raw >= 0 ? raw : null);
                }

                var label = files.Read($"{basePath}/{kind}{number}_label");
                sensors.Add(new Sensor($"{chip}/{kind}{number}", chipName, label, kind, value));
            }
        }

        return sensors;
    }

    public static IReadOnlyList<VideoDevice> ScanVideoDevices(LinuxFiles files)
    {
        var devices = new List<VideoDevice>();
        foreach (var entry in files.Children("/sys/class/video4linux"))
        {
            if (!VideoDeviceRegex().IsMatch(entry))
            {
                continue;
            }

            var basePath = $"/sys/class/video4linux/{entry}";
            var number = files.Read($"{basePath}/dev");
            var properties = DevNumberRegex().IsMatch(number)
                ? Inventory.UdevProperties(files, $"/run/udev/data/c{number}")
                : new Dictionary<string, string>();

            var capabilities = properties.GetValueOrDefault("ID_V4L_CAPABILITIES") ?? string.Empty;
            var capParts = capabilities.Split(':', StringSplitOptions.RemoveEmptyEntries);
            if (!string.IsNullOrEmpty(capabilities) && !capParts.Contains("capture"))
            {
                continue;
            }

            var name = files.Read($"{basePath}/name");
            if (string.IsNullOrEmpty(name))
            {
                name = properties.GetValueOrDefault("ID_V4L_PRODUCT") ?? entry;
            }

            devices.Add(new VideoDevice(name, $"/dev/{entry}", capParts.Contains("capture") ? "capture" : string.Empty));
        }

        return devices;
    }

    public static IReadOnlyList<Models.Monitor> ScanMonitors(LinuxFiles files)
    {
        var monitors = new List<Models.Monitor>();
        foreach (var entry in files.Children("/sys/class/drm"))
        {
            var match = DrmConnectorRegex().Match(entry);
            if (!match.Success)
            {
                continue;
            }

            var basePath = $"/sys/class/drm/{entry}";
            if (files.Read($"{basePath}/status") != "connected")
            {
                continue;
            }

            var card = entry[..entry.IndexOf('-')];
            var modes = files.Read($"{basePath}/modes")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrEmpty(l))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var monitor = MonitorFromEdid(
                match.Groups[1].Value,
                files.ReadBytes($"{basePath}/edid"),
                modes,
                files.Read($"{basePath}/enabled") == "enabled");

            monitors.Add(monitor with { GraphicsAddress = files.LinkName($"/sys/class/drm/{card}/device") });
        }

        return monitors;
    }

    public static Models.Monitor MonitorFromEdid(string connector, ReadOnlySpan<byte> data, IReadOnlyList<string> modes, bool active)
    {
        var valid = data.Length >= 128 && data[..8].SequenceEqual(EdidHeader);
        if (valid)
        {
            var checksum = 0;
            for (var i = 0; i < 128; i++)
            {
                checksum += data[i];
            }

            valid = checksum % 256 == 0;
        }

        var model = string.Empty;
        var vendor = string.Empty;
        var product = string.Empty;
        var vendorCode = string.Empty;
        var serial = string.Empty;
        var width = 0;
        var height = 0;
        var preferred = string.Empty;
        var hz = 0.0;

        if (valid)
        {
            var code = (data[8] << 8) | data[9];
            var chars = new char[3];
            chars[0] = (char)(((code >> 10) & 31) + 64);
            chars[1] = (char)(((code >> 5) & 31) + 64);
            chars[2] = (char)((code & 31) + 64);
            var candidateVendor = new string(chars);
            vendor = VendorCodeRegex().IsMatch(candidateVendor) ? candidateVendor : string.Empty;
            vendorCode = vendor;
            if (MonitorVendors.TryGetValue(vendor, out var friendlyVendor))
            {
                vendor = friendlyVendor;
            }

            var productInt = data[10] | (data[11] << 8);
            product = productInt.ToString("x4", CultureInfo.InvariantCulture);
            width = data[21] * 10;
            height = data[22] * 10;

            int[] offsets = [54, 72, 90, 108];
            foreach (var offset in offsets)
            {
                if (data[offset] == 0 && data[offset + 1] == 0 && data[offset + 3] == 0xfc)
                {
                    model = LinuxFiles.DecodeUtf8Scrubbed(data.Slice(offset + 5, 13)).Replace("\0", string.Empty, StringComparison.Ordinal).Trim();
                }
                else if (data[offset] == 0 && data[offset + 1] == 0 && data[offset + 3] == 0xff)
                {
                    serial = LinuxFiles.DecodeUtf8Scrubbed(data.Slice(offset + 5, 13)).Replace("\0", string.Empty, StringComparison.Ordinal).Trim();
                }
            }

            var clock = (data[54] | (data[55] << 8)) * 10_000;
            if (clock > 0)
            {
                var x = data[56] | ((data[58] & 0xf0) << 4);
                var y = data[59] | ((data[61] & 0xf0) << 4);
                var blankX = data[57] | ((data[58] & 0x0f) << 8);
                var blankY = data[60] | ((data[61] & 0x0f) << 8);
                if (x > 0 && y > 0)
                {
                    preferred = $"{x} × {y}";
                    hz = (double)clock / ((x + blankX) * (y + blankY));
                    if ((data[71] & 0x80) != 0)
                    {
                        hz *= 2.0;
                    }
                }
            }
        }

        return new Models.Monitor(
            Connector: connector,
            Model: model,
            Vendor: vendor,
            ProductId: product,
            WidthMm: width,
            HeightMm: height,
            PreferredMode: preferred,
            PreferredHz: hz,
            Modes: modes,
            Active: active,
            VendorCode: vendorCode,
            Serial: serial);
    }

    public static IReadOnlyList<AudioDevice> ScanAudioDevices(LinuxFiles files)
    {
        var devices = new List<AudioDevice>();
        using var reader = new StringReader(files.Read("/proc/asound/cards"));
        while (reader.ReadLine() is { } line)
        {
            var match = AlsaCardRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }

            var number = match.Groups[1].Value;
            var codecs = new List<string>();
            foreach (var name in files.Children($"/proc/asound/card{number}"))
            {
                if (!name.StartsWith("codec#", StringComparison.Ordinal))
                {
                    continue;
                }

                var codecLine = files.Read($"/proc/asound/card{number}/{name}")
                    .Split('\n')
                    .FirstOrDefault(l => l.StartsWith("Codec: ", StringComparison.Ordinal));
                if (codecLine is not null)
                {
                    var codec = codecLine["Codec: ".Length..].Trim();
                    if (!codecs.Contains(codec))
                    {
                        codecs.Add(codec);
                    }
                }
            }

            devices.Add(new AudioDevice(
                match.Groups[4].Value.Trim(),
                match.Groups[2].Value.Trim(),
                match.Groups[3].Value.Trim(),
                codecs));
        }

        return devices;
    }

    public static IReadOnlyList<InputDevice> ScanInputDevices(LinuxFiles files)
    {
        var blocks = BlankLineSplitRegex().Split(files.Read("/proc/bus/input/devices"));
        var keyboardInterfaces = new HashSet<(string Name, string Phys, string Bus, string Vendor, string Product)>();

        foreach (var block in blocks)
        {
            var handlersMatch = InputHandlersRegex().Match(block);
            var handlers = handlersMatch.Success
                ? handlersMatch.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                : [];
            if (!handlers.Contains("kbd"))
            {
                continue;
            }

            var nameMatch = InputNameRegex().Match(block);
            var physMatch = InputPhysRegex().Match(block);
            var idsMatch = InputIdsRegex().Match(block);
            var name = nameMatch.Success ? nameMatch.Groups[1].Value : string.Empty;
            var phys = physMatch.Success ? physMatch.Groups[1].Value.Trim() : string.Empty;
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(phys) || !idsMatch.Success)
            {
                continue;
            }

            keyboardInterfaces.Add((name, phys, idsMatch.Groups[1].Value, idsMatch.Groups[2].Value, idsMatch.Groups[3].Value));
        }

        var result = new List<InputDevice>();
        foreach (var block in blocks)
        {
            var nameMatch = InputNameRegex().Match(block);
            var handlersMatch = InputHandlersRegex().Match(block);
            var name = nameMatch.Success ? nameMatch.Groups[1].Value : string.Empty;
            var handlersText = handlersMatch.Success ? handlersMatch.Groups[1].Value : string.Empty;
            var handlerTokens = handlersText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var eventHandler = handlerTokens.FirstOrDefault(h => EventHandlerRegex().IsMatch(h));
            if (eventHandler is null)
            {
                continue;
            }

            var number = files.Read($"/sys/class/input/{eventHandler}/dev");
            var properties = DevNumberRegex().IsMatch(number)
                ? Inventory.UdevProperties(files, $"/run/udev/data/c{number}")
                : new Dictionary<string, string>();

            var kind = string.Empty;
            foreach (var (key, value) in InputKinds)
            {
                if (properties.GetValueOrDefault(key) == "1")
                {
                    kind = value;
                    break;
                }
            }

            if (string.IsNullOrEmpty(kind) && handlerTokens.Any(h => h.StartsWith("js", StringComparison.Ordinal)))
            {
                kind = "gamepad";
            }

            if (string.IsNullOrEmpty(kind) && handlerTokens.Any(h => h.StartsWith("mouse", StringComparison.Ordinal)))
            {
                kind = "mouse";
            }

            if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(name))
            {
                continue;
            }

            var idsMatch = InputIdsRegex().Match(block);
            var physMatch = InputPhysRegex().Match(block);
            var phys = physMatch.Success ? physMatch.Groups[1].Value.Trim() : string.Empty;

            if (kind == "mouse" && idsMatch.Success && !string.IsNullOrEmpty(phys) && name.EndsWith(" Mouse", StringComparison.Ordinal))
            {
                var identity = (name[..^" Mouse".Length], phys, idsMatch.Groups[1].Value, idsMatch.Groups[2].Value, idsMatch.Groups[3].Value);
                if (keyboardInterfaces.Contains(identity))
                {
                    continue;
                }
            }

            var busCode = idsMatch.Success ? idsMatch.Groups[1].Value : string.Empty;
            var bus = busCode switch
            {
                "0003" => "USB",
                "0005" => "Bluetooth",
                "0011" => "PS/2",
                _ => string.Empty,
            };

            result.Add(new InputDevice(
                Name: name,
                Kind: kind,
                Bus: bus,
                VendorId: idsMatch.Success ? idsMatch.Groups[2].Value : string.Empty,
                ProductId: idsMatch.Success ? idsMatch.Groups[3].Value : string.Empty,
                Handlers: handlersText.Trim()));
        }

        return result;
    }

    [GeneratedRegex(@"^(temp|fan)(\d+)_input$")]
    private static partial Regex SensorInputRegex();

    [GeneratedRegex(@"^video\d+$")]
    private static partial Regex VideoDeviceRegex();

    [GeneratedRegex(@"^\d+:\d+$")]
    private static partial Regex DevNumberRegex();

    [GeneratedRegex(@"^card\d+-(.+)$")]
    private static partial Regex DrmConnectorRegex();

    [GeneratedRegex(@"^[A-Z]{3}$")]
    private static partial Regex VendorCodeRegex();

    [GeneratedRegex(@"^\s*(\d+)\s+\[([^\]]+)\]:\s*(.+?)\s+-\s+(.+)$")]
    private static partial Regex AlsaCardRegex();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLineSplitRegex();

    [GeneratedRegex(@"^H: Handlers=([^\n]*)$", RegexOptions.Multiline)]
    private static partial Regex InputHandlersRegex();

    [GeneratedRegex(@"^N: Name=""([^\n]*)""$", RegexOptions.Multiline)]
    private static partial Regex InputNameRegex();

    [GeneratedRegex(@"^P: Phys=([^\n]*)$", RegexOptions.Multiline)]
    private static partial Regex InputPhysRegex();

    [GeneratedRegex(@"^I: Bus=([0-9a-f]+) Vendor=([0-9a-f]+) Product=([0-9a-f]+)", RegexOptions.Multiline)]
    private static partial Regex InputIdsRegex();

    [GeneratedRegex(@"^event\d+$")]
    private static partial Regex EventHandlerRegex();
}
