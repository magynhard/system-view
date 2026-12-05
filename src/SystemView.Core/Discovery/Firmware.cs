using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static partial class ProcessIdentity
{
    [LibraryImport("libc", EntryPoint = "geteuid")]
    public static partial uint GetEffectiveUid();
}

public static partial class Firmware
{
    private static readonly HashSet<string> UnknownValues = new(StringComparer.Ordinal)
    {
        "Unknown",
        "Not Provided",
        "Not Specified",
    };

    public static FirmwareDetails Parse(string text)
    {
        var processors = new List<FirmwareProcessor>();
        var memory = new List<FirmwareMemory>();

        foreach (var block in HandleSplitRegex().Split(text))
        {
            var typeMatch = DmiTypeRegex().Match(block);
            if (!typeMatch.Success)
            {
                continue;
            }

            var type = typeMatch.Groups[1].Value;
            if (type != "4" && type != "17")
            {
                continue;
            }

            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            var lists = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var currentList = string.Empty;

            using var reader = new StringReader(block);
            while (reader.ReadLine() is { } line)
            {
                if (line.StartsWith("\t\t", StringComparison.Ordinal) && !string.IsNullOrEmpty(currentList))
                {
                    if (!lists.TryGetValue(currentList, out var items))
                    {
                        items = [];
                        lists[currentList] = items;
                    }

                    items.Add(line.Trim());
                }
                else if (line.StartsWith('\t'))
                {
                    var trimmed = line.Trim();
                    var sep = trimmed.IndexOf(':');
                    if (sep < 0)
                    {
                        continue;
                    }

                    var key = trimmed[..sep];
                    var value = trimmed[(sep + 1)..].Trim();
                    fields[key] = UnknownValues.Contains(value) ? string.Empty : value;
                    currentList = string.IsNullOrEmpty(value) ? key : string.Empty;
                }
            }

            if (type == "4")
            {
                processors.Add(new FirmwareProcessor(
                    Socket: fields.GetValueOrDefault("Socket Designation") ?? string.Empty,
                    Voltage: fields.GetValueOrDefault("Voltage") ?? string.Empty,
                    ExternalClock: fields.GetValueOrDefault("External Clock") ?? string.Empty,
                    MaximumClock: fields.GetValueOrDefault("Max Speed") ?? string.Empty,
                    ConfiguredClock: fields.GetValueOrDefault("Current Speed") ?? string.Empty,
                    Upgrade: fields.GetValueOrDefault("Upgrade") ?? string.Empty,
                    Capabilities: lists.GetValueOrDefault("Flags") ?? [],
                    Characteristics: lists.GetValueOrDefault("Characteristics") ?? []));
            }
            else if (fields.GetValueOrDefault("Size") != "No Module Installed")
            {
                memory.Add(new FirmwareMemory(
                    Slot: fields.GetValueOrDefault("Locator") ?? string.Empty,
                    Bank: fields.GetValueOrDefault("Bank Locator") ?? string.Empty,
                    Voltage: fields.GetValueOrDefault("Configured Voltage") ?? string.Empty,
                    MinimumVoltage: fields.GetValueOrDefault("Minimum Voltage") ?? string.Empty,
                    MaximumVoltage: fields.GetValueOrDefault("Maximum Voltage") ?? string.Empty,
                    Manufacturer: fields.GetValueOrDefault("Manufacturer") ?? string.Empty,
                    PartNumber: fields.GetValueOrDefault("Part Number") ?? string.Empty));
            }
        }

        return new FirmwareDetails(processors, memory);
    }

    [GeneratedRegex(@"\n(?=Handle )")]
    private static partial Regex HandleSplitRegex();

    [GeneratedRegex(@"DMI type (\d+),")]
    private static partial Regex DmiTypeRegex();
}

/// <summary>
/// The UI stays unprivileged. Only the fixed read-only dmidecode invocation is
/// authorized through the desktop polkit agent; no shell or user arguments.
/// </summary>
public sealed class FirmwareQuery
{
    public static readonly string[] DmiArguments = ["--type", "4,17"];

    private static readonly string[] DecoderPaths =
    [
        "/usr/sbin/dmidecode",
        "/usr/bin/dmidecode",
        "/sbin/dmidecode",
        "/run/current-system/sw/bin/dmidecode",
        "/run/current-system/sw/sbin/dmidecode",
    ];

    private static readonly string[] PkexecPaths =
    [
        "/usr/bin/pkexec",
        "/run/wrappers/bin/pkexec",
    ];

    private readonly object _lock = new();
    private CancellationTokenSource _cts = new();
    private bool _cancelled;

