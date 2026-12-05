using System.Runtime.InteropServices;
using SystemView.Tests.Support;

namespace SystemView.SmokeTests;

public sealed class IoFixtureFiles : FixtureFiles
{
    private readonly string _cpuinfoPath;
    private int _clock = 2_800_000;
    private int _temperature = 42_500;

    public IoFixtureFiles()
    {
        _cpuinfoPath = Path.Combine(Path.GetTempPath(), $"system-view-cpuinfo-{Guid.NewGuid():N}");
        File.WriteAllText(_cpuinfoPath, Files["/proc/cpuinfo"]);
    }

    public override string Read(string path)
    {
        if (path == "/proc/cpuinfo")
        {
            return File.ReadAllText(_cpuinfoPath).Trim();
        }

        if (path == "/sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq")
        {
            return Volatile.Read(ref _clock).ToString();
        }

        if (path == "/sys/class/hwmon/hwmon0/temp1_input")
        {
            return Volatile.Read(ref _temperature).ToString();
        }

        return base.Read(path);
    }

    public void SetClock(int value) => Volatile.Write(ref _clock, value);
    public void SetTemperature(int value) => Volatile.Write(ref _temperature, value);

    public void Cleanup()
    {
        try
        {
            if (File.Exists(_cpuinfoPath))
            {
                File.Delete(_cpuinfoPath);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }
}

public static partial class SmokeHelpers
{
    [LibraryImport("libgobject-2.0.so.0", EntryPoint = "g_signal_emit_by_name", StringMarshalling = StringMarshalling.Utf8)]
    private static partial void EmitSignal(nint instance, string detailedSignal);

    public static void Click(Gtk.Button button) => EmitSignal(button.Handle.DangerousGetHandle(), "clicked");

    public static List<Gtk.Widget> Descendants(Gtk.Widget widget)
    {
        var result = new List<Gtk.Widget> { widget };
        var child = widget.GetFirstChild();
        while (child is not null)
        {
            result.AddRange(Descendants(child));
            child = child.GetNextSibling();
        }

        return result;
    }

    public static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"FAIL: {message}");
        }

        Console.WriteLine($"PASS: {message}");
    }

    public static void Screenshot(Gtk.Window window, string name)
    {
        var snapshot = Gtk.Snapshot.New();
        Gtk.WidgetPaintable.New(window).Snapshot(snapshot, window.GetWidth(), window.GetHeight());
        var node = snapshot.ToNode();
        var renderer = window.GetRenderer();
        if (node is null || renderer is null)
        {
            throw new InvalidOperationException($"Could not render screenshot '{name}' (node or renderer was null).");
        }

        var texture = renderer.RenderTexture(node, null);
        var path = Path.Combine("build", $"{name}.png");
        Directory.CreateDirectory("build");
        Check(texture.SaveToPng(path), $"screenshot {name}");
    }

    public static float BoundsY(Gtk.Widget widget, Gtk.Widget relativeTo)
    {
        widget.ComputeBounds(relativeTo, out var rect);
        return rect.GetY();
    }

    public static float BoundsWidth(Gtk.Widget widget, Gtk.Widget relativeTo)
    {
        widget.ComputeBounds(relativeTo, out var rect);
        return rect.GetWidth();
    }
}
