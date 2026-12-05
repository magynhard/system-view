using System.Globalization;
using System.Text.RegularExpressions;
using SystemView.Core.Models;
using SystemView.Widgets;
using static SystemView.Core.I18n.I18n;

namespace SystemView.Sections;

public static partial class SystemSections
{
    public static void BuildSystem(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Operating System"), data.Os, action: ui.SettingsButton("system", Translate("Open system settings")));
        var columns = ui.EqualWidthColumns();
        var details = ui.Group(Translate("System"), columns);
        ui.Row(details, Translate("Operating System"), data.Os);
        ui.Row(details, Translate("Kernel"), data.Kernel);
        ui.Row(details, Translate("Desktop Environment"), data.Desktop);
        ui.Row(details, Translate("Hostname"), data.Hostname);
        var uptime = ui.Row(details, Translate("Uptime"), UiBuilder.UptimeText(data.Uptime));
        ui.Track(uptime, snapshot => UiBuilder.UptimeText(snapshot.Uptime));

        var runtime = ui.Group(Translate("Runtime environment"), columns);
        ui.Row(runtime, Translate("Session type"), data.Runtime.Session);
        ui.Row(runtime, Translate("System architecture"), data.Runtime.Architecture);
        var virtualization = data.Runtime.Virtualization == "virtual-machine"
            ? Translate("Virtual machine")
            : data.Runtime.Virtualization;
        ui.Row(runtime, Translate("Virtualization"), virtualization);
        ui.Row(runtime, Translate("Container"), data.Runtime.Container);
        ui.Row(runtime, Translate("Application format"), data.Runtime.AppFormat);
    }

    public static void BuildNetwork(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Network"), action: ui.SettingsButton("network", Translate("Open network settings")));
        if (data.Connectivity.Devices.Count == 0)
        {
            ui.Row(ui.Group(Translate("Network")), Translate("Network adapters"), Translate("None"));
        }

        foreach (var device in data.Connectivity.Devices)
        {
            var title = string.Join(" · ", new[]
            {
                UiBuilder.NetworkKind(device.Kind),
                device.Interface,
                device.Connection,
            }.Where(s => !string.IsNullOrEmpty(s)));
            ui.DeviceHeading(title);

            var columns = ui.EqualWidthColumns();
            var details = ui.Group(string.Empty, columns);
            if (!string.IsNullOrEmpty(device.Name))
            {
                ui.Row(details, Translate("Model"), device.Name);
            }

            ui.Row(details, Translate("Interface"), device.Interface);
            ui.Row(details, Translate("Status"), UiBuilder.NetworkState(device.State));
            if (!string.IsNullOrEmpty(device.Connection))
            {
                ui.Row(details, Translate("Connection profile"), device.Connection);
            }

            ui.Row(details, Translate("Link speed"), UiBuilder.LinkSpeed(device.SpeedMbps));
            if (!string.IsNullOrEmpty(device.Duplex) && device.Duplex != "unknown")
            {
                var duplex = device.Duplex == "full"
                    ? Translate("Full duplex")
                    : (device.Duplex == "half" ? Translate("Half duplex") : device.Duplex);
                ui.Row(details, Translate("Duplex"), duplex);
            }

            ui.Row(details, Translate("MAC address"), device.Mac);
            if (!string.IsNullOrEmpty(device.PermanentMac))
            {
                ui.Row(details, Translate("Permanent MAC address"), device.PermanentMac);
            }

            ui.Row(details, Translate("MTU"), device.Mtu > 0 ? $"{device.Mtu} B" : string.Empty);
            ui.Row(details, Translate("Kernel driver"), device.Driver);
            if (device.Kind == "wifi")
            {
                ui.Row(details, Translate("SSID"), device.Ssid);
                ui.Row(details, Translate("Access point (BSSID)"), device.Bssid);
                ui.Row(details, Translate("Signal strength"), device.Signal.HasValue ? $"{device.Signal.Value}%" : string.Empty);
                ui.Row(details, Translate("Frequency"), device.FrequencyMhz > 0 ? $"{device.FrequencyMhz} MHz" : string.Empty);
                ui.Row(details, Translate("Security"), device.Security == "open" ? Translate("Open network") : device.Security);
            }

            var addresses = ui.Group(string.Empty, columns);
            BuildNetworkAddresses(ui, addresses, device.Ipv4, 4);
            BuildNetworkAddresses(ui, addresses, device.Ipv6, 6);
        }
    }