    public static string? Decoder(bool? sandboxed = null)
    {
        if (OptionalToolSimulation.Enabled)
        {
            return null;
        }

        var isSandboxed = sandboxed ?? File.Exists("/.flatpak-info");
        return DecoderPaths.FirstOrDefault(path => IsExecutable(path, isSandboxed));
    }

    public static string? Pkexec(bool? sandboxed = null)
    {
        if (OptionalToolSimulation.Enabled)
        {
            return null;
        }

        var isSandboxed = sandboxed ?? File.Exists("/.flatpak-info");
        return PkexecPaths.FirstOrDefault(path => IsExecutable(path, isSandboxed));
    }

    private static bool IsExecutable(string path, bool sandboxed)
    {
        var candidate = sandboxed ? $"/run/host/root{path}" : path;
        return SubprocessRunner.IsExecutableFile(candidate);
    }

    public static IReadOnlyList<string> Command(string pkexec, string decoder, bool sandboxed)
    {
        var args = new List<string>();
        if (sandboxed)
        {
            args.AddRange(["flatpak-spawn", "--host", "--watch-bus", "--env=LC_ALL=C", "--env=LANG=C"]);
        }

        args.Add(pkexec);
        args.Add("--disable-internal-agent");
        args.Add(decoder);
        args.AddRange(DmiArguments);
        return args;
    }

    public static FirmwareDetails? ReadAsRoot(
        uint? effectiveUid = null,
        bool? sandboxed = null,
        Func<string?>? reader = null)
    {
        var uid = effectiveUid ?? ProcessIdentity.GetEffectiveUid();
        var isSandboxed = sandboxed ?? File.Exists("/.flatpak-info");
        if (uid != 0 || isSandboxed)
        {
            return null;
        }

        try
        {
            var output = (reader ?? ReadRootOutput)();
            if (string.IsNullOrEmpty(output))
            {
                return null;
            }

            var details = Firmware.Parse(output);
            return details.Processors.Count == 0 && details.Memory.Count == 0 ? null : details;
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadRootOutput()
    {
        var decoder = Decoder(sandboxed: false);
        if (decoder is null)
        {
            return null;
        }

        // Prefer the kernel's sysfs DMI tables; never fall back to raw physical memory.
        var args = new List<string> { decoder, "--dev-mem", "/dev/null" };
        args.AddRange(DmiArguments);
        var env = new Dictionary<string, string> { ["LC_ALL"] = "C", ["LANG"] = "C" };
        var res = SubprocessRunner.Run(args, env, timeout: TimeSpan.FromSeconds(3));
        return res.Success ? res.Stdout : null;
    }

    public static bool IsAvailable()
    {
        var sandboxed = File.Exists("/.flatpak-info");
        return (!sandboxed || SubprocessRunner.FindExecutable("flatpak-spawn") is not null)
            && Pkexec(sandboxed) is not null
            && Decoder(sandboxed) is not null;
    }

    public FirmwareResult Run()
    {
        var sandboxed = File.Exists("/.flatpak-info");
        var decoder = Decoder(sandboxed);
        var pkexec = Pkexec(sandboxed);
        if (decoder is null || pkexec is null || !IsAvailable())
        {
            return new FirmwareResult();
        }

        CancellationToken token;
        lock (_lock)
        {
            if (_cancelled)
            {
                return new FirmwareResult(Cancelled: true);
            }

            token = _cts.Token;
        }

        try
        {
            var env = new Dictionary<string, string> { ["LC_ALL"] = "C", ["LANG"] = "C" };
            var res = SubprocessRunner.Run(Command(pkexec, decoder, sandboxed), env, cancellationToken: token);
            lock (_lock)
            {
                if (_cancelled || res.ExitStatus == 126)
                {
                    return new FirmwareResult(Cancelled: true);
                }
            }

            if (!res.Success)
            {
                return new FirmwareResult();
            }

            var details = Firmware.Parse(res.Stdout);
            return details.Processors.Count == 0 && details.Memory.Count == 0
                ? new FirmwareResult()
                : new FirmwareResult(Details: details);
        }
        catch (OperationCanceledException)
        {
            return new FirmwareResult(Cancelled: true);
        }
        catch
        {
            lock (_lock)
            {
                return new FirmwareResult(Cancelled: _cancelled);
            }
        }
    }

    public void Cancel()
    {
        lock (_lock)
        {
            _cancelled = true;
            try
            {
                _cts.Cancel();
            }
            catch
            {
                // Ignore already disposed CTS.
            }
        }
    }
}
