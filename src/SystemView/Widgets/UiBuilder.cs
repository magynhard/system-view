using System.Globalization;
using SystemView.Core.I18n;
using SystemView.Core.Models;
using static SystemView.Core.I18n.I18n;

namespace SystemView.Widgets;

public sealed class UiBuilder
{
    private readonly Gtk.Box _body;
    private readonly Adw.OverlaySplitView _split;
    private readonly List<Gtk.FlowBox> _twoColumnLayouts;
    private readonly List<Action<Snapshot>> _liveUpdates;
    private readonly Action<string> _navigate;
    private readonly Action<string> _openSettings;
    private readonly Func<bool> _isSettingsAvailable;

    public UiBuilder(
        Gtk.Box body,
        Adw.OverlaySplitView split,
        List<Gtk.FlowBox> twoColumnLayouts,
        List<Action<Snapshot>> liveUpdates,
        Action<string> navigate,
        Action<string> openSettings,
        Func<bool> isSettingsAvailable)
    {
        _body = body;
        _split = split;
        _twoColumnLayouts = twoColumnLayouts;
        _liveUpdates = liveUpdates;
        _navigate = navigate;
        _openSettings = openSettings;
        _isSettingsAvailable = isSettingsAvailable;
    }

    public bool IsSplitCollapsed => _split.GetCollapsed();

    public void AppendBody(Gtk.Widget widget) => _body.Append(widget);

    public void RegisterTwoColumnLayout(Gtk.FlowBox columns) => _twoColumnLayouts.Add(columns);

    public void RegisterLiveUpdate(Action<Snapshot> updater) => _liveUpdates.Add(updater);

    public void Heading(string title, string? description = null, Gtk.Widget? action = null)
    {
        var box = Gtk.Box.New(Gtk.Orientation.Vertical, 6);
        var titleRow = Gtk.Box.New(Gtk.Orientation.Horizontal, 12);
        var label = Gtk.Label.New(title);
        label.SetXalign(0.0f);
        label.SetWrap(true);
        label.SetHexpand(true);
        label.AddCssClass("title-1");
        titleRow.Append(label);
        if (action is not null)
        {
            titleRow.Append(action);
        }

        box.Append(titleRow);
        if (!string.IsNullOrEmpty(description))
        {
            var detail = Gtk.Label.New(description);
            detail.SetXalign(0.0f);
            detail.SetWrap(true);
            detail.AddCssClass("dim-label");
            box.Append(detail);
        }

        _body.Append(box);
    }

    public void DeviceHeading(string title, Gtk.Widget? action = null)
    {
        var line = Gtk.Box.New(Gtk.Orientation.Horizontal, 12);
        var label = Gtk.Label.New(title);
        label.SetXalign(0.0f);
        label.SetWrap(true);
        label.SetHexpand(true);
        label.AddCssClass("heading");
        line.Append(label);
        if (action is not null)
        {
            line.Append(action);
        }

        _body.Append(line);
    }

    public void SectionSubheading(string title)
    {
        var label = Gtk.Label.New(title);
        label.SetXalign(0.0f);
        label.SetWrap(true);
        label.AddCssClass("heading");
        _body.Append(label);
    }

    public Adw.PreferencesGroup Group(string title, Gtk.Widget? parent = null)
    {
        var widget = Adw.PreferencesGroup.New();
        widget.SetTitle(title);
        if (parent is Gtk.FlowBox)
        {
            widget.SetSizeRequest(240, -1);
        }

        widget.SetValign(Gtk.Align.Start);
        if (parent is Gtk.Box box)
        {
            box.Append(widget);
        }
        else if (parent is Gtk.FlowBox flow)
        {
            flow.Append(widget);
        }
        else
        {
            _body.Append(widget);
        }

        return widget;
    }

    public Gtk.FlowBox GroupColumns(uint maxColumns = 3)
    {
        var columns = Gtk.FlowBox.New();
        columns.SetSelectionMode(Gtk.SelectionMode.None);
        columns.SetMinChildrenPerLine(1);
        columns.SetMaxChildrenPerLine(maxColumns);
        columns.SetHomogeneous(false);
        columns.SetColumnSpacing(24);
        columns.SetRowSpacing(24);
        _body.Append(columns);
        return columns;
    }

    public Gtk.FlowBox EqualWidthColumns()
    {
        var columns = GroupColumns(2);
        columns.SetHomogeneous(true);
        columns.SetMinChildrenPerLine(_split.GetCollapsed() ? 1u : 2u);
        _twoColumnLayouts.Add(columns);
        return columns;
    }

    public Adw.ActionRow Row(
        Adw.PreferencesGroup group,
        string title,
        string value,
        string? icon = null,
        string? target = null,
        bool locked = false)
    {
        var widget = Adw.ActionRow.New();
        widget.SetUseMarkup(false);
        widget.SetTitle(title);
        widget.SetSubtitle(locked ? string.Empty : (string.IsNullOrEmpty(value) ? Translate("Unknown") : value));
        widget.SetSensitive(!locked);
        widget.SetSubtitleSelectable(true);
        if (!string.IsNullOrEmpty(icon))
        {
            widget.AddPrefix(Gtk.Image.NewFromIconName(icon));
        }

        if (!string.IsNullOrEmpty(target))
        {
            widget.SetActivatable(true);
            widget.SetFocusable(true);
            widget.SetSubtitleSelectable(false);
            var arrow = Gtk.Image.NewFromIconName("system-view-next-symbolic");
            arrow.SetValign(Gtk.Align.Center);
            widget.AddSuffix(arrow);
            var pageTarget = target;
            widget.OnActivated += (_, _) => _navigate(pageTarget);
        }

        group.Add(widget);
        return widget;
    }

