using SystemView.Core.Discovery;
using SystemView.Core.Models;
using SystemView.Widgets;
using static SystemView.Core.I18n.I18n;

namespace SystemView.Sections;

public static class OverviewSection
{
    public static void Build(UiBuilder ui, Snapshot data)
    {
        var hero = Gtk.Box.New(Gtk.Orientation.Vertical, 10);
        var icon = Gtk.Image.NewFromIconName(Metadata.AppId);
        icon.SetPixelSize(96);
        hero.Append(icon);

        var title = Gtk.Label.New(string.IsNullOrEmpty(data.Hostname) ? "System View" : data.Hostname);
        title.AddCssClass("title-1");
        title.SetWrap(true);
        hero.Append(title);

        var subtitle = Gtk.Label.New(data.Os);
        subtitle.SetWrap(true);
        subtitle.SetJustify(Gtk.Justification.Center);
        subtitle.AddCssClass("dim-label");
        hero.Append(subtitle);
        ui.AppendBody(hero);

        var hardware = ui.Group(Translate("Hardware summary"));
        var cpu = data.Processor;
        var cpuInfo = string.Join("\n", new[]
        {
            cpu.Name,
            Translate("%{cores} cores · %{threads} threads", ("cores", UiBuilder.Count(cpu.Cores)), ("threads", UiBuilder.Count(cpu.Threads))),
        }.Where(s => !string.IsNullOrEmpty(s)));
        ui.Row(hardware, Translate("Processor"), cpuInfo, "system-view-processor-symbolic", target: "processor");

        var boardName = string.Join(" ", new[] { data.Mainboard.Vendor, data.Mainboard.Name }.Where(s => !string.IsNullOrEmpty(s)));
        ui.Row(hardware, Translate("Mainboard"), boardName, "system-view-mainboard-symbolic", target: "mainboard");

        var memoryInfo = new List<string>();
        var commonModel = Inventory.CommonMemoryModel(data.Memory);
        if (!string.IsNullOrEmpty(commonModel))
        {
            memoryInfo.Add(commonModel);
        }

        memoryInfo.Add(UiBuilder.Capacity(data.Memory.Installed, binary: true));
        var kinds = data.Memory.Modules.Select(m => m.Kind).Where(k => !string.IsNullOrEmpty(k)).Distinct(StringComparer.Ordinal).ToList();
        if (kinds.Count > 0)
        {
            memoryInfo.Add(string.Join(" / ", kinds));
        }

        ui.Row(hardware, Translate("Memory"), string.Join(" · ", memoryInfo), "system-view-memory-symbolic", target: "memory");

        var graphics = string.Join("\n", data.Graphics.Select(gpu =>
        {
            var vendor = string.IsNullOrEmpty(gpu.BoardVendor) ? gpu.Vendor : gpu.BoardVendor;
            if (vendor.StartsWith("ASUSTeK", StringComparison.Ordinal))
            {
                vendor = "ASUS";
            }

            return string.Join(" · ", string.IsNullOrEmpty(vendor) ? Translate("Unknown") : vendor, gpu.Name, UiBuilder.Capacity(gpu.Memory, binary: true));
        }));
        ui.Row(hardware, Translate("Graphics"), graphics, "system-view-graphics-symbolic", target: "graphics");

        var storage = string.Join("\n", data.Drives.Select(drive => $"{drive.Model} · {UiBuilder.Capacity(drive.Bytes)}"));
        ui.Row(hardware, Translate("Storage"), storage, "system-view-drive-symbolic", target: "drives");

        var monitors = string.Join("\n", data.Monitors.Select(monitor =>
            string.Join(" · ", new[] { monitor.Vendor, monitor.Model, monitor.PreferredMode, monitor.Connector }
                .Select(v => string.IsNullOrEmpty(v) ? Translate("Unknown") : v))));
        ui.Row(hardware, Translate("Monitors"), monitors, "system-view-display-symbolic", target: "monitors");

        var connections = data.Connectivity.Devices.Select(device =>
        {
            var lanIp = device.Kind == "ethernet"
                ? (device.Ipv4.Addresses.FirstOrDefault()?.Split('/')[0] ?? string.Empty)
                : string.Empty;
            return string.Join(" · ", new[]
            {
                UiBuilder.NetworkKind(device.Kind),
                device.Interface,
                UiBuilder.NetworkState(device.State),
                device.Ssid,
                device.SpeedMbps > 0 ? UiBuilder.LinkSpeed(device.SpeedMbps) : string.Empty,
                lanIp,
            }.Where(s => !string.IsNullOrEmpty(s)));
        }).ToList();

        foreach (var adapter in data.Connectivity.Bluetooth)
        {
            var name = !string.IsNullOrEmpty(adapter.Name) ? adapter.Name : adapter.Id;
            connections.Add(string.Join(" · ", Translate("Bluetooth"), name, UiBuilder.PowerState(adapter.Powered)));
        }

        ui.Row(hardware, Translate("Network"), connections.Count == 0 ? Translate("None") : string.Join("\n", connections), "system-view-network-symbolic", target: "network");

        var software = ui.Group(Translate("System"));
        ui.Row(software, Translate("Operating System"), data.Os, "system-view-system-symbolic", target: "system");
        ui.Row(software, Translate("Kernel"), data.Kernel, "system-view-processor-symbolic", target: "system");
        ui.Row(software, Translate("Desktop Environment"), data.Desktop, "system-view-desktop-symbolic", target: "system");
        var uptime = ui.Row(software, Translate("Uptime"), UiBuilder.UptimeText(data.Uptime), "system-view-clock-symbolic", target: "system");
        ui.Track(uptime, snapshot => UiBuilder.UptimeText(snapshot.Uptime));
    }
}
