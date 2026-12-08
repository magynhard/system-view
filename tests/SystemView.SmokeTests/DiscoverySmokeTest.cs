using System.Runtime.InteropServices;
using SystemView.Core.Discovery;
using SystemView.Core.I18n;
using SystemView.Core.Models;
using SystemView.Tests.Support;

namespace SystemView.SmokeTests;

public static partial class DiscoverySmokeTest
{
    [LibraryImport("libc", EntryPoint = "setenv", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int NativeSetEnv(string name, string value, int overwrite);

    public static int Run()
    {
        var tools = Path.Combine(Path.GetTempPath(), $"system-view-diagnostic-tools-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tools);
        try
        {
            var reports = new Dictionary<string, string>
            {
                ["vulkaninfo"] = "GPU0:\napiVersion = 1.3.280\nvendorID = 0x1234\ndeviceID = 0xabcd\ndeviceType = PHYSICAL_DEVICE_TYPE_DISCRETE_GPU\n",
                ["glxinfo"] = "Vendor: Example (0x1234)\nDevice: Example GPU (0xabcd)\nAccelerated: yes\nOpenGL core profile version string: 4.6\n",
            };

            foreach (var (name, report) in reports)
            {
                var path = Path.Combine(tools, name);
                var lines = string.Join(" ", report.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => $"'{l}'"));
                File.WriteAllText(path, $"#!/bin/sh\nprintf '%s\\n' {lines}\n");
                if (OperatingSystem.IsLinux())
                {
                    File.SetUnixFileMode(path, (UnixFileMode)0x1ED);
                }
            }

            Environment.SetEnvironmentVariable("PATH", $"{tools}:{Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin"}");
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", tools);
            NativeSetEnv("XDG_DATA_HOME", tools, 1);
            var appdir = Path.Combine(tools, "appdir");
            Environment.SetEnvironmentVariable("APPDIR", appdir);
            Environment.SetEnvironmentVariable("APPIMAGE", Path.Combine(tools, "SystemView.AppImage"));
            Environment.SetEnvironmentVariable("LD_LIBRARY_PATH", $"{appdir}/usr/lib:{Environment.GetEnvironmentVariable("LD_LIBRARY_PATH") ?? "/usr/lib"}");

            var appsDir = Path.Combine(tools, "applications");
            Directory.CreateDirectory(appsDir);
            var launchLog = Path.Combine(tools, "disk-view-launches");
            var fakeDiskView = Path.Combine(tools, "fake-disk-view");
            File.WriteAllText(fakeDiskView, $"#!/bin/sh\nprintf 'launch\\n' >> '{launchLog}'\n");
            if (OperatingSystem.IsLinux())
            {
                File.SetUnixFileMode(fakeDiskView, (UnixFileMode)0x1ED);
            }

            File.WriteAllText(
                Path.Combine(appsDir, DiskViewLauncher.DesktopId),
                $"[Desktop Entry]\nType=Application\nName=Disk View test\nExec={fakeDiskView}\n");

            I18n.Setup();
            var failed = false;
            var app = new App();
            app.WindowFactory = gtkApp =>
            {
                Metadata.RegisterResources();
                var mainWindow = new MainWindow(gtkApp, new MainWindowOptions
                {
                    Files = new FixtureFiles(),
                    DesktopName = "Test desktop",
                    NetworkLoader = () => new Connectivity(),
                    DisplayLoader = monitors => DisplayConfig.Enrich(monitors, null),
                    AutoCheckUpdates = false,
                    AutoInstallCliCommand = false,
                });

                var ticks = 0;
                var phase = 0;
                GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 100, () =>
                {
                    try
                    {
                        ticks++;
                        if (ticks > 60)
                        {
                            throw new TimeoutException("Discovery did not finish with real diagnostic subprocesses");
                        }

                        var tree = SmokeHelpers.Descendants(mainWindow.Window);
                        var errorPage = tree.OfType<Adw.StatusPage>().FirstOrDefault(p => p.GetTitle() == "Could not read system information");
                        if (errorPage is not null)
                        {
                            throw new InvalidOperationException($"Discovery failed: {errorPage.GetDescription()}");
                        }

                        var rows = tree.OfType<Adw.ActionRow>().ToList();
                        if (phase == 0 && rows.Any(r => r.GetSubtitle()?.Contains("Example CPU 9000") == true))
                        {
                            mainWindow.Navigate("graphics");
                            phase = 1;
                        }
                        else if (phase == 1)
                        {
                            SmokeHelpers.Check(rows.Any(r => r.GetTitle() == "OpenGL" && r.GetSubtitle() == "4.6"), "OpenGL subprocess output received");
                            SmokeHelpers.Check(rows.Any(r => r.GetTitle() == "Vulkan" && r.GetSubtitle() == "1.3.280"), "Vulkan subprocess output received");
                            mainWindow.Navigate("drives");
                            phase = 2;
                        }
                        else if (phase == 2)
                        {
                            var button = tree.OfType<Gtk.Button>().First(b => b.GetTooltipText() == "Open Disk View");
                            SmokeHelpers.Click(button);
                            SmokeHelpers.Click(button);
                            GC.Collect();
                            phase = 3;
                        }
                        else if (phase == 3 && File.Exists(launchLog) && File.ReadAllLines(launchLog).Length >= 2)
                        {
                            Console.WriteLine("PASS: real graphics subprocesses and repeated Disk View launches complete while GTK is running");
                            mainWindow.Window.Close();
                            gtkApp.Quit();
                            phase = 4;
                        }

                        return phase < 4;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine(ex);
                        failed = true;
                        mainWindow.Window.Close();
                        gtkApp.Quit();
                        return false;
                    }
                });

                return mainWindow;
            };

            var exitCode = app.Run([]);
            return failed ? 1 : exitCode;
        }
        finally
        {
            try
            {
                if (Directory.Exists(tools))
                {
                    Directory.Delete(tools, recursive: true);
                }
            }
            catch
            {
                // Ignore cleanup errors.
            }
        }
    }
}