    public void Track(Adw.ActionRow widget, Func<Snapshot, string> valueProvider)
    {
        _liveUpdates.Add(snapshot =>
        {
            var text = valueProvider(snapshot);
            if (string.IsNullOrEmpty(text))
            {
                text = Translate("Unknown");
            }

            if (widget.GetSubtitle() != text)
            {
                widget.SetSubtitle(text);
            }
        });
    }

    public Gtk.Button SettingsButton(string panel, string tooltip)
    {
        var button = Gtk.Button.NewFromIconName("system-view-system-symbolic");
        button.SetTooltipText(tooltip);
        button.SetValign(Gtk.Align.Center);
        button.SetVisible(_isSettingsAvailable());
        button.AddCssClass("flat");
        button.OnClicked += (_, _) => _openSettings(panel);
        return button;
    }

    public static void StyleBannerButton(Gtk.Widget widget, string cssClass)
    {
        if (widget is Gtk.Button)
        {
            widget.AddCssClass(cssClass);
        }

        var child = widget.GetFirstChild();
        while (child is not null)
        {
            StyleBannerButton(child, cssClass);
            child = child.GetNextSibling();
        }
    }

    public static string FormatRounded(double value, int digits) =>
        Math.Round(value, digits, MidpointRounding.AwayFromZero).ToString("0.0#####", CultureInfo.InvariantCulture);

    public static string Count(int value) =>
        value > 0 ? value.ToString(CultureInfo.InvariantCulture) : Translate("Unknown");

    public static string Capacity(ulong bytes, bool binary = false) =>
        bytes > 0 ? ByteFormatter.FormatBytes(bytes, binary) : Translate("Unknown");

    public static string Frequency(ulong khz)
    {
        if (khz == 0)
        {
            return Translate("Unknown");
        }

        return khz >= 1_000_000
            ? $"{FormatRounded(khz / 1_000_000.0, 2)} GHz"
            : $"{FormatRounded(khz / 1_000.0, 1)} MHz";
    }

    public static string CurrentClock(CpuClocks speed)
    {
        var current = Frequency(speed.CurrentMinKhz);
        if (speed.CurrentMaxKhz > speed.CurrentMinKhz)
        {
            current += $" – {Frequency(speed.CurrentMaxKhz)}";
        }

        return current;
    }

    public static string Enabled(bool? value) =>
        value is null ? Translate("Unknown") : (value.Value ? Translate("Yes") : Translate("No"));

    public static string PowerState(bool? value) =>
        value is null ? Translate("Unknown") : (value.Value ? Translate("Active") : Translate("Inactive"));

    public static string UptimeText(double seconds)
    {
        if (!(seconds > 0))
        {
            return Translate("Unknown");
        }

        var total = (int)seconds;
        var days = total / 86_400;
        var hours = (total % 86_400) / 3_600;
        var minutes = (total % 3_600) / 60;
        if (days > 0)
        {
            return Translate("%{days} d %{hours} h %{minutes} min", ("days", days), ("hours", hours), ("minutes", minutes));
        }

        return hours > 0
            ? Translate("%{hours} h %{minutes} min", ("hours", hours), ("minutes", minutes))
            : Translate("%{minutes} min", ("minutes", minutes));
    }

    public static string NetworkKind(string kind) => kind switch
    {
        "wifi" => Translate("Wi-Fi"),
        "bluetooth" => Translate("Bluetooth PAN"),
        _ => Translate("Ethernet (LAN)"),
    };

    public static string NetworkState(string state) => state switch
    {
        "connected" => Translate("Connected"),
        "disconnected" => Translate("Disconnected"),
        "connecting" => Translate("Connecting"),
        "disconnecting" => Translate("Disconnecting"),
        "unavailable" => Translate("Unavailable"),
        "unmanaged" => Translate("Unmanaged"),
        "failed" => Translate("Connection failed"),
        _ => Translate("Unknown"),
    };

    public static string AddressMethod(string method) => method switch
    {
        "auto" => Translate("Automatic"),
        "manual" => Translate("Manual"),
        "dhcp" => Translate("DHCP"),
        "link-local" => Translate("Link-local"),
        "shared" => Translate("Shared"),
        "disabled" => Translate("Disabled"),
        "ignore" => Translate("Ignored"),
        _ => Translate("Unknown"),
    };

    public static string LinkSpeed(double mbps)
    {
        if (!(mbps > 0))
        {
            return Translate("Unknown");
        }

        return mbps >= 1000.0
            ? $"{FormatRounded(mbps / 1000.0, 2)} Gbit/s"
            : $"{FormatRounded(mbps, 1)} Mbit/s";
    }

    public static string BatteryStatus(string status) => status switch
    {
        "Charging" => Translate("Charging"),
        "Discharging" => Translate("Discharging"),
        "Full" => Translate("Fully charged"),
        "Not charging" => Translate("Not charging"),
        _ => Translate("Unknown"),
    };

    public static string MonitorTitle(SystemView.Core.Models.Monitor monitor, int fallback = 1)
    {
        var title = Translate("Monitor %{number}", ("number", monitor.Number > 0 ? monitor.Number : fallback));
        var primary = Translate("Primary");
        return monitor.Primary == true ? $"{title} ({primary})" : title;
    }

    public static string SensorValue(Sensor sensor)
    {
        if (!sensor.Value.HasValue)
        {
            return Translate("Not reported");
        }

        return sensor.Kind == "temp"
            ? $"{FormatRounded(sensor.Value.Value, 1)} °C"
            : $"{(long)sensor.Value.Value} rpm";
    }
}
