using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SystemView.Core.Discovery;

public static partial class DiskViewLauncher
{
    public const string DesktopId = "de.magynhard.DiskView.desktop";

    public static readonly string[] PathVariables =
    [
        "PATH",
        "LD_LIBRARY_PATH",
        "XDG_DATA_DIRS",
        "XDG_CONFIG_DIRS",
        "GI_TYPELIB_PATH",
        "GTK_PATH",
        "GIO_EXTRA_MODULES",
    ];

    public static readonly string[] AppImageVariables =
    [
        "APPDIR",
        "APPIMAGE",
        "APPIMAGE_EXTRACT_AND_RUN",
        "ARGV0",
        "OWD",
    ];

    public static readonly string[] ResourceVariables =
    [
        "GTK_DATA_PREFIX",
        "GTK_EXE_PREFIX",
        "GSETTINGS_SCHEMA_DIR",
        "GDK_PIXBUF_MODULE_FILE",
        "GDK_PIXBUF_MODULEDIR",
        "GIO_MODULE_DIR",
    ];

    [LibraryImport("libgio-2.0.so.0", EntryPoint = "g_desktop_app_info_new", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint DesktopAppInfoNew(string desktopId);

    [LibraryImport("libgio-2.0.so.0", EntryPoint = "g_desktop_app_info_get_filename")]
    private static partial nint DesktopAppInfoGetFilename(nint info);

    [LibraryImport("libgobject-2.0.so.0", EntryPoint = "g_object_unref")]
    private static partial void ObjectUnref(nint obj);

    public static string? DesktopFile(bool? sandboxed = null)
    {
        var isSandboxed = sandboxed ?? File.Exists("/.flatpak-info");
        if (isSandboxed)
        {
            return HostDesktopFile(
                Environment.GetEnvironmentVariable("HOME") ?? string.Empty,
                Environment.GetEnvironmentVariable("XDG_DATA_DIRS") ?? string.Empty);
        }

        var ptr = DesktopAppInfoNew(DesktopId);
        if (ptr == 0)
        {
            return null;
        }

        try
        {
            var filenamePtr = DesktopAppInfoGetFilename(ptr);
            return filenamePtr == 0 ? null : Marshal.PtrToStringUTF8(filenamePtr);
        }
        finally
        {
            ObjectUnref(ptr);
        }
    }

    public static string? HostDesktopFile(string home, string dataDirs, string hostRoot = "/run/host/root")
    {
        var directories = new List<string>();
        if (!string.IsNullOrEmpty(home))
        {
            directories.Add($"{home}/.local/share");
            directories.Add($"{home}/.local/share/flatpak/exports/share");
        }

        directories.AddRange(dataDirs.Split(':', StringSplitOptions.RemoveEmptyEntries));
        directories.AddRange(["/var/lib/flatpak/exports/share", "/usr/local/share", "/usr/share"]);

        foreach (var directory in directories)
        {
            if (!directory.StartsWith('/'))
            {
                continue;
            }

            var path = Path.Combine(directory, "applications", DesktopId);
            var candidate = Path.Combine(hostRoot, path.TrimStart('/'));
            if (File.Exists(candidate))
            {
                return path;
            }
        }

        return null;
    }

    public static bool IsAvailable() => DesktopFile() is not null;

    public static void Launch()
    {
        var sandboxed = File.Exists("/.flatpak-info");
        var desktop = DesktopFile(sandboxed);
        if (desktop is null)
        {
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = sandboxed ? "flatpak-spawn" : "gio",
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
        };

        if (sandboxed)
        {
            startInfo.ArgumentList.Add("--host");
            startInfo.ArgumentList.Add("gio");
        }

        startInfo.ArgumentList.Add("launch");
        startInfo.ArgumentList.Add(desktop);

        var cleanedEnv = CleanAppImageEnvironment(
            Environment.GetEnvironmentVariables()
                .Cast<System.Collections.DictionaryEntry>()
                .ToDictionary(e => e.Key.ToString() ?? string.Empty, e => e.Value?.ToString() ?? string.Empty));
        startInfo.Environment.Clear();
        foreach (var (key, value) in cleanedEnv)
        {
            startInfo.Environment[key] = value;
        }

        try
        {
            Process.Start(startInfo);
        }
        catch
        {
            // Ignore launch failures in headless/restricted environments.
        }
    }

    public static Dictionary<string, string> CleanAppImageEnvironment(IReadOnlyDictionary<string, string> environment)
    {
        var result = new Dictionary<string, string>(environment, StringComparer.Ordinal);
        if (!result.TryGetValue("APPDIR", out var appdir) || string.IsNullOrEmpty(appdir))
        {
            return result;
        }

        var prefix = appdir.TrimEnd('/');
        foreach (var name in AppImageVariables)
        {
            result.Remove(name);
        }

        foreach (var name in ResourceVariables)
        {
            if (result.TryGetValue(name, out var value) && (value == prefix || value.StartsWith($"{prefix}/", StringComparison.Ordinal)))
            {
                result.Remove(name);
            }
        }

        foreach (var name in PathVariables.Concat(["LD_PRELOAD", "LD_AUDIT"]))
        {
            if (!result.TryGetValue(name, out var value) || string.IsNullOrEmpty(value))
            {
                continue;
            }

            var isLdSplit = name.StartsWith("LD_PRELOAD", StringComparison.Ordinal) || name == "LD_AUDIT";
            var entries = isLdSplit
                ? System.Text.RegularExpressions.Regex.Split(value, @"[:\s]+")
                : value.Split(':');
            var filtered = entries
                .Where(entry => !string.IsNullOrEmpty(entry) && entry != prefix && !entry.StartsWith($"{prefix}/", StringComparison.Ordinal))
                .ToList();
            if (filtered.Count == 0)
            {
                result.Remove(name);
            }
            else
            {
                result[name] = string.Join(':', filtered);
            }
        }

        return result;
    }
}