    public static void BuildBluetooth(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Bluetooth"), action: ui.SettingsButton("bluetooth", Translate("Open Bluetooth settings")));
        if (data.Connectivity.Bluetooth.Count == 0)
        {
            ui.Row(ui.Group(Translate("Bluetooth")), Translate("Bluetooth adapters"), Translate("None"));
        }

        foreach (var adapter in data.Connectivity.Bluetooth)
        {
            var title = string.IsNullOrEmpty(adapter.Name) || adapter.Name == adapter.Id
                ? adapter.Id
                : $"{adapter.Id} · {adapter.Name}";
            ui.DeviceHeading(title);

            var columns = ui.EqualWidthColumns();
            var g1 = ui.Group(string.Empty, columns);
            ui.Row(g1, Translate("Name"), adapter.Name);
            ui.Row(g1, Translate("MAC address"), adapter.Address);
            if (!string.IsNullOrEmpty(adapter.Driver))
            {
                ui.Row(g1, Translate("Kernel driver"), adapter.Driver);
            }

            var g2 = ui.Group(string.Empty, columns);
            ui.Row(g2, Translate("Enabled"), UiBuilder.Enabled(adapter.Powered));
            ui.Row(g2, Translate("Bluetooth version"), adapter.Version);
            ui.Row(g2, Translate("Link speed"), Translate("Not reported"));
            ui.Row(g2, Translate("Discoverable"), UiBuilder.Enabled(adapter.Discoverable));
            ui.Row(g2, Translate("Pairable"), UiBuilder.Enabled(adapter.Pairable));
            ui.Row(g2, Translate("Connected devices"), adapter.Devices.Count(d => d.Connected).ToString(CultureInfo.InvariantCulture));

            foreach (var device in adapter.Devices)
            {
                ui.DeviceHeading(!string.IsNullOrEmpty(device.Name) ? device.Name : device.Address);
                var remote = ui.Group(string.Empty);
                ui.Row(remote, Translate("MAC address"), device.Address);
                ui.Row(remote, Translate("Connected"), UiBuilder.Enabled(device.Connected));
                ui.Row(remote, Translate("Paired"), UiBuilder.Enabled(device.Paired));
                if (device.Connected && device.Rssi.HasValue)
                {
                    ui.Row(remote, Translate("Signal strength"), $"{device.Rssi.Value} dBm");
                }
            }
        }
    }

    public static void BuildPower(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Power"), action: ui.SettingsButton("power", Translate("Open power settings")));
        var supply = data.PowerSupply;
        if (supply.Batteries.Count == 0 && supply.Adapters.Count == 0)
        {
            ui.Row(ui.Group(Translate("Power")), Translate("Power information"), Translate("Not reported"));
            return;
        }

        var columns = supply.Batteries.Count + supply.Adapters.Count > 1 ? ui.EqualWidthColumns() : null;
        foreach (var adapter in supply.Adapters)
        {
            var adapterName = adapter.Name;
            var details = ui.Group($"{Translate("Power adapter")} · {adapterName}", columns);
            var connected = ui.Row(details, Translate("Connected"), UiBuilder.Enabled(adapter.Online));
            ui.Track(connected, snapshot => UiBuilder.Enabled(snapshot.PowerSupply.Adapters.FirstOrDefault(a => a.Name == adapterName)?.Online));
        }

        foreach (var battery in supply.Batteries)
        {
            var batteryName = battery.Name;
            var details = ui.Group($"{Translate("Battery")} · {batteryName}", columns);
            if (!string.IsNullOrEmpty(battery.Vendor))
            {
                ui.Row(details, Translate("Manufacturer"), battery.Vendor);
            }

            if (!string.IsNullOrEmpty(battery.Model))
            {
                ui.Row(details, Translate("Model"), battery.Model);
            }

            var status = ui.Row(details, Translate("Status"), UiBuilder.BatteryStatus(battery.Status));
            ui.Track(status, snapshot => UiBuilder.BatteryStatus(snapshot.PowerSupply.Batteries.FirstOrDefault(b => b.Name == batteryName)?.Status ?? string.Empty));

            var charge = ui.Row(details, Translate("Charge"), battery.Percent.HasValue ? $"{UiBuilder.FormatRounded(battery.Percent.Value, 1)} %" : Translate("Not reported"));
            ui.Track(charge, snapshot =>
            {
                var p = snapshot.PowerSupply.Batteries.FirstOrDefault(b => b.Name == batteryName)?.Percent;
                return p.HasValue ? $"{UiBuilder.FormatRounded(p.Value, 1)} %" : Translate("Not reported");
            });

            ui.Row(details, Translate("Full charge capacity"), battery.Full.HasValue ? $"{UiBuilder.FormatRounded(battery.Full.Value, 2)} {battery.Unit}" : Translate("Not reported"));
            ui.Row(details, Translate("Design capacity"), battery.Design.HasValue ? $"{UiBuilder.FormatRounded(battery.Design.Value, 2)} {battery.Unit}" : Translate("Not reported"));

            var health = battery.Full.HasValue && battery.Design is > 0
                ? $"{UiBuilder.FormatRounded(battery.Full.Value / battery.Design.Value * 100.0, 1)} %"
                : Translate("Not reported");
            ui.Row(details, Translate("Battery health"), health);
            ui.Row(details, Translate("Charge cycles"), battery.Cycles?.ToString(CultureInfo.InvariantCulture) ?? Translate("Not reported"));

            var watts = ui.Row(details, Translate("Battery power"), battery.Power.HasValue ? $"{UiBuilder.FormatRounded(battery.Power.Value, 2)} W" : Translate("Not reported"));
            ui.Track(watts, snapshot =>
            {
                var w = snapshot.PowerSupply.Batteries.FirstOrDefault(b => b.Name == batteryName)?.Power;
                return w.HasValue ? $"{UiBuilder.FormatRounded(w.Value, 2)} W" : Translate("Not reported");
            });

            var remaining = battery.RemainingSeconds.HasValue
                ? (battery.RemainingSeconds.Value == 0 ? Translate("0 min") : UiBuilder.UptimeText(battery.RemainingSeconds.Value))
                : Translate("Not reported");
            var label = battery.Status == "Charging" ? Translate("Estimated time to full") : Translate("Estimated time remaining");
            var remainingRow = ui.Row(details, label, remaining);
            ui.RegisterLiveUpdate(snapshot =>
            {
                var item = snapshot.PowerSupply.Batteries.FirstOrDefault(b => b.Name == batteryName);
                remainingRow.SetTitle(item?.Status == "Charging" ? Translate("Estimated time to full") : Translate("Estimated time remaining"));
                remainingRow.SetSubtitle(item?.RemainingSeconds.HasValue == true
                    ? (item.RemainingSeconds.Value == 0 ? Translate("0 min") : UiBuilder.UptimeText(item.RemainingSeconds.Value))
                    : Translate("Not reported"));
            });
        }
    }

