using System.Text.Json;
using SystemView.Core.Discovery;
using SystemView.Core.Json;

namespace SystemView.SmokeTests;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == PrinterDiscovery.HelperArgument)
        {
            var names = PrinterDiscovery.CupsNames();
            if (names is null)
            {
                return 1;
            }

            Console.WriteLine(JsonSerializer.Serialize(names, SystemViewJsonContext.Default.ListString));
            return 0;
        }

        var mode = args.FirstOrDefault() ?? "ui";
        return mode switch
        {
            "ui" => UiSmokeTest.Run(),
            "discovery" => DiscoverySmokeTest.Run(),
            _ => 2,
        };
    }
}
