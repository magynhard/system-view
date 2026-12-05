using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using SystemView.Core.Json;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static unsafe class PrinterDiscovery
{
    public const string HelperArgument = "--system-view-list-printers";

    [StructLayout(LayoutKind.Sequential)]
    private struct CupsDestination
    {
        public byte* Name;
        public byte* Instance;
        public int IsDefault;
        public int NumOptions;
        public void* Options;
    }

    public static Printers Scan(Func<string?>? runner = null)
    {
        runner ??= RunHelper;
        var output = runner();
        if (string.IsNullOrWhiteSpace(output))
        {
            return new Printers();
        }

        try
        {
            var names = JsonSerializer.Deserialize(output, SystemViewJsonContext.Default.ListString);
            if (names is null)
            {
                return new Printers();
            }

            return new Printers(
                Names: names.Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList(),
                Available: true);
        }
        catch (JsonException)
        {
            return new Printers();
        }
    }

    /// <summary>
    /// Runs only in the bounded helper child process, never in the GTK process.
    /// </summary>
    public static List<string>? CupsNames()
    {
        if (OptionalToolSimulation.Enabled)
        {
            return null;
        }

        if (!NativeLibrary.TryLoad("libcups.so.2", out var handle))
        {
            return null;
        }

        try
        {
            if (!NativeLibrary.TryGetExport(handle, "cupsGetDests", out var getPtr) ||
                !NativeLibrary.TryGetExport(handle, "cupsFreeDests", out var freePtr) ||
                !NativeLibrary.TryGetExport(handle, "cupsLastError", out var errPtr))
            {
                return null;
            }

            var getDests = (delegate* unmanaged[Cdecl]<CupsDestination**, int>)getPtr;
            var freeDests = (delegate* unmanaged[Cdecl]<int, CupsDestination*, void>)freePtr;
            var lastError = (delegate* unmanaged[Cdecl]<int>)errPtr;

            CupsDestination* destinations = null;
            var count = getDests(&destinations);
            try
            {
                var status = lastError();
                if (count == 0 && status >= 0x400 && status != 0x406)
                {
                    return null;
                }

                var result = new List<string>(count);
                for (var i = 0; i < count; i++)
                {
                    var dest = destinations[i];
                    if (dest.Name != null && dest.Instance == null)
                    {
                        var name = Marshal.PtrToStringUTF8((nint)dest.Name);
                        if (name is not null)
                        {
                            result.Add(name);
                        }
                    }
                }

                return result;
            }
            finally
            {
                freeDests(count, destinations);
            }
        }
        finally
        {
            NativeLibrary.Free(handle);
        }
    }

    private static string? RunHelper()
    {
        if (OptionalToolSimulation.Enabled)
        {
            return null;
        }

        var processPath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(processPath))
        {
            return null;
        }

        try
        {
            var args = new List<string>();
            if (Path.GetFileName(processPath) == "dotnet")
            {
#pragma warning disable IL3000 // Only reached when launched via `dotnet <assembly.dll>`, never in a single-file binary.
                var entry = Assembly.GetEntryAssembly()?.Location;
#pragma warning restore IL3000
                if (string.IsNullOrEmpty(entry))
                {
                    return null;
                }

                args.Add(processPath);
                args.Add(entry);
                args.Add(HelperArgument);
            }
            else
            {
                args.Add(processPath);
                args.Add(HelperArgument);
            }

            var env = new Dictionary<string, string> { ["LC_ALL"] = "C", ["LANG"] = "C" };
            var res = SubprocessRunner.Run(args, env, timeout: TimeSpan.FromSeconds(2));
            return res.Success ? res.Stdout : null;
        }
        catch
        {
            return null;
        }
    }
}
