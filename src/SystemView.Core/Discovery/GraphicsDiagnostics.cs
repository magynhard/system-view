using System.Globalization;
using System.Text.RegularExpressions;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static partial class GraphicsDiagnostics
{
    public delegate string CommandRunner(string command, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment);

    public static IReadOnlyList<GraphicsCard> Scan(IReadOnlyList<GraphicsCard> cards, CommandRunner? runner = null)
    {
        runner ??= RunCommand;
        var vulkan = ParseVulkan(runner("vulkaninfo", ["--summary"], new Dictionary<string, string>()));
        var result = new List<GraphicsCard>(cards.Count);

        foreach (var card in cards)
        {
            var sameIdCount = cards.Count(other => other.VendorId == card.VendorId && other.DeviceId == card.DeviceId);
            if (sameIdCount != 1)
            {
                result.Add(card);
                continue;
            }

            var prime = "pci-" + card.Address.Replace(':', '_').Replace('.', '_');
            var gl = ParseOpenGl(
                runner("glxinfo", ["-B"], new Dictionary<string, string> { ["DRI_PRIME"] = prime }),
                card.VendorId,
                card.DeviceId);

            var rawMatches = vulkan.Where(device =>
                device.GetValueOrDefault("vendorID") == $"0x{card.VendorId}" &&
                device.GetValueOrDefault("deviceID") == $"0x{card.DeviceId}" &&
                device.GetValueOrDefault("deviceType") != "PHYSICAL_DEVICE_TYPE_CPU").ToList();

            var seen = new List<Dictionary<string, string>>();
            var matches = new List<Dictionary<string, string>>();
            foreach (var device in rawMatches)
            {
                var uuid = device.GetValueOrDefault("deviceUUID") ?? string.Empty;
                var identifiable = UuidRegex().IsMatch(uuid) && uuid.Replace("-", string.Empty, StringComparison.Ordinal).Replace("0", string.Empty, StringComparison.Ordinal).Length > 0;
                var duplicate = identifiable && seen.Any(existing => DictEquals(existing, device));
                if (identifiable && !duplicate)
                {
                    seen.Add(device);
                }

                if (!duplicate)
                {
                    matches.Add(device);
                }
            }

            var vk = matches.Count == 1 ? matches[0] : new Dictionary<string, string>();
            var vulkanDriver = string.Join(
                " · ",
                new[] { vk.GetValueOrDefault("driverName") ?? string.Empty, vk.GetValueOrDefault("driverInfo") ?? string.Empty }
                    .Where(s => !string.IsNullOrEmpty(s)));

            result.Add(card with
            {
                OpenGl = gl.GetValueOrDefault("OpenGL core profile version string")
                    ?? gl.GetValueOrDefault("OpenGL version string")
                    ?? string.Empty,
                Glsl = gl.GetValueOrDefault("OpenGL core profile shading language version string")
                    ?? gl.GetValueOrDefault("OpenGL shading language version string")
                    ?? string.Empty,
                OpenGlEs = gl.GetValueOrDefault("OpenGL ES profile version string") ?? string.Empty,
                Renderer = gl.GetValueOrDefault("OpenGL renderer string") ?? string.Empty,
                Vulkan = vk.GetValueOrDefault("apiVersion") ?? string.Empty,
                VulkanDriver = vulkanDriver,
                VulkanDeviceType = vk.GetValueOrDefault("deviceType") ?? string.Empty,
                VulkanDriverVersion = vk.GetValueOrDefault("driverVersion") ?? string.Empty,
            });
        }

        return result;
    }

    public static Dictionary<string, string> ParseOpenGl(string text, string vendor, string device)
    {
        var lines = text.Split('\n');
        (string Key, string Id)[] ids = [("Vendor", vendor), ("Device", device)];
        foreach (var (key, id) in ids)
        {
            if (!uint.TryParse(id, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var expected))
            {
                return new Dictionary<string, string>();
            }

            var line = lines.FirstOrDefault(l => l.Trim().StartsWith($"{key}:", StringComparison.Ordinal));
            if (line is null)
            {
                return new Dictionary<string, string>();
            }

            var match = HexParenRegex().Match(line);
            if (!match.Success ||
                !uint.TryParse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var actual) ||
                actual != expected)
            {
                return new Dictionary<string, string>();
            }
        }

        if (!lines.Any(l => l.Trim() == "Accelerated: yes"))
        {
            return new Dictionary<string, string>();
        }

        return Inventory.ParseFields(text, ':');
    }

    public static IReadOnlyList<Dictionary<string, string>> ParseVulkan(string text)
    {
        var blocks = VulkanGpuSplitRegex().Split(text);
        if (blocks.Length <= 1)
        {
            return [];
        }

        return blocks.Skip(1).Select(block => Inventory.ParseFields(block, '=')).ToList();
    }

    private static bool DictEquals(Dictionary<string, string> a, Dictionary<string, string> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (var (key, value) in a)
        {
            if (!b.TryGetValue(key, out var otherValue) || otherValue != value)
            {
                return false;
            }
        }

        return true;
    }

    private static string RunCommand(string command, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment)
    {
        if (OptionalToolSimulation.Enabled)
        {
            return string.Empty;
        }

        var executable = SubprocessRunner.FindExecutable(command);
        if (executable is null)
        {
            return string.Empty;
        }

        try
        {
            var args = new List<string>(arguments.Count + 1) { executable };
            args.AddRange(arguments);
            var env = new Dictionary<string, string>(environment)
            {
                ["LC_ALL"] = "C",
                ["LANG"] = "C",
            };
            var res = SubprocessRunner.Run(args, env, timeout: TimeSpan.FromSeconds(2));
            return res.Success ? res.Stdout : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"^[0-9a-fA-F-]+$")]
    private static partial Regex UuidRegex();

    [GeneratedRegex(@"\(0x([0-9a-f]+)\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex HexParenRegex();

    [GeneratedRegex(@"^GPU\d+:\s*$", RegexOptions.Multiline)]
    private static partial Regex VulkanGpuSplitRegex();
}
