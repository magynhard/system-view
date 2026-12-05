using System.Reflection;
using System.Text.Json;
using SystemView.Core.Discovery;
using SystemView.Core.I18n;
using SystemView.Core.Json;
using SystemView.Core.Models;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

[CollectionDefinition("Environment", DisableParallelization = true)]
public sealed class EnvironmentCollection;

public sealed class MiscDiscoveryTests
{
    [Fact]
    public void AudioSessionIdentifiesServerAndDefaultDevices()
    {
        var session = AudioSessionDiscovery.Scan(args => args switch
        {
            ["info"] => """{"server_name":"PulseAudio (on PipeWire 1.2)","default_sink_name":"sink.1","default_source_name":"source.1"}""",
            ["list", "sinks"] => """[{"name":"sink.0","description":"Other"},{"name":"sink.1","description":"Speakers"}]""",
            _ => """[{"name":"source.1","description":"Microphone"}]""",
        });
        Assert.Equal("PulseAudio (on PipeWire 1.2)", session.Server);
        Assert.Equal("Speakers", session.Output);
        Assert.Equal("Microphone", session.Input);

        Assert.Empty(AudioSessionDiscovery.Scan(_ => "").Server);
        Assert.Equal("sink.1", AudioSessionDiscovery.Description("invalid", "sink.1"));
        Assert.Equal("sink.1", AudioSessionDiscovery.Description("""[{"name":"sink.1"}]""", "sink.1"));
    }

    [Fact]
    public void PowerSupplyReadsBatteriesAdaptersAndRejectsMismatchedUnits()
    {
        var power = Inventory.ScanPowerSupply(new FixtureFiles());
        Assert.Single(power.Adapters);
        Assert.True(power.Adapters[0].Online);
        var bat = power.Batteries[0];
        Assert.Equal(80.0, bat.Percent);
        Assert.Equal(45.0, bat.Full);
        Assert.Equal(50.0, bat.Design);
        Assert.Equal("Wh", bat.Unit);
        Assert.Equal(10.0, bat.Power);
        Assert.Equal(123UL, bat.Cycles);
        Assert.Equal(1800UL, bat.RemainingSeconds);

        var files = new FixtureFiles();
        files.Files["/sys/class/power_supply/BAT0/status"] = "Discharging";
        Assert.Equal(14_400UL, Inventory.ScanPowerSupply(files).Batteries[0].RemainingSeconds);

        files.Files.Remove("/sys/class/power_supply/BAT0/energy_full_design");
        files.Files["/sys/class/power_supply/BAT0/charge_full_design"] = "5000000";
        var mismatch = Inventory.ScanPowerSupply(files).Batteries[0];
        Assert.Equal(45.0, mismatch.Full);
        Assert.Null(mismatch.Design);
        Assert.Equal("Wh", mismatch.Unit);
    }

    [Fact]
    public void PrintersDistinguishConfiguredEmptyAndUnavailable()
    {
        var configured = PrinterDiscovery.Scan(() => """["Office", "Laser", "Office"]""");
        Assert.True(configured.Available);
        Assert.Equal(["Laser", "Office"], configured.Names);

        Assert.True(PrinterDiscovery.Scan(() => "[]").Available);
        Assert.False(PrinterDiscovery.Scan(() => null).Available);
        Assert.False(PrinterDiscovery.Scan(() => "invalid").Available);
    }

    [Fact]
    public void RamIdentifiersMatchLongestPrefixAndPreserveExplicitManufacturer()
    {
        var corsair = RamIdentifiers.Identify(" CMK32GX4M2E3200C16  ", "Unknown");
        Assert.Equal("Corsair", corsair.Manufacturer);
        Assert.Equal("Vengeance LPX", corsair.Series);
        Assert.Equal("Ballistix Sport", RamIdentifiers.Identify("bls8g4d240fsa").Series);
        Assert.Equal("Ballistix", RamIdentifiers.Identify("BL8G36C16U4B").Series);
        Assert.Equal("Vengeance SODIMM", RamIdentifiers.Identify("CMSX32GX4M2A3200C22").Series);

        var unlisted = RamIdentifiers.Identify("UNLISTED-16GB", "Example Memory");
        Assert.Equal("Example Memory", unlisted.Manufacturer);
        Assert.Empty(unlisted.Series);
        Assert.Empty(RamIdentifiers.Identify("UNLISTED-16GB", "Unknown").Manufacturer);

        using var stream = typeof(RamIdentifiers).Assembly.GetManifestResourceStream("ram-identifiers.json")!;
        var map = JsonSerializer.Deserialize(stream, SystemViewJsonContext.Default.DictionaryStringRamIdentity)!;
        Assert.Equal(43, map.Count);
    }

