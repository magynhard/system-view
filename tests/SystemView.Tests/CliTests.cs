using System.Text.Json;
using SystemView.Core;
using SystemView.Core.Cli;
using SystemView.Core.Discovery;
using SystemView.Core.Models;
using SystemView.Core.Updater;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class CliTests
{
    private static Snapshot CliSnapshot()
    {
        var data = Inventory.Scan(new FixtureFiles(), connectivity: new Connectivity());
        var address = new NetworkAddress(["192.0.2.10/24"], "192.0.2.1", ["192.0.2.53"], ["private.example"], Available: true);
        var network = new NetworkDevice("wlan0", "wifi", Name: "Example Wireless Card", Ipv4: address,
            Mac: "02:00:00:00:00:01", PermanentMac: "02:00:00:00:00:02",
            Connection: "My Profile", Ssid: "My Wi-Fi", Bssid: "02:00:00:00:00:03");
        var device = new BluetoothDevice("My Phone", "02:00:00:00:00:04", Connected: true, Paired: true);
        var adapter = new BluetoothAdapter("hci0", Name: "My Bluetooth", Address: "02:00:00:00:00:05", Devices: [device]);
        return data with
        {
            Hostname = "private-host",
            Monitors = [data.Monitors[0] with { Serial = "SERIAL-123" }],
            Connectivity = new Connectivity([network], [adapter]),
            AudioSession = new AudioSession("PipeWire", "My Speakers", "My Microphone"),
            Printers = new Printers(["My_Printer"], Available: true),
        };
    }

    private static (int Status, string Output, string Error) InvokeCli(
        IReadOnlyList<string> args,
        Func<bool, Snapshot> scan,
        Func<FirmwareDetails?>? firmwareLoader = null,
        Func<UpdateCheckResult>? updateChecker = null,
        Func<UpdateReleaseInfo, string, Action<UpdateProgress>, string>? updateInstaller = null)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var status = CliRunner.Run(args, output, error, scan, firmwareLoader, updateChecker, updateInstaller);
        return (status, output.ToString(), error.ToString());
    }

    [Fact]
    public void PrintsVersionAndHelpWithoutRunningDiscovery()
    {
        var ver = InvokeCli(["--version"], _ => throw new InvalidOperationException("unexpected scan"));
        Assert.Equal(0, ver.Status);
        Assert.Equal($"{VersionInfo.Version}\n", ver.Output);
        Assert.Empty(ver.Error);

        var help = InvokeCli(["--help"], _ => throw new InvalidOperationException("unexpected scan"));
        Assert.Equal(0, help.Status);
        Assert.Empty(help.Error);
        foreach (var flag in new[] { "--help", "--version", "--summary", "--details", "--format=text|json", "--include-identifiers", "--check-update", "--self-update", "--yes" })
        {
            Assert.Contains(flag, help.Output);
        }

        Assert.DoesNotContain(PrinterDiscovery.HelperArgument, help.Output);
    }

    [Fact]
    public void RejectsInvalidOptionsBeforeDiscovery()
    {
        string[][] invalidCases =
        [
            ["--all"],
            ["--format=json"],
            ["--include-identifiers"],
            ["--summary", "--details"],
            ["--summary", "--include-identifiers"],
            ["--details", "--format=yaml"],
            ["--details", "--format=text", "--format=json"],
            ["--summary", "cpu"],
            ["--help", "--version"],
        ];

        foreach (var args in invalidCases)
        {
            var res = InvokeCli(args, _ => throw new InvalidOperationException("unexpected scan"));
            Assert.Equal(2, res.Status);
            Assert.Empty(res.Output);
            Assert.Contains("Try 'system-view --help'", res.Error);
        }
    }

    [Fact]
    public void ReportsDiscoveryErrorsOnStderr()
    {
        var res = InvokeCli(["--details", "--format=json"], _ => throw new InvalidOperationException("unreadable inventory"));
        Assert.Equal(1, res.Status);
        Assert.Empty(res.Output);
        Assert.Contains("unreadable inventory", res.Error);
    }

    [Fact]
    public void WritesSummaryInPlainTextAndTypedJson()
    {
        var textRes = InvokeCli(["--summary"], details =>
        {
            Assert.False(details);
            return CliSnapshot();
        });
        Assert.Equal(0, textRes.Status);
        Assert.Empty(textRes.Error);
        Assert.StartsWith("System View — Summary\n=====================\n\nHardware summary\n----------------\n\n", textRes.Output);
        Assert.Contains("  Processor: Example CPU 9000\n    - 2 cores · 4 threads", textRes.Output);
        Assert.Contains("\n\nSystem\n------\n\n  Operating System:", textRes.Output);
        Assert.DoesNotContain("**", textRes.Output);
        Assert.DoesNotContain("private-host", textRes.Output);
        Assert.DoesNotContain("Example Wireless Card", textRes.Output);

        var jsonRes = InvokeCli(["--format=json", "--summary"], _ => CliSnapshot());
        Assert.Equal(0, jsonRes.Status);
        using var doc = JsonDocument.Parse(jsonRes.Output);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("schema_version").GetInt32());
        Assert.Equal("summary", root.GetProperty("report").GetString());
        Assert.Equal(2, root.GetProperty("processor").GetProperty("cores").GetInt32());
        Assert.Equal(CliSnapshot().Memory.Installed, root.GetProperty("memory").GetProperty("installed_bytes").GetUInt64());
        Assert.False(root.TryGetProperty("network", out _));
        Assert.False(root.GetProperty("system").TryGetProperty("hostname", out _));
    }

    [Fact]
    public void ShowsIdentifyingFieldsOnlyWhenRequestedInTextAndJson()
    {
        string[] sensitive =
        [
            "private-host", "SERIAL-123", "192.0.2.10/24", "192.0.2.1", "192.0.2.53", "private.example",
            "02:00:00:00:00:01", "02:00:00:00:00:02", "02:00:00:00:00:03", "02:00:00:00:00:04", "02:00:00:00:00:05",
            "My Profile", "My Wi-Fi", "My Phone", "My Bluetooth", "My Speakers", "My Microphone", "My_Printer",
        ];

        foreach (var format in new[] { "text", "json" })
        {
            var plain = InvokeCli(["--details", $"--format={format}"], details =>
            {
                Assert.True(details);
                return CliSnapshot();
            });
            var identified = InvokeCli(["--details", $"--format={format}", "--include-identifiers"], _ => CliSnapshot());

            Assert.Equal(0, plain.Status);
            Assert.Equal(0, identified.Status);
            foreach (var value in sensitive)
            {
                Assert.DoesNotContain(value, plain.Output);
                Assert.Contains(value, identified.Output);
            }

            Assert.Contains("Example Wireless Card", plain.Output);
            if (format == "json")
            {
                using var pDoc = JsonDocument.Parse(plain.Output);
                Assert.False(pDoc.RootElement.GetProperty("network")[0].GetProperty("ipv4").TryGetProperty("addresses", out _));
                Assert.False(pDoc.RootElement.GetProperty("monitors")[0].TryGetProperty("serial", out _));
                Assert.Equal(1, pDoc.RootElement.GetProperty("printers").GetProperty("count").GetInt32());

                using var iDoc = JsonDocument.Parse(identified.Output);
                Assert.Equal("192.0.2.10/24", iDoc.RootElement.GetProperty("network")[0].GetProperty("ipv4").GetProperty("addresses")[0].GetString());
            }
            else
            {
                Assert.DoesNotContain("IP addresses", plain.Output);
                Assert.Contains("Detected printers: 1", plain.Output);
            }
        }
    }

    [Fact]
    public void StripsControlCharactersAndIncludesFirmwareOnlyForDetails()
    {
        var esc = InvokeCli(["--summary"], _ => CliSnapshot() with { Os = "Example\x1b[31m OS" });
        Assert.DoesNotContain('\x1b', esc.Output);

        const string fixture = "Handle 0x0016, DMI type 4, 48 bytes\n\tSocket Designation: AM4\n\tVoltage: 1.1 V\n\tExternal Clock: 100 MHz\nHandle 0x0017, DMI type 17, 40 bytes\n\tLocator: DIMM 99\n\tConfigured Voltage: 1.200 V\n\tSerial Number: private-dimm\n";
        var textRes = InvokeCli(["--details"], _ => CliSnapshot(), firmwareLoader: () => Firmware.Parse(fixture));
        Assert.Contains("Socket: AM4", textRes.Output);
        Assert.Contains("Location: DIMM 99\n    Voltage: 1.200 V", textRes.Output);
        Assert.DoesNotContain("private-dimm", textRes.Output);

        var jsonRes = InvokeCli(["--details", "--format=json"], _ => CliSnapshot(), firmwareLoader: () => Firmware.Parse(fixture));
        using var doc = JsonDocument.Parse(jsonRes.Output);
        Assert.Equal(100.0, doc.RootElement.GetProperty("firmware").GetProperty("processors")[0].GetProperty("external_clock_mhz").GetDouble());
        Assert.Equal(1.2, doc.RootElement.GetProperty("firmware").GetProperty("memory")[0].GetProperty("voltage_volts").GetDouble());

        var noFw = InvokeCli(["--details", "--format=json"], _ => CliSnapshot());
        using var noFwDoc = JsonDocument.Parse(noFw.Output);
        Assert.False(noFwDoc.RootElement.TryGetProperty("firmware", out _));
    }

    [Fact]
    public void SupportsCheckUpdateAndSelfUpdateFlagsWithoutDiscovery()
    {
        var rel = new UpdateReleaseInfo(
            Version: "0.5.1",
            TagName: "0.5.1",
            ReleaseUrl: "https://github.com/magynhard/system-view/releases/tag/0.5.1",
            Notes: "Updater notes",
            AssetName: "System_View-0.5.1-x86_64.AppImage",
            AssetUrl: "https://github.com/magynhard/system-view/releases/download/0.5.1/System_View-0.5.1-x86_64.AppImage",
            Sha256Url: "https://github.com/magynhard/system-view/releases/download/0.5.1/System_View-0.5.1-x86_64.AppImage.sha256",
            AssetSize: 1024);
        var checkRes = new UpdateCheckResult("0.5.0", true, rel, RuntimeKind.AppImage, "/tmp/System_View-0.5.0-x86_64.AppImage");

        var check = InvokeCli(["--check-update", "--format=json"], _ => throw new InvalidOperationException("unexpected scan"), updateChecker: () => checkRes);
        Assert.Equal(0, check.Status);
        using (var doc = JsonDocument.Parse(check.Output))
        {
            Assert.True(doc.RootElement.GetProperty("update_available").GetBoolean());
            Assert.Equal("0.5.1", doc.RootElement.GetProperty("latest_version").GetString());
            Assert.True(doc.RootElement.GetProperty("can_self_update").GetBoolean());
        }

        var noYes = InvokeCli(["--self-update"], _ => throw new InvalidOperationException("unexpected scan"), updateChecker: () => checkRes);
        Assert.Equal(2, noYes.Status);
        Assert.Contains("--yes", noYes.Error);

        string? installedTarget = null;
        var yes = InvokeCli(
            ["--self-update", "--yes", "--format=json"],
            _ => throw new InvalidOperationException("unexpected scan"),
            updateChecker: () => checkRes,
            updateInstaller: (_, target, _) =>
            {
                installedTarget = target;
                return target;
            });
        Assert.Equal(0, yes.Status);
        Assert.Equal("/tmp/System_View-0.5.0-x86_64.AppImage", installedTarget);
        using var yesDoc = JsonDocument.Parse(yes.Output);
        Assert.True(yesDoc.RootElement.GetProperty("updated").GetBoolean());
    }
}