    public static void BuildSensors(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Sensors"));
        if (data.Sensors.Count == 0)
        {
            ui.Row(ui.Group(Translate("Sensors")), Translate("Sensor readings"), Translate("Not reported"));
            return;
        }

        var chips = data.Sensors.GroupBy(s => s.Id.Split('/')[0]).ToList();
        var columns = chips.Count > 1 ? ui.EqualWidthColumns() : null;
        foreach (var group in chips)
        {
            var items = group.ToList();
            var details = ui.Group(items[0].Chip, columns);
            foreach (var sensor in items)
            {
                var sensorId = sensor.Id;
                var number = NonDigitRegex().Replace(sensorId.Split('/')[^1], string.Empty);
                var label = !string.IsNullOrEmpty(sensor.Label)
                    ? sensor.Label
                    : (sensor.Kind == "temp"
                        ? Translate("Temperature %{number}", ("number", number))
                        : Translate("Fan %{number}", ("number", number)));
                var reading = ui.Row(details, label, UiBuilder.SensorValue(sensor));
                ui.Track(reading, snapshot =>
                {
                    var current = snapshot.Sensors.FirstOrDefault(s => s.Id == sensorId);
                    return current is not null ? UiBuilder.SensorValue(current) : Translate("Not reported");
                });
            }
        }
    }

    private static void BuildNetworkAddresses(UiBuilder ui, Adw.PreferencesGroup details, NetworkAddress config, int version)
    {
        var missing = config.Available ? Translate("None") : Translate("Unknown");
        var prefix = $"IPv{version} · ";
        ui.Row(details, prefix + Translate("IP addresses"), config.Addresses.Count == 0 ? missing : string.Join("\n", config.Addresses));
        ui.Row(details, prefix + Translate("Address configuration"), UiBuilder.AddressMethod(config.Method));
        ui.Row(details, prefix + Translate("DHCP"), UiBuilder.Enabled(config.Dhcp));
        ui.Row(details, prefix + Translate("Gateway"), string.IsNullOrEmpty(config.Gateway) ? missing : config.Gateway);
        ui.Row(details, prefix + Translate("DNS servers"), config.Dns.Count == 0 ? missing : string.Join("\n", config.Dns));
        if (config.Domains.Count > 0)
        {
            ui.Row(details, prefix + Translate("Search domains"), string.Join("\n", config.Domains));
        }
    }

    [GeneratedRegex(@"\D")]
    private static partial Regex NonDigitRegex();
}
