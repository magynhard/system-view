using System.Text.Json;
using SystemView.Core.Json;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static class AudioSessionDiscovery
{
    public static AudioSession Scan(Func<IReadOnlyList<string>, string>? runner = null)
    {
        runner ??= RunCommand;
        try
        {
            var infoJson = runner(["info"]);
            if (string.IsNullOrWhiteSpace(infoJson))
            {
                return new AudioSession();
            }

            var info = JsonSerializer.Deserialize(infoJson, SystemViewJsonContext.Default.PactlInfoDto);
            if (info is null)
            {
                return new AudioSession();
            }

            var output = info.DefaultSinkName ?? string.Empty;
            var input = info.DefaultSourceName ?? string.Empty;

            return new AudioSession(
                Server: info.ServerName ?? string.Empty,
                Output: string.IsNullOrEmpty(output) ? string.Empty : Description(runner(["list", "sinks"]), output),
                Input: string.IsNullOrEmpty(input) ? string.Empty : Description(runner(["list", "sources"]), input));
        }
        catch (JsonException)
        {
            return new AudioSession();
        }
    }

    public static string Description(string text, string name)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return name;
            }

            var devices = JsonSerializer.Deserialize(text, SystemViewJsonContext.Default.ListPactlDeviceDto);
            var device = devices?.FirstOrDefault(item => item.Name == name);
            return !string.IsNullOrWhiteSpace(device?.Description) ? device.Description : name;
        }
        catch (JsonException)
        {
            return name;
        }
    }

    private static string RunCommand(IReadOnlyList<string> arguments)
    {
        if (OptionalToolSimulation.Enabled)
        {
            return string.Empty;
        }

        var executable = SubprocessRunner.FindExecutable("pactl");
        if (executable is null)
        {
            return string.Empty;
        }

        try
        {
            var args = new List<string>(arguments.Count + 2) { executable, "--format=json" };
            args.AddRange(arguments);
            var env = new Dictionary<string, string> { ["LC_ALL"] = "C", ["LANG"] = "C" };
            var res = SubprocessRunner.Run(args, env, timeout: TimeSpan.FromSeconds(2));
            return res.Success ? res.Stdout : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
