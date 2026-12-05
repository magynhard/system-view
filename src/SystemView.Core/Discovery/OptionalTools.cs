using System.Runtime.InteropServices;

namespace SystemView.Core.Discovery;

public static class OptionalTools
{
    private static readonly string[] StandardTools = ["glxinfo", "vulkaninfo", "pactl", "timeout"];

    public static IReadOnlyList<string> Missing(LinuxFiles files, Func<string, bool>? hasExecutable = null)
    {
        if (OptionalToolSimulation.Enabled)
        {
            return ["glxinfo", "vulkaninfo", "pactl", "timeout", "dmidecode", "pkexec", "libcups"];
        }

        hasExecutable ??= name => SubprocessRunner.FindExecutable(name) is not null;
        var names = StandardTools.Where(name => !hasExecutable(name)).ToList();

        if (!files.Sandboxed)
        {
            if (FirmwareQuery.Decoder() is null)
            {
                names.Add("dmidecode");
            }

            if (FirmwareQuery.Pkexec() is null)
            {
                names.Add("pkexec");
            }
        }

        if (NativeLibrary.TryLoad("libcups.so.2", out var handle))
        {
            NativeLibrary.Free(handle);
        }
        else
        {
            names.Add("libcups");
        }

        return names;
    }

    public static string? InstallCommand(LinuxFiles files, IReadOnlyList<string> missing, Func<string, bool>? hasExecutable = null)
    {
        if (files.Sandboxed)
        {
            return null;
        }

        hasExecutable ??= name => SubprocessRunner.FindExecutable(name) is not null;
        var os = Inventory.ParseFields(files.Read("/etc/os-release"), '=');
        var families = string.Join(" ", os.GetValueOrDefault("ID") ?? string.Empty, os.GetValueOrDefault("ID_LIKE") ?? string.Empty)
            .ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        string prefix;
        Dictionary<string, string> packages;

        if (families.Any(f => f is "arch" or "manjaro") && hasExecutable("pacman"))
        {
            prefix = "sudo pacman -S --needed";
            packages = new Dictionary<string, string>
            {
                ["glxinfo"] = "mesa-utils",
                ["vulkaninfo"] = "vulkan-tools",
                ["pactl"] = "libpulse",
                ["timeout"] = "coreutils",
                ["dmidecode"] = "dmidecode",
                ["pkexec"] = "polkit",
                ["libcups"] = "libcups",
            };
        }
        else if (families.Any(f => f is "debian" or "ubuntu") && hasExecutable("apt"))
        {
            prefix = "sudo apt install";
            packages = new Dictionary<string, string>
            {
                ["glxinfo"] = "mesa-utils",
                ["vulkaninfo"] = "vulkan-tools",
                ["pactl"] = "pulseaudio-utils",
                ["timeout"] = "coreutils",
                ["dmidecode"] = "dmidecode",
                ["pkexec"] = "pkexec",
                ["libcups"] = "libcups2",
            };
        }
        else if (families.Contains("fedora") && hasExecutable("dnf"))
        {
            prefix = "sudo dnf install";
            packages = new Dictionary<string, string>
            {
                ["glxinfo"] = "glx-utils",
                ["vulkaninfo"] = "vulkan-tools",
                ["pactl"] = "pulseaudio-utils",
                ["timeout"] = "coreutils",
                ["dmidecode"] = "dmidecode",
                ["pkexec"] = "polkit",
                ["libcups"] = "cups-libs",
            };
        }
        else if (families.Any(f => f is "opensuse" or "opensuse-leap" or "opensuse-tumbleweed" or "suse") && hasExecutable("zypper"))
        {
            prefix = "sudo zypper install";
            packages = new Dictionary<string, string>
            {
                ["glxinfo"] = "Mesa-demo-x",
                ["vulkaninfo"] = "vulkan-tools",
                ["pactl"] = "pulseaudio-utils",
                ["timeout"] = "coreutils",
                ["dmidecode"] = "dmidecode",
                ["pkexec"] = "polkit",
                ["libcups"] = "libcups2",
            };
        }
        else
        {
            return null;
        }

        var selected = missing
            .Where(packages.ContainsKey)
            .Select(name => packages[name])
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return selected.Count == 0 ? null : $"{prefix} {string.Join(' ', selected)}";
    }

    public static IReadOnlyList<string>? NixOsPackages(LinuxFiles files, IReadOnlyList<string> missing)
    {
        if (files.Sandboxed)
        {
            return null;
        }

        var os = Inventory.ParseFields(files.Read("/etc/os-release"), '=');
        if (os.GetValueOrDefault("ID") != "nixos")
        {
            return null;
        }

        var packages = new Dictionary<string, string>
        {
            ["glxinfo"] = "mesa-demos",
            ["vulkaninfo"] = "vulkan-tools",
            ["pactl"] = "pulseaudio",
            ["timeout"] = "coreutils",
            ["dmidecode"] = "dmidecode",
            ["libcups"] = "cups",
        };

        return missing
            .Where(packages.ContainsKey)
            .Select(name => packages[name])
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
