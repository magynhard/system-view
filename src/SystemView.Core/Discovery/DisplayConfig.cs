using System.Text.RegularExpressions;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static partial class DisplayConfig
{
    public const string CurrentStateType = "(ua((ssss)a(siiddada{sv})a{sv})a(iiduba(ssss)a{sv})a{sv})";

    public static GLib.Variant? Query()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
        {
            return null;
        }

        try
        {
            var connection = Gio.DBusConnection.Get(Gio.BusType.Session);
            return connection.CallSync(
                "org.gnome.Mutter.DisplayConfig",
                "/org/gnome/Mutter/DisplayConfig",
                "org.gnome.Mutter.DisplayConfig",
                "GetCurrentState",
                null,
                null,
                Gio.DBusCallFlags.NoAutoStart,
                500,
                null);
        }
        catch
        {
            return null;
        }
    }

    public static IReadOnlyList<DesktopMonitor> Parse(GLib.Variant reply)
    {
        if (reply.GetTypeString() != CurrentStateType)
        {
            return [];
        }

        var parts = new NetworkValue(reply).Children();
        if (parts.Count != 4)
        {
            return [];
        }

        var primary = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var logical in parts[2].Children())
        {
            var values = logical.Children();
            if (values.Count != 7)
            {
                continue;
            }

            var isPrimary = values[4].AsBoolean() == true;
            foreach (var spec in values[5].Children())
            {
                var key = SpecKey(spec.Children().Select(c => c.AsString()).ToList());
                primary[key] = isPrimary;
            }
        }

        var builtin = new List<NetworkValue>();
        var external = new List<NetworkValue>();
        foreach (var physical in parts[1].Children())
        {
            var values = physical.Children();
            if (values.Count != 3)
            {
                continue;
            }

            if (values[2]["is-builtin"]?.AsBoolean() == true)
            {
                builtin.Insert(0, physical);
            }
            else
            {
                external.Add(physical);
            }
        }

        var ordered = builtin.Concat(external).ToList();
        var result = new List<DesktopMonitor>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var values = ordered[i].Children();
            var spec = values[0].Children().Select(c => c.AsString()).ToList();
            if (spec.Count < 4)
            {
                continue;
            }

            NetworkValue? current = null;
            foreach (var modeEntry in values[1].Children())
            {
                var modeChildren = modeEntry.Children();
                if (modeChildren.Count > 0 && modeChildren[^1]["is-current"]?.AsBoolean() == true)
                {
                    current = modeEntry;
                    break;
                }
            }

            var dimensions = string.Empty;
            var hz = 0.0;
            if (current.HasValue)
            {
                var mode = current.Value.Children();
                if (mode.Count == 7)
                {
                    var width = GetInt32(mode[1]);
                    var height = GetInt32(mode[2]);
                    if (width > 0 && height > 0)
                    {
                        dimensions = $"{width} × {height}";
                    }
                }

                if (mode.Count > 3)
                {
                    hz = VariantFloat(mode[3]);
                }
            }

            var key = SpecKey(spec);
            result.Add(new DesktopMonitor(
                Connector: spec[0],
                Vendor: spec[1],
                Model: spec[2],
                Serial: spec[3],
                Number: i + 1,
                Primary: primary.GetValueOrDefault(key),
                Active: primary.ContainsKey(key),
                Mode: dimensions,
                Hz: hz));
        }

        return result;
    }

    public static IReadOnlyList<Models.Monitor> Enrich(IReadOnlyList<Models.Monitor> monitors, GLib.Variant? reply)
    {
        var desktop = reply is not null ? Parse(reply) : [];
        var result = new List<Models.Monitor>(monitors.Count);

        foreach (var monitor in monitors)
        {
            var candidates = desktop.Where(entry =>
                NormalizeConnector(entry.Connector) == NormalizeConnector(monitor.Connector) &&
                (string.IsNullOrEmpty(monitor.VendorCode) || string.IsNullOrEmpty(entry.Vendor) || entry.Vendor == monitor.VendorCode) &&
                (string.IsNullOrEmpty(monitor.Serial) || string.IsNullOrEmpty(entry.Serial) || entry.Serial == monitor.Serial)).ToList();

            if (candidates.Count != 1)
            {
                result.Add(monitor);
                continue;
            }

            var match = candidates[0];
            var peers = monitors.Count(other =>
                NormalizeConnector(other.Connector) == NormalizeConnector(match.Connector) &&
                (string.IsNullOrEmpty(other.Serial) || string.IsNullOrEmpty(match.Serial) || other.Serial == match.Serial));

            if (peers != 1)
            {
                result.Add(monitor);
                continue;
            }

            result.Add(monitor with
            {
                Number = match.Number,
                Primary = match.Primary,
                Active = match.Active,
                CurrentMode = match.Mode,
                CurrentHz = match.Hz,
            });
        }

        var used = result.Where(m => m.Number > 0).Select(m => m.Number).ToHashSet();
        for (var i = 0; i < result.Count; i++)
        {
            if (result[i].Number > 0)
            {
                continue;
            }

            var number = 1;
            while (used.Contains(number))
            {
                number++;
            }

            used.Add(number);
            result[i] = result[i] with { Number = number };
        }

        return result.OrderBy(m => m.Number).ToList();
    }

    public static IReadOnlyList<Models.Monitor> Enrich(IReadOnlyList<Models.Monitor> monitors) =>
        Enrich(monitors, Query());

    private static string SpecKey(IReadOnlyList<string> spec) => string.Join('\0', spec);

    private static string NormalizeConnector(string name) =>
        HdmiPrefixRegex().Replace(name, "HDMI-");

    private static int GetInt32(NetworkValue value) =>
        value.RawVariant.GetTypeString() == "i" ? value.RawVariant.GetInt32() : 0;

    private static double VariantFloat(NetworkValue value)
    {
        var variant = value.RawVariant;
        var number = variant.GetTypeString() == "d" ? variant.GetDouble() : 0.0;
        return double.IsFinite(number) && number > 0 ? number : 0.0;
    }

    [GeneratedRegex(@"^HDMI-A-")]
    private static partial Regex HdmiPrefixRegex();
}
