using System.Text.RegularExpressions;

namespace SystemView.Core.Discovery;

public static partial class DesktopEnvironment
{
    public static string Name(string current)
    {
        var components = current.ToUpperInvariant().Split([':', ';'], StringSplitOptions.None);
        if (components.Any(part => part.Contains("GNOME", StringComparison.Ordinal)))
        {
            return "GNOME";
        }

        if (components.Any(part => part == "KDE" || part.Contains("PLASMA", StringComparison.Ordinal)))
        {
            return "KDE Plasma";
        }

        if (components.Contains("XFCE"))
        {
            return "Xfce";
        }

        if (components.Any(part => part.Contains("CINNAMON", StringComparison.Ordinal)))
        {
            return "Cinnamon";
        }

        if (components.Contains("MATE"))
        {
            return "MATE";
        }

        if (components.Contains("LXQT"))
        {
            return "LXQt";
        }

        return current.Split([':', ';'], StringSplitOptions.None).FirstOrDefault() ?? string.Empty;
    }

    public static string Detect(LinuxFiles files, string? current = null)
    {
        var raw = current
            ?? Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")
            ?? Environment.GetEnvironmentVariable("XDG_SESSION_DESKTOP")
            ?? Environment.GetEnvironmentVariable("DESKTOP_SESSION")
            ?? string.Empty;

        var desktop = Name(raw);
        var version = desktop == "GNOME" ? GnomeVersion() : string.Empty;
        if (desktop == "GNOME" && string.IsNullOrEmpty(version))
        {
            var text = files.Read("/usr/share/gnome/gnome-version.xml");
            string[] tags = ["platform", "minor", "micro"];
            var parts = new List<string>(3);
            foreach (var tag in tags)
            {
                var match = Regex.Match(text, $@"<{tag}>(\d+)</{tag}>");
                if (match.Success)
                {
                    parts.Add(match.Groups[1].Value);
                }
            }

            if (parts.Count == 3)
            {
                version = string.Join(".", parts);
            }
        }

        return string.Join(" ", new[] { desktop, version }.Where(s => !string.IsNullOrEmpty(s)));
    }

    public static string GnomeVersion()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
        {
            return string.Empty;
        }

        try
        {
            var connection = Gio.DBusConnection.Get(Gio.BusType.Session);
            var parameters = GLib.Variant.NewTuple([
                GLib.Variant.NewString("org.gnome.Shell"),
                GLib.Variant.NewString("ShellVersion"),
            ]);
            var reply = connection.CallSync(
                "org.gnome.Shell",
                "/org/gnome/Shell",
                "org.freedesktop.DBus.Properties",
                "Get",
                parameters,
                null,
                Gio.DBusCallFlags.NoAutoStart,
                500,
                null);
            var printed = reply.Print(false);
            var match = ShellVersionRegex().Match(printed);
            return match.Success ? match.Groups[1].Value : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"'([0-9][A-Za-z0-9.\-]*)'")]
    private static partial Regex ShellVersionRegex();
}