    [Fact]
    public void RuntimeDetectsSessionContainerHypervisorAndAppFormat()
    {
        var files = new FixtureFiles(sandboxed: true);
        files.Files["/run/systemd/container"] = "podman";
        files.Files["/proc/cpuinfo"] = "flags : fpu hypervisor sse\n";
        files.Files["/sys/class/dmi/id/sys_vendor"] = "QEMU";
        var rt = Inventory.ScanRuntimeInfo(files, session: "wayland", appImage: false);
        Assert.Equal("Wayland", rt.Session);
        Assert.NotEmpty(rt.Architecture);
        Assert.Equal("KVM/QEMU", rt.Virtualization);
        Assert.Equal("Podman", rt.Container);
        Assert.Equal("Flatpak", rt.AppFormat);

        var native = new FixtureFiles();
        native.Files["/.dockerenv"] = "";
        native.Files["/sys/hypervisor/type"] = "xen";
        var dockerRt = Inventory.ScanRuntimeInfo(native, session: "tty", appImage: true);
        Assert.Equal("TTY", dockerRt.Session);
        Assert.Equal("Docker", dockerRt.Container);
        Assert.Equal("Xen", dockerRt.Virtualization);
        Assert.Equal("AppImage", dockerRt.AppFormat);
    }

    [Fact]
    public void SensorsAndVideoDevicesFilterAndLiveUpdate()
    {
        var files = new FixtureFiles();
        var data = Inventory.Scan(files);
        Assert.Equal(42.5, data.Sensors.First(s => s.Kind == "temp").Value);
        Assert.Equal(1200.0, data.Sensors.First(s => s.Kind == "fan").Value);
        Assert.Equal(["Example Camera"], data.VideoDevices.Select(v => v.Name));

        files.Files["/sys/class/hwmon/hwmon0/temp1_input"] = "51000";
        var updated = Inventory.LiveSnapshot(files, data);
        Assert.Equal(51.0, updated.Sensors.First(s => s.Kind == "temp").Value);
        Assert.Equal(data.VideoDevices, updated.VideoDevices);
    }

    [Fact]
    public void SettingsAvailabilityChecksRunningAndActivatableService()
    {
        Assert.True(SettingsAvailability.IsAvailable((method, _) =>
            method == "NameHasOwner" ? FixtureNetworkBus.ParseVariant("(true,)") : null));
        Assert.True(SettingsAvailability.IsAvailable((method, _) =>
            method == "NameHasOwner" ? FixtureNetworkBus.ParseVariant("(false,)") : FixtureNetworkBus.ParseVariant("(['org.gnome.Settings'],)")));
        Assert.False(SettingsAvailability.IsAvailable((method, _) =>
            method == "NameHasOwner" ? FixtureNetworkBus.ParseVariant("(false,)") : FixtureNetworkBus.ParseVariant("(@as [],)")));
        Assert.False(SettingsAvailability.IsAvailable((_, _) => null));
    }

