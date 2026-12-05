using SystemView.Core.Models;
using SystemView.Widgets;
using static SystemView.Core.I18n.I18n;

namespace SystemView.Sections;

public static class PeripheralSections
{
    public static void BuildMonitors(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Monitors"), action: ui.SettingsButton("display", Translate("Open display settings")));
        if (data.Monitors.Count == 0)
        {
            ui.Row(ui.Group(Translate("Monitors")), Translate("Monitor"), string.Empty);
        }

        for (var i = 0; i < data.Monitors.Count; i++)
        {
            var monitor = data.Monitors[i];
            ui.SectionSubheading(UiBuilder.MonitorTitle(monitor, i + 1));
            var columns = ui.EqualWidthColumns();

            var g1 = ui.Group(string.Empty, columns);
            ui.Row(g1, Translate("Manufacturer"), monitor.Vendor);
            ui.Row(g1, Translate("Model"), monitor.Model);
            ui.Row(g1, Translate("Product ID"), monitor.ProductId);
            ui.Row(g1, Translate("Connection"), monitor.Connector);
            ui.Row(g1, Translate("Active"), monitor.Active ? Translate("Yes") : Translate("No"));

            var g2 = ui.Group(string.Empty, columns);
            ui.Row(g2, Translate("Current resolution"), string.IsNullOrEmpty(monitor.CurrentMode) ? Translate("Not reported") : monitor.CurrentMode);
            ui.Row(g2, Translate("Current refresh rate"), monitor.CurrentHz > 0 ? $"{UiBuilder.FormatRounded(monitor.CurrentHz, 2)} Hz" : Translate("Not reported"));
            ui.Row(g2, Translate("Preferred resolution"), monitor.PreferredMode);
            ui.Row(g2, Translate("Preferred refresh rate"), monitor.PreferredHz > 0 ? $"{UiBuilder.FormatRounded(monitor.PreferredHz, 2)} Hz" : string.Empty);

            var g3 = ui.Group(string.Empty, columns);
            if (monitor.WidthMm > 0 && monitor.HeightMm > 0)
            {
                ui.Row(g3, Translate("Display size"), $"{monitor.WidthMm} × {monitor.HeightMm} mm");
                var diagonal = Math.Sqrt(monitor.WidthMm * (double)monitor.WidthMm + monitor.HeightMm * (double)monitor.HeightMm) / 25.4;
                ui.Row(g3, Translate("Diagonal"), $"{UiBuilder.FormatRounded(diagonal, 1)}″");
            }

            ui.Row(g3, Translate("Supported resolutions"), string.Join(" · ", monitor.Modes));
        }
    }

    public static void BuildAudio(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Audio"), action: ui.SettingsButton("sound", Translate("Open sound settings")));
        var session = ui.Group(Translate("Audio session"));
        ui.Row(session, Translate("Audio server"), !string.IsNullOrEmpty(data.AudioSession.Server) ? data.AudioSession.Server : Translate("Not reported"), "system-view-audio-symbolic");
        ui.Row(session, Translate("Default output"), !string.IsNullOrEmpty(data.AudioSession.Output) ? data.AudioSession.Output : Translate("Not reported"), "system-view-speakers-symbolic");
        ui.Row(session, Translate("Default input"), !string.IsNullOrEmpty(data.AudioSession.Input) ? data.AudioSession.Input : Translate("Not reported"), "system-view-microphone-symbolic");

        if (data.Audio.Count == 0)
        {
            ui.Row(ui.Group(Translate("Audio")), Translate("Audio device"), string.Empty);
        }

        foreach (var device in data.Audio)
        {
            ui.SectionSubheading(device.Name);
            var columns = ui.GroupColumns();
            var g1 = ui.Group(string.Empty, columns);
            ui.Row(g1, Translate("Name"), device.Name);
            ui.Row(g1, Translate("Device ID"), device.Id);
            var g2 = ui.Group(string.Empty, columns);
            ui.Row(g2, Translate("Driver"), device.Driver);
            ui.Row(g2, Translate("Codecs"), string.Join("\n", device.Codecs));
        }
    }

    public static void BuildVideo(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Cameras"));
        if (data.VideoDevices.Count == 0)
        {
            ui.Row(ui.Group(string.Empty), Translate("Video devices"), Translate("Not reported"));
            return;
        }

        var columns = ui.GroupColumns(2);
        foreach (var device in data.VideoDevices)
        {
            var details = ui.Group(device.Name, columns);
            ui.Row(details, Translate("Name"), device.Name);
            ui.Row(details, Translate("Device"), device.Device);
            if (device.Kind == "capture")
            {
                ui.Row(details, Translate("Type"), Translate("Video capture"));
            }
        }
    }

    public static void BuildInputs(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Input Devices"));
        if (data.Inputs.Count == 0)
        {
            ui.Row(ui.Group(Translate("Input Devices")), Translate("Input device"), string.Empty);
        }

        foreach (var device in data.Inputs)
        {
            Gtk.Widget? action = device.Kind switch
            {
                "keyboard" => ui.SettingsButton("keyboard", Translate("Open keyboard settings")),
                "mouse" or "touchpad" => ui.SettingsButton("mouse", Translate("Open mouse and touchpad settings")),
                _ => null,
            };
            ui.DeviceHeading(device.Name, action);

            var columns = ui.GroupColumns(2);
            var g1 = ui.Group(string.Empty, columns);
            var kind = device.Kind switch
            {
                "keyboard" => Translate("Keyboard"),
                "mouse" => Translate("Mouse"),
                "gamepad" => Translate("Gamepad / Joystick"),
                "touchpad" => Translate("Touchpad"),
                "touchscreen" => Translate("Touchscreen"),
                "tablet" => Translate("Graphics tablet"),
                _ => Translate("Input device"),
            };
            ui.Row(g1, Translate("Type"), kind);
            ui.Row(g1, Translate("Connection"), device.Bus);

            var g2 = ui.Group(string.Empty, columns);
            ui.Row(g2, Translate("Vendor ID"), device.VendorId);
            ui.Row(g2, Translate("Product ID"), device.ProductId);
        }
    }

    public static void BuildPrinters(UiBuilder ui, Snapshot data)
    {
        ui.Heading(Translate("Printers"), action: ui.SettingsButton("printers", Translate("Open printer settings")));
        var details = ui.Group(string.Empty);
        if (data.Printers.Names.Count == 0)
        {
            ui.Row(details, Translate("Printers"), data.Printers.Available ? Translate("None") : Translate("Unknown"));
        }
        else
        {
            foreach (var name in data.Printers.Names)
            {
                ui.Row(details, Translate("Printer"), name);
            }
        }
    }
}
