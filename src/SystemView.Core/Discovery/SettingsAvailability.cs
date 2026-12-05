namespace SystemView.Core.Discovery;

public static class SettingsAvailability
{
    public const string Service = "org.gnome.Settings";

    public static bool IsAvailable(Func<string, GLib.Variant?, GLib.Variant?>? query = null)
    {
        var runner = query ?? Call;
        try
        {
            var ownerParam = GLib.Variant.NewTuple([GLib.Variant.NewString(Service)]);
            var owner = runner("NameHasOwner", ownerParam);
            if (owner is not null)
            {
                var ownerChildren = new NetworkValue(owner).Children();
                if (ownerChildren.Count > 0 && ownerChildren[0].AsBoolean() == true)
                {
                    return true;
                }
            }

            var names = runner("ListActivatableNames", null);
            if (names is null)
            {
                return false;
            }

            var top = new NetworkValue(names).Children();
            return top.Count > 0 && top[0].Children().Any(name => name.AsString() == Service);
        }
        catch
        {
            return false;
        }
    }

    private static GLib.Variant? Call(string method, GLib.Variant? parameters)
    {
        try
        {
            var bus = Gio.DBusConnection.Get(Gio.BusType.Session);
            return bus.CallSync(
                "org.freedesktop.DBus",
                "/org/freedesktop/DBus",
                "org.freedesktop.DBus",
                method,
                parameters,
                null,
                Gio.DBusCallFlags.None,
                1_000,
                null);
        }
        catch
        {
            return null;
        }
    }
}