    [Fact]
    public void DiskViewLauncherCleansAppImageEnvironmentAndFindsHostDesktopFile()
    {
        var env = new Dictionary<string, string>
        {
            ["APPDIR"] = "/tmp/system-view-appdir",
            ["APPIMAGE"] = "/tmp/SystemView.AppImage",
            ["PATH"] = "/tmp/system-view-appdir/usr/bin:/usr/bin",
            ["LD_LIBRARY_PATH"] = "/tmp/system-view-appdir/usr/lib:/opt/custom/lib",
            ["LD_PRELOAD"] = "/tmp/system-view-appdir/usr/lib/libtest.so /opt/custom/libtest.so",
            ["XDG_DATA_DIRS"] = "/tmp/system-view-appdir/usr/share:/usr/local/share:/usr/share",
            ["GIO_MODULE_DIR"] = "/tmp/system-view-appdir/usr/lib/gio/modules",
            ["GSETTINGS_SCHEMA_DIR"] = "/tmp/system-view-appdir/usr/share/glib-2.0/schemas",
            ["GDK_PIXBUF_MODULE_FILE"] = "/opt/custom/loaders.cache",
        };
        var cleaned = DiskViewLauncher.CleanAppImageEnvironment(env);
        Assert.Equal("/usr/bin", cleaned["PATH"]);
        Assert.Equal("/opt/custom/lib", cleaned["LD_LIBRARY_PATH"]);
        Assert.Equal("/opt/custom/libtest.so", cleaned["LD_PRELOAD"]);
        Assert.Equal("/usr/local/share:/usr/share", cleaned["XDG_DATA_DIRS"]);
        Assert.Equal("/opt/custom/loaders.cache", cleaned["GDK_PIXBUF_MODULE_FILE"]);
        Assert.DoesNotContain("APPDIR", cleaned.Keys);
        Assert.DoesNotContain("APPIMAGE", cleaned.Keys);
        Assert.DoesNotContain("GIO_MODULE_DIR", cleaned.Keys);
        Assert.DoesNotContain("GSETTINGS_SCHEMA_DIR", cleaned.Keys);

        var root = Path.Combine(Path.GetTempPath(), $"system-view-host-{Guid.NewGuid():N}");
        var dir = Path.Combine(root, "home/test/.local/share/flatpak/exports/share/applications");
        try
        {
            Directory.CreateDirectory(dir);
            Assert.Null(DiskViewLauncher.HostDesktopFile("/home/test", "", root));
            File.WriteAllText(Path.Combine(dir, DiskViewLauncher.DesktopId), "[Desktop Entry]\n");
            Assert.Equal(
                "/home/test/.local/share/flatpak/exports/share/applications/de.magynhard.DiskView.desktop",
                DiskViewLauncher.HostDesktopFile("/home/test", "", root));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void SubprocessRunnerCapturesLargeOutputPreservesExitAndSupportsCancellation()
    {
        var large = SubprocessRunner.Run(["/bin/sh", "-c", "i=0; while [ $i -lt 1024 ]; do printf '%0128d' 0; i=$((i+1)); done"]);
        Assert.True(large.Success);
        Assert.Equal(131_072, large.Stdout.Length);
        Assert.All(large.Stdout, ch => Assert.Equal('0', ch));

        var failed = SubprocessRunner.Run(["/bin/sh", "-c", "printf 'output\\377'; exit 7"]);
        Assert.False(failed.Success);
        Assert.Equal(7, failed.ExitStatus);
        Assert.Equal("output\uFFFD", failed.Stdout);

        var envRes = SubprocessRunner.Run(
            ["/bin/sh", "-c", "printf '%s' \"$SYSTEM_VIEW_TEST_CHILD\""],
            new Dictionary<string, string> { ["SYSTEM_VIEW_TEST_CHILD"] = "child-only" });
        Assert.Equal("child-only", envRes.Stdout);
        Assert.Null(Environment.GetEnvironmentVariable("SYSTEM_VIEW_TEST_CHILD"));

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => SubprocessRunner.Run(["/bin/sleep", "5"], cancellationToken: cts.Token));
    }

    [Fact]
    public void OptionalToolsMapsDistributionsWithoutDuplicates()
    {
        var files = new FixtureFiles();
        files.Files["/etc/os-release"] = "ID=manjaro\nID_LIKE=arch\n";
        Assert.Equal("sudo pacman -S --needed mesa-utils vulkan-tools libpulse", OptionalTools.InstallCommand(files, ["glxinfo", "vulkaninfo", "pactl"], _ => true));

        files.Files["/etc/os-release"] = "ID=ubuntu\nID_LIKE=debian\n";
        Assert.Equal("sudo apt install pulseaudio-utils pkexec", OptionalTools.InstallCommand(files, ["pactl", "pkexec"], _ => true));
        Assert.Null(OptionalTools.InstallCommand(files, ["pactl"], _ => false));

        files.Files["/etc/os-release"] = "ID=fedora\n";
        Assert.Equal("sudo dnf install glx-utils pulseaudio-utils cups-libs", OptionalTools.InstallCommand(files, ["glxinfo", "pactl", "libcups"], _ => true));

        files.Files["/etc/os-release"] = "ID=opensuse-tumbleweed\nID_LIKE=opensuse suse\n";
        Assert.Equal("sudo zypper install Mesa-demo-x pulseaudio-utils libcups2", OptionalTools.InstallCommand(files, ["glxinfo", "pactl", "libcups"], _ => true));

        files.Files["/etc/os-release"] = "ID=nixos\n";
        Assert.Equal(["mesa-demos", "vulkan-tools", "dmidecode"], OptionalTools.NixOsPackages(files, ["glxinfo", "vulkaninfo", "dmidecode", "pkexec"]));
        Assert.Null(OptionalTools.InstallCommand(files, ["glxinfo"], _ => true));
    }

    [Fact]
    public void I18nFormatsNamedPlaceholders()
    {
        var text = I18n.Translate("Hello %{name}, version %{ver}", ("name", "World"), ("ver", 5));
        Assert.Equal("Hello World, version 5", text);
    }
}

[Collection("Environment")]
public sealed class EnvironmentDependentDiscoveryTests
{
    [Fact]
    public void DesktopEnvironmentRecognizesNamesAndFallsBackToGnomeMetadata()
    {
        Assert.Equal("GNOME", DesktopEnvironment.Name("ubuntu:GNOME"));
        Assert.Equal("KDE Plasma", DesktopEnvironment.Name("KDE"));
        Assert.Equal("Xfce", DesktopEnvironment.Name("XFCE"));
        Assert.Equal("Cinnamon", DesktopEnvironment.Name("X-Cinnamon"));
        Assert.Equal("", DesktopEnvironment.Name(""));

        var previous = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        try
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", null);
            var files = new FixtureFiles();
            files.Files["/usr/share/gnome/gnome-version.xml"] = "<gnome-version><platform>50</platform><minor>5</minor><micro>0</micro></gnome-version>";
            Assert.Equal("GNOME 50.5.0", DesktopEnvironment.Detect(files, "GNOME"));
            Assert.Equal("KDE Plasma", DesktopEnvironment.Detect(files, "KDE"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", previous);
        }
    }

    [Fact]
    public void OptionalToolsSimulationDisablesAllOptionalProbes()
    {
        var previous = Environment.GetEnvironmentVariable("SYSTEM_VIEW_TEST_MISSING_TOOLS");
        try
        {
            Environment.SetEnvironmentVariable("SYSTEM_VIEW_TEST_MISSING_TOOLS", "1");
            Assert.Equal(["glxinfo", "vulkaninfo", "pactl", "timeout", "dmidecode", "pkexec", "libcups"], OptionalTools.Missing(new FixtureFiles()));
            Assert.False(FirmwareQuery.IsAvailable());
            Assert.Null(FirmwareQuery.Decoder());
            Assert.Null(FirmwareQuery.Pkexec());
            Assert.False(PrinterDiscovery.Scan().Available);
            Assert.Null(PrinterDiscovery.CupsNames());
            Assert.Equal(new AudioSession(), AudioSessionDiscovery.Scan());

            var card = new GraphicsCard("GPU", "1234", "abcd", "", "0000:01:00.0", 0);
            var diag = GraphicsDiagnostics.Scan([card])[0];
            Assert.Empty(diag.OpenGl);
            Assert.Empty(diag.Vulkan);
        }
        finally
        {
            Environment.SetEnvironmentVariable("SYSTEM_VIEW_TEST_MISSING_TOOLS", previous);
        }
    }
}
