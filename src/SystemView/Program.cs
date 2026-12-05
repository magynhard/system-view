using System.Text.Json;
using SystemView.Core.Cli;
using SystemView.Core.Discovery;
using SystemView.Core.Json;

namespace SystemView;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == PrinterDiscovery.HelperArgument)
        {
            if (ProcessIdentity.GetEffectiveUid() == 0)
            {
                return 1;
            }

            var names = PrinterDiscovery.CupsNames();
            if (names is null)
            {
                return 1;
            }

            Console.WriteLine(JsonSerializer.Serialize(names, SystemViewJsonContext.Default.ListString));
            return 0;
        }

        if (args.Length == 0)
        {
            if (ProcessIdentity.GetEffectiveUid() == 0)
            {
                Console.Error.WriteLine("system-view: Start the graphical application without sudo. Use --details for a privileged report.");
                return 1;
            }

            return new App().Run([]);
        }

        return CliRunner.Run(
            args,
            Console.Out,
            Console.Error,
            details => CliRunner.Discover(details),
            firmwareLoader: () => FirmwareQuery.ReadAsRoot());
    }
}
