using SystemView.Core;
using SystemView.Core.Cli;
using SystemView.Core.Discovery;
using SystemView.Core.I18n;
using SystemView.Core.Models;
using SystemView.Core.Updater;
using SystemView.Tests.Support;

namespace SystemView.SmokeTests;

public static class UiSmokeTest
{
    public static int Run()
    {
        I18n.Setup();
        var gtkThreadId = Environment.CurrentManagedThreadId;
        var files = new IoFixtureFiles();
        files.Files["/sys/class/dmi/id/sys_vendor"] = "Example Vendor";
        files.Files["/sys/class/dmi/id/product_name"] = "Redundant Board";
        files.Files["/run/udev/data/+dmi:id"] += "E:MEMORY_DEVICE_0_MANUFACTURER=Example Memory\nE:MEMORY_DEVICE_1_MANUFACTURER=Example Memory\n";
        files.Links["/sys/class/drm/card0/device"] = "0000:01:00.0";

        var failed = false;
        try
        {
            var firmware = Firmware.Parse("Handle 0x0016, DMI type 4, 48 bytes\nProcessor Information\n\tSocket Designation: AM4\n\tVoltage: 1.1 V\n\tExternal Clock: 100 MHz\n\tCurrent Speed: 3400 MHz\n\tMax Speed: 4650 MHz\n\tUpgrade: Socket AM4\n\tFlags:\n\t\tMMX (MMX technology supported)\nHandle 0x0017, DMI type 17, 40 bytes\nMemory Device\n\tSize: 16 GB\n\tLocator: DIMM 0\n\tManufacturer: Corsair\n\tPart Number: CMK32GX4M2E3200C16\n\tConfigured Voltage: 1.2 V\n");

            var requests = 0;
            var settingsRequests = new List<string>();
            var settingsAvailable = true;
            var diskViewAvailable = true;
            var diskViewRequests = 0;

            FirmwareResult FirmwareLoader()
            {
                var attempt = Interlocked.Increment(ref requests);
                Thread.Sleep(250);
                return attempt == 1 ? new FirmwareResult(Cancelled: true) : new FirmwareResult(Details: firmware);
            }

            Connectivity NetworkLoader()
            {
                GC.Collect();
                return NetworkDiscovery.Scan(FixtureNetworkBus.CreateNetworkFiles(), new FixtureNetworkBus());
            }

            IReadOnlyList<GraphicsCard> GraphicsLoader(IReadOnlyList<GraphicsCard> cards) =>
                cards.Select((card, idx) => idx == 0
                    ? card with
                    {
                        ClockMhz = 1800,
                        MemoryClockMhz = 1124,
                        OpenGl = "4.6",
                        Glsl = "4.60",
                        OpenGlEs = "3.2",
                        Vulkan = "1.3.280",
                        VulkanDriver = "Example driver",
                        Renderer = "AMD Radeon RX 7600 (radeonsi, navi33, LLVM 20.1.8, DRM 3.64, 6.18.0-example)",
                    }
                    : card).ToList();

            IReadOnlyList<SystemView.Core.Models.Monitor> DisplayLoader(IReadOnlyList<SystemView.Core.Models.Monitor> monitors) =>
                DisplayConfig.Enrich(monitors, DisplayFixture.DisplayReply());

            IReadOnlyList<Drive> DriveHealthLoader(IReadOnlyList<Drive> drives) =>
                drives.Select(d => d with { Health = new DriveHealth(Failing: false, Temperature: 30.0, PowerOnHours: 42) }).ToList();

            var app = new App();
            app.WindowFactory = gtkApp =>
            {
                Metadata.RegisterResources();
                var display = Gdk.Display.GetDefault()!;
                var iconTheme = Gtk.IconTheme.GetForDisplay(display);
                iconTheme.AddResourcePath("/de/magynhard/SystemView/icons");

                string[] iconNames =
                [
                    "graphics", "processor", "mainboard", "memory", "overview", "drive", "display",
                    "audio", "camera", "keyboard", "network", "bluetooth", "system", "battery",
                    "temperature", "printer", "desktop", "clock", "speakers", "microphone", "copy",
                    "menu", "refresh", "sidebar", "previous", "next", "warning", "computer",
                ];
                foreach (var name in iconNames)
                {
                    var icon = iconTheme.LookupIcon($"system-view-{name}-symbolic", null, 16, 1, Gtk.TextDirection.None, Gtk.IconLookupFlags.None);
                    var uri = icon.GetFile()?.GetUri() ?? string.Empty;
                    SmokeHelpers.Check(uri.Contains($"/icons/scalable/actions/system-view-{name}-symbolic.svg"), $"{name} icon is loaded from themed symbolic resources");
                }

                var mainWindow = new MainWindow(gtkApp, new MainWindowOptions
                {
                    Files = files,
                    DesktopName = "GNOME 50.5",
                    FirmwareLoader = FirmwareLoader,
                    NetworkLoader = NetworkLoader,
                    GraphicsLoader = GraphicsLoader,
                    DisplayLoader = DisplayLoader,
                    DriveHealthLoader = DriveHealthLoader,
                    RuntimeInfo = new RuntimeInfo("Wayland", "x86_64", "KVM/QEMU", "Podman", "Flatpak"),
                    AudioSessionLoader = () => new AudioSession("PulseAudio (on PipeWire 1.2)", "Speakers", "Microphone"),
                    PrinterLoader = () => new Printers(["Office_Printer"], Available: true),
                    SettingsAvailabilityLoader = () => Volatile.Read(ref settingsAvailable),
                    OptionalToolsLoader = () => ["vulkaninfo", "libcups"],
                    DiskViewAvailableLoader = () => Volatile.Read(ref diskViewAvailable),
                    DiskViewOpener = () => Interlocked.Increment(ref diskViewRequests),
                    SettingsOpener = panel => settingsRequests.Add(panel),
                    UpdateRuntime = RuntimeKind.Native,
                    AutoCheckUpdates = false,
                    AutoInstallCliCommand = false,
                });

                var window = mainWindow.Window;
                var phase = -8;
                Adw.ActionRow? trackedClock = null;
                Adw.ActionRow? trackedSensor = null;
                var ticks = 0;
                var resizeCycles = 0;
                var networkColumnWidth = 0;
                var networkContentWidth = 0;
                string? copiedText = null;

                GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 200, () =>
                {
                    try
                    {
                        ticks++;
                        if (ticks > 200)
                        {
                            throw new TimeoutException($"UI smoke test timed out at phase {phase}");
                        }

                        var widgets = SmokeHelpers.Descendants(window);
                        var errorPage = widgets.OfType<Adw.StatusPage>().FirstOrDefault(p => p.GetTitle() == "Could not read system information");
                        if (errorPage is not null)
                        {
                            throw new InvalidOperationException($"Discovery failed: {errorPage.GetDescription()}");
                        }

                        var split = mainWindow.SplitView;
                        var navigation = mainWindow.NavigationList;
                        var navRows = SmokeHelpers.Descendants(navigation).OfType<Gtk.ListBoxRow>().ToDictionary(r => r.GetName(), r => r);
                        var rows = widgets.OfType<Adw.ActionRow>().ToList();
                        var banner = mainWindow.UnlockBanner;
                        var unlockAction = (Gio.SimpleAction)window.LookupAction("hardware-details")!;

                        switch (phase)
                        {
                            case -8:
                                if (rows.Any(r => r.GetSubtitle()?.Contains("Example CPU 9000") == true))
                                {
                                    SmokeHelpers.Check(Environment.CurrentManagedThreadId == gtkThreadId, "GTK callbacks stay on the original application thread");
                                    SmokeHelpers.Check(!window.LookupAction("back")!.GetEnabled() && !window.LookupAction("forward")!.GetEnabled(), "history starts with no previous or next page");
                                    navigation.SelectRow(navRows["processor"]);
                                    var lockedRows = SmokeHelpers.Descendants(window).OfType<Adw.ActionRow>().ToList();
                                    SmokeHelpers.Check(banner.GetRevealed() && banner.GetTitle() == "Some hardware details are locked", "CPU page shows the unlock banner");
                                    var socket = lockedRows.First(r => r.GetTitle() == "Socket");
                                    SmokeHelpers.Check(!socket.GetSensitive() && string.IsNullOrEmpty(socket.GetSubtitle()), "locked CPU fields are visible, empty and disabled");
                                    var features = lockedRows.First(r => r.GetTitle() == "Processor Features");
                                    SmokeHelpers.Check(!features.GetSensitive() && string.IsNullOrEmpty(features.GetSubtitle()), "processor features are visible before unlocking");
                                    SmokeHelpers.Check(lockedRows.All(r => r.GetTitle() != "Flags"), "raw CPU flags section is removed");
                                    phase = -7;
                                }
                                break;

                            case -7:
                                SmokeHelpers.Screenshot(window, "system-view-processor-locked");
                                navigation.SelectRow(navRows["memory"]);
                                var ramLocked = SmokeHelpers.Descendants(window).OfType<Adw.ActionRow>()
                                    .Where(r => r.GetTitle() is "Voltage" or "Minimum voltage" or "Maximum voltage").ToList();
                                SmokeHelpers.Check(banner.GetRevealed() && ramLocked.Count > 0, "RAM page shares the unlock banner and has voltage placeholders");
                                SmokeHelpers.Check(ramLocked.All(r => !r.GetSensitive() && string.IsNullOrEmpty(r.GetSubtitle())), "all locked RAM voltages are empty and disabled");
                                phase = -6;
                                break;

                            case -6:
                                SmokeHelpers.Screenshot(window, "system-view-memory-locked");
                                window.SetDefaultSize(360, 780);
                                phase = -5;
                                break;

                            case -5:
                                if (window.GetWidth() is >= 340 and <= 380 && split.GetCollapsed())
                                {
                                    SmokeHelpers.Check(banner.GetRevealed(), "unlock banner fits the narrow layout");
                                    SmokeHelpers.Screenshot(window, "system-view-memory-locked-narrow");
                                    window.SetDefaultSize(1040, 780);
                                    phase = -4;
                                }
                                break;

                            case -4:
                                if (window.GetWidth() >= 1000 && !split.GetCollapsed())
                                {
                                    var button = SmokeHelpers.Descendants(banner).OfType<Gtk.Button>().First();
                                    SmokeHelpers.Check(button.HasCssClass("suggested-action"), "unlock button uses primary styling");
                                    SmokeHelpers.Check(banner.GetButtonLabel() == "Unlock…", "banner labels its unlock action");
                                    SmokeHelpers.Click(button);
                                    SmokeHelpers.Check(!unlockAction.GetEnabled(), "unlock is disabled while authorization is pending");
                                    navigation.SelectRow(navRows["processor"]);
                                    unlockAction.Activate(null);
                                    phase = -3;
                                }
                                break;

                            case -3:
                                if (Volatile.Read(ref requests) >= 1 && unlockAction.GetEnabled())
                                {
                                    var socket = rows.First(r => r.GetTitle() == "Socket");
                                    SmokeHelpers.Check(banner.GetRevealed() && !socket.GetSensitive() && string.IsNullOrEmpty(socket.GetSubtitle()), "cancelled authorization leaves all hardware details locked");
                                    SmokeHelpers.Click(SmokeHelpers.Descendants(banner).OfType<Gtk.Button>().First());
                                    phase = -2;
                                }
                                break;

                            case -2:
                                if (!banner.GetRevealed())
                                {
                                    var socket = rows.First(r => r.GetTitle() == "Socket");
                                    SmokeHelpers.Check(socket.GetSensitive() && socket.GetSubtitle() == "AM4", "successful unlock populates and enables CPU fields");
                                    SmokeHelpers.Check(!unlockAction.GetEnabled(), "already unlocked details cannot start another query");
                                    navigation.SelectRow(navRows["memory"]);
                                    phase = -1;
                                }
                                break;

                            case -1:
                                {
                                    var voltage = rows.First(r => r.GetTitle() == "Voltage");
                                    SmokeHelpers.Check(!banner.GetRevealed() && voltage.GetSensitive() && voltage.GetSubtitle() == "1.2 V", "one successful authorization also unlocks RAM");
                                    SmokeHelpers.Check(rows.First(r => r.GetTitle() == "Maximum voltage").GetSubtitle() == "1.35 V", "unlock retains readable values absent from additional response");
                                    unlockAction.Activate(null);
                                    SmokeHelpers.Check(Volatile.Read(ref requests) == 2, "switching sections reuses the successful unlock without another query");
                                    navigation.SelectRow(navRows["overview"]);
                                    phase = 0;
                                    break;
                                }

                            case 0:
                                if (rows.Any(r => r.GetSubtitle()?.Contains("Example CPU 9000") == true))
                                {
                                    SmokeHelpers.Check(navigation.GetSelectedRow()?.GetName() == "overview", "overview selected on startup");
                                    SmokeHelpers.Check(mainWindow.ToolsBanner.GetRevealed(), "summary shows missing software");
                                    SmokeHelpers.Check(SmokeHelpers.Descendants(mainWindow.ToolsBanner).OfType<Gtk.Button>().Any(b => b.HasCssClass("suggested-action")), "optional software button uses primary styling");
                                    foreach (var tooltip in new[] { "Back", "Forward", "Toggle sidebar" })
                                    {
                                        var btn = widgets.OfType<Gtk.Button>().First(b => b.GetTooltipText() == tooltip);
                                        SmokeHelpers.Check(btn.HasCssClass("flat"), $"{tooltip} button uses flat styling");
                                    }

                                    SmokeHelpers.Screenshot(window, "system-view-overview");
                                    window.LookupAction("optional-tools")!.Activate(null);
                                    var optDialog = SmokeHelpers.Descendants(window).OfType<Adw.AlertDialog>().First(d => d.GetHeading() == "Optional software");
                                    SmokeHelpers.Check(SmokeHelpers.Descendants(optDialog.GetExtraChild()!).OfType<Gtk.Label>().Any(l => l.GetSelectable() && l.GetText().Contains("vulkaninfo")), "optional software details are selectable");
                                    optDialog.ForceClose();

                                    string[] expectedNav =
                                    [
                                        "overview", "processor", "mainboard", "memory", "graphics", "audio", "drives",
                                        "monitors", "video", "inputs", "printers", "system", "network", "bluetooth", "power", "sensors",
                                    ];
                                    SmokeHelpers.Check(navRows.Values.OrderBy(r => r.GetIndex()).Select(r => r.GetName()).SequenceEqual(expectedNav), "sidebar follows the agreed section order");

                                    var expectedHeaders = new Dictionary<string, string>
                                    {
                                        ["processor"] = "Hardware",
                                        ["monitors"] = "Peripherals",
                                        ["system"] = "System",
                                    };
                                    foreach (var (id, row) in navRows)
                                    {
                                        var headerText = (row.GetHeader() as Gtk.Label)?.GetText();
                                        expectedHeaders.TryGetValue(id, out var expectedHeader);
                                        SmokeHelpers.Check(headerText == expectedHeader, $"sidebar group boundary for {id}");
                                    }

                                    var contentControls = widgets.OfType<Gtk.Box>().First(b => b.GetName() == "content-controls");
                                    SmokeHelpers.Check(!contentControls.GetVisible(), "sidebar header contains navigation controls while sidebar is open");
                                    split.SetShowSidebar(false);
                                    SmokeHelpers.Check(contentControls.GetVisible(), "content header exposes navigation controls while sidebar is hidden");
                                    split.SetShowSidebar(true);
                                    SmokeHelpers.Check(!contentControls.GetVisible(), "navigation controls return to the sidebar header");

                                    var back = window.LookupAction("back")!;
                                    var forward = window.LookupAction("forward")!;
                                    navigation.SelectRow(navRows["graphics"]);
                                    navigation.SelectRow(navRows["processor"]);
                                    back.Activate(null);
                                    SmokeHelpers.Check(navigation.GetSelectedRow()!.GetName() == "graphics" && forward.GetEnabled(), "back restores previous page");
                                    forward.Activate(null);
                                    SmokeHelpers.Check(navigation.GetSelectedRow()!.GetName() == "processor" && !forward.GetEnabled(), "forward restores next page");
                                    back.Activate(null);
                                    navigation.SelectRow(navRows["memory"]);
                                    SmokeHelpers.Check(!forward.GetEnabled(), "new navigation discards forward history");
                                    navigation.SelectRow(navRows["overview"]);

                                    var hwSummary = widgets.OfType<Adw.PreferencesGroup>().First(g => g.GetTitle() == "Hardware summary");
                                    var hwTitles = SmokeHelpers.Descendants(hwSummary).OfType<Adw.ActionRow>().Select(r => r.GetTitle()).ToList();
                                    SmokeHelpers.Check(hwTitles.SequenceEqual(["Processor", "Mainboard", "Memory", "Graphics", "Storage", "Monitors", "Network"]), "hardware summary follows expected order");
                                    SmokeHelpers.Check(rows.Any(r => r.GetTitle() == "Memory" && r.GetSubtitle() == "Example Memory · TEST-16G-DDR4 · 32.0 GiB · DDR4"), "overview shows identical RAM model before capacity");
                                    SmokeHelpers.Check(rows.Any(r => r.GetTitle() == "Monitors" && r.GetSubtitle() == "Dell · ExamplePanel · 1920 × 1080 · DP-1"), "overview shows monitor details");
                                    SmokeHelpers.Check(rows.Any(r => r.GetTitle() == "Desktop Environment" && r.GetSubtitle() == "GNOME 50.5"), "overview includes desktop name and version");
                                    SmokeHelpers.Check(rows.Any(r => r.GetTitle() == "Uptime" && r.GetSubtitle() == "2 d 4 h 33 min"), "overview shows uptime");

                                    for (var idx = 1; idx <= 15; idx++)
                                    {
                                        navigation.SelectRow(navigation.GetRowAtIndex(idx));
                                        var page = navigation.GetSelectedRow()!.GetName();
                                        var detailRows = SmokeHelpers.Descendants(window).OfType<Adw.ActionRow>().ToList();
                                        SmokeHelpers.Check(detailRows.Count > 0, $"detail page {page} has real information");
                                        SmokeHelpers.Check(mainWindow.ToolsBanner.GetRevealed() == (page is "graphics" or "printers"), $"missing software notice limited to affected page {page}");

                                        if (page == "graphics")
                                        {
                                            SmokeHelpers.Check(detailRows.Any(r => r.GetTitle() == "OpenGL" && r.GetSubtitle() == "4.6"), "GPU page shows OpenGL");
                                            SmokeHelpers.Check(detailRows.Any(r => r.GetTitle() == "Vulkan" && r.GetSubtitle() == "1.3.280"), "GPU page shows Vulkan");
                                            SmokeHelpers.Check(detailRows.Any(r => r.GetTitle() == "GPU utilization" && r.GetSubtitle() == "27.0 %"), "GPU utilization displayed");
                                        }
                                        else if (page == "drives")
                                        {
                                            var diskBtn = SmokeHelpers.Descendants(window).OfType<Gtk.Button>().First(b => b.GetTooltipText() == "Open Disk View");
                                            SmokeHelpers.Click(diskBtn);
                                            SmokeHelpers.Check(Volatile.Read(ref diskViewRequests) == 1, "drive header opens Disk View");
                                        }
                                        else if (page == "monitors")
                                        {
                                            SmokeHelpers.Click(SmokeHelpers.Descendants(window).OfType<Gtk.Button>().First(b => b.GetTooltipText() == "Open display settings"));
                                            SmokeHelpers.Check(settingsRequests[^1] == "display", "monitor settings open display panel");
                                        }
                                        else if (page == "printers")
                                        {
                                            SmokeHelpers.Check(detailRows.Any(r => r.GetTitle() == "Printer" && r.GetSubtitle() == "Office_Printer"), "configured printer displayed");
                                        }
                                    }

                                    var menu = widgets.OfType<Gtk.MenuButton>().First(b => b.GetTooltipText() == "Main menu");
                                    var model = menu.GetMenuModel()!;
                                    var menuActions = Enumerable.Range(0, model.GetNItems())
                                        .Select(i => model.GetItemAttributeValue(i, "action", null)?.Print(false))
                                        .ToList();
                                    SmokeHelpers.Check(menuActions.SequenceEqual(["'win.cli-command'", "'win.check-updates'", "'win.about'", "'win.close'"]), "main menu contains cli-command, check-updates, about, and close");

                                    var clipboard = Gdk.Display.GetDefault()!.GetClipboard();
                                    window.LookupAction("copy-overview")!.Activate(null);
                                    _ = clipboard.ReadTextAsync().ContinueWith(t =>
                                    {
                                        copiedText = t.IsCompletedSuccessfully ? (t.Result ?? string.Empty) : string.Empty;
                                    });
                                    phase = -24;
                                }
                                break;

                            case -24:
                                if (copiedText is not null)
                                {
                                    SmokeHelpers.Check(copiedText.StartsWith("System View — Summary\n=====================\n\nHardware summary\n----------------"), "copy overview uses CLI text layout");
                                    SmokeHelpers.Check(copiedText.Contains("192.0.2.10"), "copy overview retains network information");
                                    copiedText = null;
                                    var clipboard = Gdk.Display.GetDefault()!.GetClipboard();
                                    window.LookupAction("copy-all")!.Activate(null);
                                    _ = clipboard.ReadTextAsync().ContinueWith(t =>
                                    {
                                        copiedText = t.IsCompletedSuccessfully ? (t.Result ?? string.Empty) : string.Empty;
                                    });
                                    phase = -25;
                                }
                                break;

                            case -25:
                                if (copiedText is not null)
                                {
                                    SmokeHelpers.Check(copiedText.StartsWith("System View — Detailed report\n============================="), "copy all uses CLI text layout");
                                    SmokeHelpers.Check(copiedText.Contains("Socket type: Socket AM4") && copiedText.Contains("Voltage: 1.2 V"), "copy all includes unlocked CPU and RAM firmware values");
                                    window.SetDefaultSize(600, 780);
                                    phase = 1;
                                }
                                break;

                            case 1:
                                if (window.GetWidth() is >= 500 and <= 620 && split.GetCollapsed() && !split.GetShowSidebar())
                                {
                                    SmokeHelpers.Check(true, "narrow window collapses and hides sidebar");
                                    split.SetShowSidebar(true);
                                    phase = 2;
                                }
                                break;

                            case 2:
                                SmokeHelpers.Check(split.GetShowSidebar(), "sidebar opens as overlay");
                                SmokeHelpers.Screenshot(window, "system-view-narrow-sidebar");
                                mainWindow.Navigate("overview");
                                SmokeHelpers.Check(!split.GetShowSidebar(), "selecting a page dismisses overlay");
                                window.SetDefaultSize(360, 780);
                                phase = 3;
                                break;

                            case 3:
                                if (window.GetWidth() is >= 340 and <= 380)
                                {
                                    SmokeHelpers.Check(split.GetCollapsed(), "minimum-width layout stays collapsed");
                                    SmokeHelpers.Screenshot(window, "system-view-narrow");
                                    navigation.SelectRow(navRows["processor"]);
                                    Volatile.Write(ref settingsAvailable, false);
                                    Volatile.Write(ref diskViewAvailable, false);
                                    var refresh = widgets.OfType<Gtk.Button>().First(b => b.GetIconName() == "system-view-refresh-symbolic");
                                    SmokeHelpers.Check(refresh.GetTooltipText() == "Refresh view" && refresh.GetSensitive(), "refresh button is available at minimum width");
                                    SmokeHelpers.Click(refresh);
                                    phase = 4;
                                }
                                break;

                            case 4:
                                if (window.LookupAction("refresh")!.GetEnabled())
                                {
                                    SmokeHelpers.Check(navigation.GetSelectedRow()!.GetName() == "processor", "refresh preserves selected detail page");
                                    trackedClock = rows.First(r => r.GetTitle() == "Current clock range");
                                    files.SetClock(1_000_000);
                                    phase = -15;
                                }
                                break;

                            case -15:
                                if (trackedClock?.GetSubtitle() == "1.0 GHz – 3.4 GHz")
                                {
                                    SmokeHelpers.Check(rows.Contains(trackedClock), "live clock updates without rebuilding page");
                                    navigation.SelectRow(navRows["sensors"]);
                                    trackedSensor = SmokeHelpers.Descendants(window).OfType<Adw.ActionRow>().First(r => r.GetTitle() == "CPU Package");
                                    files.SetTemperature(51_000);
                                    phase = -16;
                                }
                                break;

                            case -16:
                                if (trackedSensor?.GetSubtitle() == "51.0 °C")
                                {
                                    SmokeHelpers.Check(rows.Contains(trackedSensor), "sensor readings update without rebuilding page");
                                    navigation.SelectRow(navRows["processor"]);
                                    window.SetDefaultSize(1040, 780);
                                    phase = 5;
                                }
                                break;

                            case 5:
                                if (window.GetWidth() >= 1000 && !split.GetCollapsed() && split.GetShowSidebar())
                                {
                                    SmokeHelpers.Check(true, "expanding restores persistent sidebar");
                                    SmokeHelpers.Screenshot(window, "system-view-processor");
                                    GC.Collect();
                                    window.SetDefaultSize(800, 780);
                                    phase = -10;
                                }
                                break;

                            case -10:
                                if (window.GetWidth() is >= 780 and <= 820 && split.GetCollapsed())
                                {
                                    if (resizeCycles == 0)
                                    {
                                        var groups = widgets.OfType<Adw.PreferencesGroup>().ToList();
                                        var ident = groups.First(g => g.GetTitle() == "Identification");
                                        var topo = groups.First(g => g.GetTitle() == "Topology and socket");
                                        SmokeHelpers.Check(
                                            Math.Abs(SmokeHelpers.BoundsY(ident.GetParent()!, window) - SmokeHelpers.BoundsY(topo.GetParent()!, window)) < 1.0f,
                                            "processor groups use two columns at medium width");
                                    }

                                    GC.Collect();
                                    window.SetDefaultSize(1040, 780);
                                    phase = -11;
                                }
                                break;

                            case -11:
                                if (window.GetWidth() >= 1000 && !split.GetCollapsed())
                                {
                                    resizeCycles++;
                                    if (resizeCycles < 6)
                                    {
                                        GC.Collect();
                                        window.SetDefaultSize(800, 780);
                                        phase = -10;
                                    }
                                    else
                                    {
                                        SmokeHelpers.Check(true, "repeated breakpoint transitions survive garbage collection");
                                        navigation.SelectRow(navRows["memory"]);
                                        phase = 7;
                                    }
                                }
                                break;

                            case 7:
                                SmokeHelpers.Check(!banner.GetRevealed() && !unlockAction.GetEnabled() && Volatile.Read(ref requests) == 2, "refresh preserves shared unlocked state");
                                SmokeHelpers.Screenshot(window, "system-view-memory");
                                navigation.SelectRow(navRows["monitors"]);
                                phase = 8;
                                break;

                            case 8:
                                SmokeHelpers.Screenshot(window, "system-view-monitors");
                                navigation.SelectRow(navRows["network"]);
                                phase = 11;
                                break;

                            case 11:
                                {
                                    var netLayout = widgets.OfType<Gtk.FlowBox>().First();
                                    var netGroups = SmokeHelpers.Descendants(netLayout).OfType<Adw.PreferencesGroup>().ToList();
                                    SmokeHelpers.Check(
                                        Math.Abs(SmokeHelpers.BoundsWidth(netGroups[0].GetParent()!, netLayout) - SmokeHelpers.BoundsWidth(netGroups[1].GetParent()!, netLayout)) <= 1.5f,
                                        "network columns have equal widths");
                                    networkColumnWidth = netGroups[0].GetParent()!.GetWidth();
                                    networkContentWidth = netLayout.GetParent()!.GetWidth();
                                    SmokeHelpers.Screenshot(window, "system-view-network");
                                    navigation.SelectRow(navRows["system"]);
                                    phase = 12;
                                    break;
                                }

                            case 12:
                                {
                                    var sysLayout = widgets.OfType<Gtk.FlowBox>().First();
                                    var sysGroups = SmokeHelpers.Descendants(sysLayout).OfType<Adw.PreferencesGroup>().ToList();
                                    SmokeHelpers.Check(Math.Abs(sysGroups[0].GetParent()!.GetWidth() - networkColumnWidth) <= 2, "system matches network column width");
                                    SmokeHelpers.Screenshot(window, "system-view-system");
                                    navigation.SelectRow(navRows["graphics"]);
                                    phase = 16;
                                    break;
                                }

                            case 16:
                                {
                                    var gpuColumns = widgets.OfType<Gtk.FlowBox>().ToList();
                                    SmokeHelpers.Check(gpuColumns.Count == 2 && gpuColumns.All(b => b.GetMaxChildrenPerLine() == 2), "each GPU has at most two columns");
                                    SmokeHelpers.Screenshot(window, "system-view-graphics");
                                    RunUpdaterFlow(gtkApp, mainWindow, files, FirmwareLoader, NetworkLoader, GraphicsLoader, DisplayLoader, DriveHealthLoader, () => failed = true);
                                    phase = 17;
                                    break;
                                }
                        }

                        return phase < 17;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine(ex);
                        failed = true;
                        window.Close();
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
            files.Cleanup();
        }
    }

    private static void RunUpdaterFlow(
        Adw.Application gtkApp,
        MainWindow primaryWindow,
        LinuxFiles files,
        Func<FirmwareResult> firmwareLoader,
        Func<Connectivity> networkLoader,
        Func<IReadOnlyList<GraphicsCard>, IReadOnlyList<GraphicsCard>> graphicsLoader,
        Func<IReadOnlyList<SystemView.Core.Models.Monitor>, IReadOnlyList<SystemView.Core.Models.Monitor>> displayLoader,
        Func<IReadOnlyList<Drive>, IReadOnlyList<Drive>> driveHealthLoader,
        Action markFailed)
    {
        var tmpAppImage = Path.Combine(Path.GetTempPath(), $"system-view-appimage-{Guid.NewGuid():N}.AppImage");
        File.WriteAllText(tmpAppImage, "old-appimage");
        if (OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(tmpAppImage, (UnixFileMode)0x1ED);
        }

        var tmpState = Path.Combine(Path.GetTempPath(), $"system-view-update-state-{Guid.NewGuid():N}.json");
        var tmpCliRoot = Path.Combine(Path.GetTempPath(), $"system-view-cli-smoke-{Guid.NewGuid():N}");
        var tmpCliMgr = new CliCommandManager(
            userBinDir: Path.Combine(tmpCliRoot, "user-bin"),
            systemBinDir: Path.Combine(tmpCliRoot, "sys-bin"),
            optOutPath: Path.Combine(tmpCliRoot, "config", "cli-command-disabled"),
            runtime: RuntimeKind.AppImage,
            execTarget: tmpAppImage);
        var relaunched = 0;

        var fakeRel = new UpdateReleaseInfo(
            Version: "9.9.9",
            TagName: "9.9.9",
            ReleaseUrl: "https://github.com/magynhard/system-view/releases/tag/9.9.9",
            Notes: "- Ported to C# (.NET 10) + Gir.Core GTK4\n- In-app AppImage updater",
            AssetName: "System_View-9.9.9-x86_64.AppImage",
            AssetUrl: "https://github.com/magynhard/system-view/releases/download/9.9.9/System_View-9.9.9-x86_64.AppImage",
            Sha256Url: "https://github.com/magynhard/system-view/releases/download/9.9.9/System_View-9.9.9-x86_64.AppImage.sha256",
            AssetSize: 36_000_000);

        var updWindow = new MainWindow(gtkApp, new MainWindowOptions
        {
            Files = files,
            DesktopName = "GNOME 50.5",
            FirmwareLoader = firmwareLoader,
            NetworkLoader = networkLoader,
            GraphicsLoader = graphicsLoader,
            DisplayLoader = displayLoader,
            DriveHealthLoader = driveHealthLoader,
            AudioSessionLoader = () => new AudioSession(),
            PrinterLoader = () => new Printers(),
            SettingsAvailabilityLoader = () => false,
            OptionalToolsLoader = () => [],
            DiskViewAvailableLoader = () => false,
            UpdateState = new UpdateState(tmpState),
            UpdateRuntime = RuntimeKind.AppImage,
            AutoCheckUpdates = true,
            CliCommandManager = tmpCliMgr,
            AutoInstallCliCommand = true,
            UpdateChecker = _ => new UpdateCheckResult(VersionInfo.Version, true, fakeRel, RuntimeKind.AppImage, tmpAppImage),
            UpdateInstaller = (rel, target, _, onProg) =>
            {
                onProg(new UpdateProgress("downloading", 0.5, "50%"));
                File.WriteAllText(target, $"new-appimage-{rel.Version}");
                onProg(new UpdateProgress("done", 1.0, "Done"));
                return target;
            },
            AppRelauncher = _ =>
            {
                Interlocked.Increment(ref relaunched);
                return true;
            },
        });
        updWindow.Window.Present();

        var updPhase = 0;
        var updTicks = 0;
        GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 100, () =>
        {
            try
            {
                updTicks++;
                if (updTicks > 100)
                {
                    throw new TimeoutException($"Updater UI smoke flow timed out at phase {updPhase}");
                }

                var updWidgets = SmokeHelpers.Descendants(updWindow.Window);
                var updBanner = updWindow.UpdateBanner;
                switch (updPhase)
                {
                    case 0:
                        if (updBanner.GetRevealed())
                        {
                            SmokeHelpers.Check(updBanner.GetTitle().Contains("9.9.9"), "daily startup update check revealed update banner with version");
                            SmokeHelpers.Click(SmokeHelpers.Descendants(updBanner).OfType<Gtk.Button>().First());
                            updPhase = 1;
                        }
                        break;

                    case 1:
                        {
                            var installBtn = updWidgets.OfType<Gtk.Button>().FirstOrDefault(b => b.GetName() == "update-install-button");
                            if (installBtn is not null)
                            {
                                SmokeHelpers.Check(true, "update dialog opened from banner with Download & Install button");
                                SmokeHelpers.Screenshot(updWindow.Window, "system-view-update-dialog");
                                SmokeHelpers.Click(installBtn);
                                updPhase = 2;
                            }
                            break;
                        }

                    case 2:
                        {
                            var restartBtn = updWidgets.OfType<Gtk.Button>().FirstOrDefault(b => b.GetName() == "update-restart-button" && b.GetVisible());
                            if (restartBtn is not null)
                            {
                                SmokeHelpers.Check(CliCommandManager.IsManagedWrapper(tmpCliMgr.UserCommandPath), "AppImage startup auto-installed managed CLI wrapper");
                                SmokeHelpers.Check(File.ReadAllText(tmpAppImage) == "new-appimage-9.9.9", "in-app updater replaced AppImage file cleanly");
                                SmokeHelpers.Check(!updBanner.GetRevealed(), "update banner hidden after update completes");
                                SmokeHelpers.Click(restartBtn);
                                SmokeHelpers.Check(Volatile.Read(ref relaunched) == 1, "Restart Now relaunched updated AppImage");
                                if (File.Exists(tmpAppImage)) File.Delete(tmpAppImage);
                                if (File.Exists(tmpState)) File.Delete(tmpState);
                                if (Directory.Exists(tmpCliRoot)) Directory.Delete(tmpCliRoot, recursive: true);
                                primaryWindow.Window.LookupAction("refresh")!.Activate(null);
                                primaryWindow.Window.Close();
                                gtkApp.Quit();
                                SmokeHelpers.Check(true, "closing during a refresh is safe");
                                updPhase = 3;
                            }
                            break;
                        }
                }

                return updPhase < 3;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                markFailed();
                updWindow.Window.Close();
                primaryWindow.Window.Close();
                gtkApp.Quit();
                return false;
            }
        });
    }
}
