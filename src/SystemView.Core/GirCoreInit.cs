using System.Runtime.CompilerServices;

namespace SystemView.Core;

internal static class GirCoreInit
{
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        GLib.Module.Initialize();
        GObject.Module.Initialize();
        Gio.Module.Initialize();
    }
}
