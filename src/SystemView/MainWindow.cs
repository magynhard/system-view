using SystemView.Core.Cli;
using SystemView.Core.Discovery;
using SystemView.Core.Export;
using SystemView.Core.Models;
using SystemView.Core.Updater;
using SystemView.Sections;
using SystemView.Widgets;
using static SystemView.Core.I18n.I18n;

namespace SystemView;

public sealed class MainWindow
{
    public Adw.ApplicationWindow Window { get; }
    public Adw.OverlaySplitView SplitView { get; }
    public Gtk.ListBox NavigationList { get; }
    public Adw.Banner UnlockBanner { get; }
    public Adw.Banner ToolsBanner { get; }
    public Adw.Banner UpdateBanner { get; }

    public string CurrentPage => _page;
    public bool IsLoading => _loading;
    public Snapshot? CurrentSnapshot => _snapshot;

    private readonly Adw.ToastOverlay _toastOverlay;
    private readonly Gtk.Box _body;
    private readonly Gtk.ScrolledWindow _contentScroll;
    private readonly Adw.WindowTitle _subtitle;
    private readonly Gio.SimpleAction _refreshAction;
    private readonly Gio.SimpleAction _backAction;
    private readonly Gio.SimpleAction _forwardAction;
    private readonly Gio.SimpleAction _firmwareAction;
    private readonly UiBuilder _ui;

    private readonly LinuxFiles _files;
    private readonly string? _desktopName;
    private readonly Func<FirmwareResult>? _firmwareLoader;
    private readonly Func<Connectivity>? _networkLoader;
    private readonly Func<IReadOnlyList<GraphicsCard>, IReadOnlyList<GraphicsCard>>? _graphicsLoader;
    private readonly Func<IReadOnlyList<SystemView.Core.Models.Monitor>, IReadOnlyList<SystemView.Core.Models.Monitor>>? _displayLoader;
    private readonly Func<IReadOnlyList<Drive>, IReadOnlyList<Drive>>? _driveHealthLoader;
    private readonly RuntimeInfo? _runtimeInfo;
    private readonly Func<AudioSession>? _audioSessionLoader;
    private readonly Action<string>? _settingsOpener;
    private readonly Func<Printers>? _printerLoader;
    private readonly Func<bool>? _settingsAvailabilityLoader;
    private readonly Func<IReadOnlyList<string>>? _optionalToolsLoader;
    private readonly Func<bool>? _diskViewAvailableLoader;
    private readonly Action? _diskViewOpener;

    private readonly UpdateState _updateState;
    private readonly RuntimeKind _updateRuntime;
    private readonly SoftwareCenterInfo? _softwareCenter;
    private readonly bool _autoCheckUpdates;
    private readonly Func<CancellationToken, UpdateCheckResult> _updateChecker;
    private readonly Func<UpdateReleaseInfo, string, CancellationToken, Action<UpdateProgress>, string> _updateInstaller;
    private readonly Func<SoftwareCenterInfo, bool> _softwareCenterLauncher;
    private readonly Func<string, bool> _appRelauncher;
    private readonly CliCommandManager _cliCommandManager;
    private readonly bool _autoInstallCliCommand;

    private readonly List<Gtk.FlowBox> _twoColumnLayouts = [];
    private readonly List<Action<Snapshot>> _liveUpdates = [];
    private readonly List<string> _history = [];

    private Snapshot? _snapshot;
    private string _page = "overview";
    private int _historyIndex = -1;
    private bool _historyTraversal;
    private bool _closed;
    private bool _loading;
    private bool _liveLoading;
    private ulong _generation;

    private FirmwareQuery? _firmwareQuery;
    private FirmwareDetails? _firmware;
    private string _firmwareMessage = string.Empty;

    private bool _settingsAvailable;
    private bool _diskViewAvailable;
    private IReadOnlyList<string> _missingTools = [];

    private bool _checkingUpdates;
    private UpdateCheckResult? _pendingUpdate;
    private CancellationTokenSource? _updateCheckCts;
    private CancellationTokenSource? _updateInstallCts;

    private readonly (string Id, string Title, string Icon)[] _navigationEntries;

    public MainWindow(Gtk.Application app, MainWindowOptions? options = null)
    {
        options ??= new MainWindowOptions();
        _files = options.Files ?? new LinuxFiles();
        _firmware = options.Firmware;
        _desktopName = options.DesktopName;
        _firmwareLoader = options.FirmwareLoader;
        _networkLoader = options.NetworkLoader;
        _graphicsLoader = options.GraphicsLoader;
        _displayLoader = options.DisplayLoader;
        _driveHealthLoader = options.DriveHealthLoader;
        _runtimeInfo = options.RuntimeInfo;
        _audioSessionLoader = options.AudioSessionLoader;
        _settingsOpener = options.SettingsOpener;
        _printerLoader = options.PrinterLoader;
        _settingsAvailabilityLoader = options.SettingsAvailabilityLoader;
        _optionalToolsLoader = options.OptionalToolsLoader;
        _diskViewAvailableLoader = options.DiskViewAvailableLoader;
        _diskViewOpener = options.DiskViewOpener;

        _updateState = options.UpdateState ?? new UpdateState();
        _updateRuntime = options.UpdateRuntime ?? Updater.DetectRuntime();
        _softwareCenter = options.SoftwareCenter ?? (_updateRuntime == RuntimeKind.Flatpak ? Updater.DetectSoftwareCenter() : null);
        _autoCheckUpdates = options.AutoCheckUpdates;

        var runtime = _updateRuntime;
        _updateChecker = options.UpdateChecker ?? (ct => Updater.CheckForUpdate(runtime: runtime, cancellationToken: ct));
        _updateInstaller = options.UpdateInstaller ?? ((rel, target, ct, onProg) => Updater.InstallAppImageUpdate(rel, target, onProg, ct));
        _softwareCenterLauncher = options.SoftwareCenterLauncher ?? Updater.LaunchSoftwareCenter;
        _appRelauncher = options.AppRelauncher ?? Updater.RelaunchAppImage;
        _cliCommandManager = options.CliCommandManager ?? new CliCommandManager(runtime: _updateRuntime);
        _autoInstallCliCommand = options.AutoInstallCliCommand;

        Window = Adw.ApplicationWindow.New(app);
        Window.SetTitle("System View");
        Window.SetDefaultSize(1040, 780);
        Window.SetSizeRequest(360, 420);

        _toastOverlay = Adw.ToastOverlay.New();
        SplitView = Adw.OverlaySplitView.New();
        NavigationList = Gtk.ListBox.New();
        _body = Gtk.Box.New(Gtk.Orientation.Vertical, 24);
        _contentScroll = Gtk.ScrolledWindow.New();
        UnlockBanner = Adw.Banner.New(string.Empty);
        ToolsBanner = Adw.Banner.New(string.Empty);
        UpdateBanner = Adw.Banner.New(string.Empty);
        _subtitle = Adw.WindowTitle.New("System View", string.Empty);

        _refreshAction = Gio.SimpleAction.New("refresh", null);
        _backAction = Gio.SimpleAction.New("back", null);
        _forwardAction = Gio.SimpleAction.New("forward", null);
        _firmwareAction = Gio.SimpleAction.New("hardware-details", null);

        _ui = new UiBuilder(
            _body,
            SplitView,
            _twoColumnLayouts,
            _liveUpdates,
            Navigate,
            OpenSettings,
            () => _settingsAvailable);

        _navigationEntries =
        [
            ("overview", Translate("Summary"), "system-view-overview-symbolic"),
            ("processor", Translate("Processor"), "system-view-processor-symbolic"),
            ("mainboard", Translate("Mainboard"), "system-view-mainboard-symbolic"),
            ("memory", Translate("Memory"), "system-view-memory-symbolic"),
            ("graphics", Translate("Graphics"), "system-view-graphics-symbolic"),
            ("audio", Translate("Audio"), "system-view-audio-symbolic"),
            ("drives", Translate("Drives"), "system-view-drive-symbolic"),
            ("monitors", Translate("Monitors"), "system-view-display-symbolic"),
            ("video", Translate("Cameras"), "system-view-camera-symbolic"),
            ("inputs", Translate("Input Devices"), "system-view-keyboard-symbolic"),
            ("printers", Translate("Printers"), "system-view-printer-symbolic"),
            ("system", Translate("Operating System"), "system-view-system-symbolic"),
            ("network", Translate("Network"), "system-view-network-symbolic"),
            ("bluetooth", Translate("Bluetooth"), "system-view-bluetooth-symbolic"),
            ("power", Translate("Power"), "system-view-battery-symbolic"),
            ("sensors", Translate("Sensors"), "system-view-temperature-symbolic"),
        ];

        UpdateDialogs.InstallCss();
        SetupActions(app);
        BuildLayout();
        SetupBreakpoint();

        Window.OnCloseRequest += (_, _) =>
        {
            _closed = true;
            _firmwareQuery?.Cancel();
            _updateCheckCts?.Cancel();
            _updateInstallCts?.Cancel();
            return false;
        };

        var firstRow = NavigationList.GetRowAtIndex(0);
        if (firstRow is not null)
        {
            NavigationList.SelectRow(firstRow);
        }

        Reload();
        ScheduleDailyUpdateCheck();
        ScheduleAutoCliCommandSync();

        GLib.Functions.TimeoutAddSeconds(GLib.Constants.PRIORITY_DEFAULT, 1, () =>
        {
            if (_closed)
            {
                return false;
            }

            RefreshLive();
            return true;
        });
    }

    private void BuildLayout()
    {
        var header = Adw.HeaderBar.New();
        header.SetTitleWidget(_subtitle);
        header.SetShowStartTitleButtons(false);

        var sidebarHeader = Adw.HeaderBar.New();
        sidebarHeader.SetShowEndTitleButtons(false);
        sidebarHeader.AddCssClass("flat");
        sidebarHeader.SetTitleWidget(Gtk.Box.New(Gtk.Orientation.Horizontal, 0));

        var sidebarControls = CreateNavigationControls();
        sidebarControls.SetName("sidebar-controls");
        sidebarHeader.PackStart(sidebarControls);

        var contentControls = CreateNavigationControls();
        contentControls.SetName("content-controls");
        header.PackStart(contentControls);

        void UpdateControlsVisibility() =>
            contentControls.SetVisible(SplitView.GetCollapsed() || !SplitView.GetShowSidebar());

        SplitView.OnNotify += (_, args) =>
        {
            var propName = args.Pspec.GetName();
            if (propName == "show-sidebar")
            {
                UpdateControlsVisibility();
            }
            else if (propName == "collapsed")
            {
                var collapsed = SplitView.GetCollapsed();
                _subtitle.SetVisible(!collapsed);
                foreach (var columns in _twoColumnLayouts)
                {
                    columns.SetMinChildrenPerLine(collapsed ? 1u : 2u);
                }

                UpdateControlsVisibility();
            }
        };
        UpdateControlsVisibility();

        var copyButton = Gtk.MenuButton.New();
        copyButton.SetIconName("system-view-copy-symbolic");
        copyButton.SetTooltipText(Translate("Copy system information"));
        copyButton.SetPrimary(true);
        var copyModel = Gio.Menu.New();
        copyModel.Append(Translate("Copy summary"), "win.copy-overview");
        copyModel.Append(Translate("Copy all information"), "win.copy-all");
        copyButton.SetMenuModel(copyModel);

        var menu = Gtk.MenuButton.New();
        menu.SetIconName("system-view-menu-symbolic");
        menu.SetTooltipText(Translate("Main menu"));
        menu.SetPrimary(true);
        var model = Gio.Menu.New();
        model.Append(Translate("CLI Command…"), "win.cli-command");
        if (_updateRuntime != RuntimeKind.Flatpak || _softwareCenter is not null)
        {
            model.Append(Translate("Check for Updates"), "win.check-updates");
        }

        model.Append(Translate("About System View"), "win.about");
        model.Append(Translate("Close"), "win.close");
        menu.SetMenuModel(model);

        var refreshButton = Gtk.Button.NewFromIconName("system-view-refresh-symbolic");
        refreshButton.SetTooltipText(Translate("Refresh view"));
        refreshButton.AddCssClass("flat");
        refreshButton.SetActionName("win.refresh");

        header.PackEnd(menu);
        header.PackEnd(copyButton);
        header.PackEnd(refreshButton);

        BuildNavigation();

        var sidebar = Gtk.ScrolledWindow.New();
        sidebar.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        sidebar.SetChild(NavigationList);

        var sidebarToolbar = Adw.ToolbarView.New();
        sidebarToolbar.AddCssClass("sidebar");
        sidebarToolbar.AddTopBar(sidebarHeader);
        sidebarToolbar.SetContent(sidebar);

        SplitView.SetSidebar(sidebarToolbar);
        SplitView.SetMinSidebarWidth(210.0);
        SplitView.SetMaxSidebarWidth(260.0);

        _body.SetMarginTop(28);
        _body.SetMarginBottom(28);
        _body.SetMarginStart(20);
        _body.SetMarginEnd(20);

        var clamp = Adw.Clamp.New();
        clamp.SetMaximumSize(1200);
        clamp.SetTighteningThreshold(1200);
        clamp.SetChild(_body);

        _contentScroll.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        _contentScroll.SetChild(clamp);
        _contentScroll.SetVexpand(true);

        UnlockBanner.SetTitle(Translate("Some hardware details are locked"));
        UnlockBanner.SetUseMarkup(false);
        UnlockBanner.SetActionName("win.hardware-details");

        ToolsBanner.SetTitle(Translate("Some features need additional software"));
        ToolsBanner.SetButtonLabel(Translate("More information"));
        ToolsBanner.SetActionName("win.optional-tools");
        ToolsBanner.SetUseMarkup(false);
        UiBuilder.StyleBannerButton(ToolsBanner, "suggested-action");

        UpdateBanner.SetName("update-banner");
        UpdateBanner.SetUseMarkup(false);
        UpdateBanner.SetRevealed(false);
        UpdateBanner.OnButtonClicked += (_, _) =>
        {
            if (_pendingUpdate is not null)
            {
                OpenUpdateDialog(_pendingUpdate);
            }
        };
        UiBuilder.StyleBannerButton(UpdateBanner, "suggested-action");

        var page = Gtk.Box.New(Gtk.Orientation.Vertical, 0);
        page.Append(UnlockBanner);
        page.Append(ToolsBanner);
        page.Append(UpdateBanner);
        page.Append(_contentScroll);

        var toolbar = Adw.ToolbarView.New();
        toolbar.AddTopBar(header);
        toolbar.SetContent(page);

        SplitView.SetContent(toolbar);
        _toastOverlay.SetChild(SplitView);
        Window.SetContent(_toastOverlay);
    }

    private void SetupBreakpoint()
    {
        var condition = Adw.BreakpointCondition.NewLength(
            Adw.BreakpointConditionLengthType.MaxWidth,
            860.0,
            Adw.LengthUnit.Px);
        var breakpoint = Adw.Breakpoint.New(condition);
        breakpoint.AddSetter(SplitView, "collapsed", new GObject.Value(true));
        Window.AddBreakpoint(breakpoint);
    }

    private Gtk.Box CreateNavigationControls()
    {
        var controls = Gtk.Box.New(Gtk.Orientation.Horizontal, 0);

        var toggle = Gtk.ToggleButton.New();
        toggle.SetIconName("system-view-sidebar-symbolic");
        toggle.SetTooltipText(Translate("Toggle sidebar"));
        toggle.AddCssClass("flat");
        toggle.SetActive(SplitView.GetShowSidebar());
        toggle.OnToggled += (_, _) => SplitView.SetShowSidebar(toggle.GetActive());
        SplitView.OnNotify += (_, args) =>
        {
            if (args.Pspec.GetName() == "show-sidebar")
            {
                var show = SplitView.GetShowSidebar();
                if (toggle.GetActive() != show)
                {
                    toggle.SetActive(show);
                }
            }
        };
        controls.Append(toggle);

        var back = Gtk.Button.NewFromIconName("system-view-previous-symbolic");
        back.AddCssClass("flat");
        back.SetTooltipText(Translate("Back"));
        back.SetActionName("win.back");
        controls.Append(back);

        var forward = Gtk.Button.NewFromIconName("system-view-next-symbolic");
        forward.AddCssClass("flat");
        forward.SetTooltipText(Translate("Forward"));
        forward.SetActionName("win.forward");
        controls.Append(forward);

        return controls;
    }

    private void SetupActions(Gtk.Application app)
    {
        _backAction.SetEnabled(false);
        _forwardAction.SetEnabled(false);
        _backAction.OnActivate += (_, _) => MoveHistory(-1);
        _forwardAction.OnActivate += (_, _) => MoveHistory(1);
        Window.AddAction(_backAction);
        Window.AddAction(_forwardAction);
        app.SetAccelsForAction("win.back", ["<Alt>Left"]);
        app.SetAccelsForAction("win.forward", ["<Alt>Right"]);

        _refreshAction.OnActivate += (_, _) => Reload();
        Window.AddAction(_refreshAction);

        var cliCommand = Gio.SimpleAction.New("cli-command", null);
        cliCommand.OnActivate += (_, _) => CliCommandDialog.Present(Window, _cliCommandManager, () => _closed, ShowToast);
        Window.AddAction(cliCommand);

        var about = Gio.SimpleAction.New("about", null);
        about.OnActivate += (_, _) => UpdateDialogs.PresentAboutDialog(Window);
        Window.AddAction(about);

        var close = Gio.SimpleAction.New("close", null);
        close.OnActivate += (_, _) => Window.Close();
        Window.AddAction(close);

        var sidebar = Gio.SimpleAction.New("sidebar", null);
        sidebar.OnActivate += (_, _) => SplitView.SetShowSidebar(!SplitView.GetShowSidebar());
        Window.AddAction(sidebar);

        app.SetAccelsForAction("win.refresh", ["<Primary>r"]);
        app.SetAccelsForAction("win.sidebar", ["F9"]);
        app.SetAccelsForAction("win.about", ["F1"]);
        app.SetAccelsForAction("win.close", ["<Primary>w"]);

        _firmwareAction.SetEnabled(_firmware is null && IsUnlockAvailable());
        _firmwareAction.OnActivate += (_, _) => LoadFirmware();
        Window.AddAction(_firmwareAction);

        var toolsAction = Gio.SimpleAction.New("optional-tools", null);
        toolsAction.OnActivate += (_, _) => UpdateDialogs.PresentOptionalToolsDialog(Window, _files, _missingTools);
        Window.AddAction(toolsAction);

        var copyOverview = Gio.SimpleAction.New("copy-overview", null);
        copyOverview.OnActivate += (_, _) => CopySnapshot(all: false);
        Window.AddAction(copyOverview);

        var copyAll = Gio.SimpleAction.New("copy-all", null);
        copyAll.OnActivate += (_, _) => CopySnapshot(all: true);
        Window.AddAction(copyAll);

        var checkUpdates = Gio.SimpleAction.New("check-updates", null);
        checkUpdates.OnActivate += (_, _) => HandleCheckUpdatesAction();
        Window.AddAction(checkUpdates);
    }

    private void BuildNavigation()
    {
        NavigationList.AddCssClass("navigation-sidebar");
        NavigationList.SetSelectionMode(Gtk.SelectionMode.Single);
        NavigationList.SetMarginTop(8);

        NavigationList.SetHeaderFunc((row, _) =>
        {
            string? title = row.GetName() switch
            {
                "processor" => Translate("Hardware"),
                "monitors" => Translate("Peripherals"),
                "system" => Translate("System"),
                _ => null,
            };

            if (title is null)
            {
                row.SetHeader(null);
                return;
            }

            var label = Gtk.Label.New(title);
            label.AddCssClass("heading");
            label.AddCssClass("dim-label");
            label.SetXalign(0.0f);
            label.SetWrap(true);
            label.SetMarginTop(12);
            label.SetMarginBottom(4);
            label.SetMarginStart(12);
            label.SetMarginEnd(12);
            row.SetHeader(label);
        });

        foreach (var (id, title, icon) in _navigationEntries)
        {
            var row = Gtk.ListBoxRow.New();
            row.SetName(id);
            row.SetTooltipText(title);

            var box = Gtk.Box.New(Gtk.Orientation.Horizontal, 12);
            box.SetMarginTop(8);
            box.SetMarginBottom(8);
            box.SetMarginStart(8);
            box.SetMarginEnd(8);
            box.Append(Gtk.Image.NewFromIconName(icon));

            var caption = Gtk.Label.New(title);
            caption.SetWrap(true);
            caption.SetXalign(0.0f);
            box.Append(caption);

            row.SetChild(box);
            NavigationList.Append(row);
        }

        NavigationList.OnRowSelected += (_, args) =>
        {
            var row = args.Row;
            if (row is null)
            {
                return;
            }

            var rowName = row.GetName();
            if (!_historyTraversal && !(_historyIndex >= 0 && _history[_historyIndex] == rowName))
            {
                if (_historyIndex + 1 < _history.Count)
                {
                    _history.RemoveRange(_historyIndex + 1, _history.Count - (_historyIndex + 1));
                }

                _history.Add(rowName);
                _historyIndex = _history.Count - 1;
                UpdateHistoryActions();
            }

            _page = rowName;
            var match = _navigationEntries.FirstOrDefault(e => e.Id == _page);
            _subtitle.SetSubtitle(match.Title ?? string.Empty);
            Render();
            _contentScroll.GetVadjustment().SetValue(0.0);
        };

        NavigationList.OnRowActivated += (_, _) =>
        {
            if (SplitView.GetCollapsed())
            {
                SplitView.SetShowSidebar(false);
            }
        };
    }

    public void Navigate(string page)
    {
        var index = 0;
        while (NavigationList.GetRowAtIndex(index) is { } item)
        {
            if (item.GetName() == page)
            {
                NavigationList.SelectRow(item);
                if (SplitView.GetCollapsed())
                {
                    SplitView.SetShowSidebar(false);
                }

                return;
            }

            index++;
        }
    }

    private void UpdateHistoryActions()
    {
        _backAction.SetEnabled(_historyIndex > 0);
        _forwardAction.SetEnabled(_historyIndex >= 0 && _historyIndex < _history.Count - 1);
    }

    private void MoveHistory(int direction)
    {
        var index = _historyIndex + direction;
        if (index < 0 || index >= _history.Count)
        {
            return;
        }

        _historyIndex = index;
        _historyTraversal = true;
        try
        {
            Navigate(_history[index]);
        }
        finally
        {
            _historyTraversal = false;
        }

        UpdateHistoryActions();
    }

    public void Reload()
    {
        if (_loading || _closed)
        {
            return;
        }

        _generation++;
        _loading = true;
        _refreshAction.SetEnabled(false);

        Task.Run(() =>
        {
            (Snapshot Data, bool SettingsAvailable, IReadOnlyList<string> MissingTools, bool DiskViewAvailable)? payload = null;
            Exception? error = null;
            try
            {
                var connectivity = _networkLoader is not null ? _networkLoader() : NetworkDiscovery.Scan(_files, new SystemNetworkBus());
                var data = Inventory.Scan(
                    _files,
                    desktop: _desktopName ?? DesktopEnvironment.Detect(_files),
                    connectivity: connectivity,
                    runtime: _runtimeInfo);
                var drives = _driveHealthLoader is not null ? _driveHealthLoader(data.Drives) : DriveHealthDiscovery.Scan(data.Drives, new SystemNetworkBus());
                var graphics = _graphicsLoader is not null ? _graphicsLoader(data.Graphics) : GraphicsDiagnostics.Scan(data.Graphics);
                var monitors = _displayLoader is not null ? _displayLoader(data.Monitors) : DisplayConfig.Enrich(data.Monitors);
                var audioSession = _audioSessionLoader is not null ? _audioSessionLoader() : AudioSessionDiscovery.Scan();
                var printers = _printerLoader is not null ? _printerLoader() : PrinterDiscovery.Scan();
                var settingsAvailable = _settingsAvailabilityLoader is not null
                    ? _settingsAvailabilityLoader()
                    : (_settingsOpener is not null || SettingsAvailability.IsAvailable());
                var missingTools = _optionalToolsLoader is not null ? _optionalToolsLoader() : OptionalTools.Missing(_files);
                var diskViewAvailable = _diskViewAvailableLoader is not null ? _diskViewAvailableLoader() : DiskViewLauncher.IsAvailable();

                var enriched = data with
                {
                    Graphics = graphics,
                    Monitors = monitors,
                    Drives = drives,
                    AudioSession = audioSession,
                    Printers = printers,
                };
                payload = (enriched, settingsAvailable, missingTools, diskViewAvailable);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
            {
                if (_closed)
                {
                    return false;
                }

                _loading = false;
                _refreshAction.SetEnabled(true);
                if (payload is { } result)
                {
                    _snapshot = result.Data;
                    _settingsAvailable = result.SettingsAvailable;
                    _missingTools = result.MissingTools;
                    _diskViewAvailable = result.DiskViewAvailable;
                    Render();
                }
                else
                {
                    ClearBody();
                    var status = Adw.StatusPage.New();
                    status.SetIconName("system-view-warning-symbolic");
                    status.SetTitle(Translate("Could not read system information"));
                    status.SetDescription(error?.Message ?? Translate("Unknown"));
                    _body.Append(status);
                }

                return false;
            });
        });
    }

    private void RefreshLive()
    {
        if (_closed || _loading || _liveLoading || _snapshot is null)
        {
            return;
        }

        _liveLoading = true;
        var generation = _generation;
        var current = _snapshot;

        Task.Run(() =>
        {
            Snapshot? updated = null;
            try
            {
                updated = Inventory.LiveSnapshot(_files, current);
            }
            catch
            {
                updated = null;
            }

            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
            {
                if (_closed)
                {
                    return false;
                }

                _liveLoading = false;
                if (updated is not null && generation == _generation && !_loading)
                {
                    _snapshot = updated;
                    foreach (var updater in _liveUpdates)
                    {
                        updater(updated);
                    }
                }

                return false;
            });
        });
    }

    private void ClearBody()
    {
        while (_body.GetFirstChild() is { } child)
        {
            _body.Remove(child);
        }
    }

    private void LoadFirmware()
    {
        if (_closed || _firmwareQuery is not null || _firmware is not null || !IsUnlockAvailable())
        {
            return;
        }

        var query = new FirmwareQuery();
        _firmwareQuery = query;
        _firmwareAction.SetEnabled(false);
        _firmwareMessage = string.Empty;
        Render();

        var loader = _firmwareLoader;
        Task.Run(() =>
        {
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            using var reg = timeoutCts.Token.Register(query.Cancel);
            FirmwareResult result;
            try
            {
                result = loader is not null ? loader() : query.Run();
            }
            catch
            {
                result = new FirmwareResult();
            }

            var timedOut = timeoutCts.IsCancellationRequested;
            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
            {
                if (_closed)
                {
                    return false;
                }

                if (result.Details is not null)
                {
                    _firmware = result.Details;
                    _firmwareMessage = string.Empty;
                }
                else if (result.Cancelled && !timedOut)
                {
                    _firmwareMessage = Translate("Authentication cancelled.");
                }
                else
                {
                    _firmwareMessage = Translate("Hardware details could not be unlocked.");
                }

                _firmwareQuery = null;
                Render();
                return false;
            });
        });
    }

    private void CopySnapshot(bool all)
    {
        if (_snapshot is null)
        {
            return;
        }

        var report = all
            ? SnapshotExport.Full(_snapshot, _firmware, includeUnmatchedMemory: true)
            : SnapshotExport.Overview(_snapshot);
        var text = SnapshotExport.PlainText(report, details: all);
        Window.GetDisplay().GetClipboard().SetText(text);
    }

    private bool IsUnlockAvailable() => _firmwareLoader is not null || FirmwareQuery.IsAvailable();

    private void UpdateUnlockBanner()
    {
        _firmwareAction.SetEnabled(_firmware is null && _firmwareQuery is null && IsUnlockAvailable());
        UnlockBanner.SetRevealed(_snapshot is not null && _firmware is null && _page is "processor" or "memory" && !MissingToolsForPage());
        UnlockBanner.SetButtonLabel(_firmwareQuery is not null ? Translate("Unlocking…") : Translate("Unlock…"));
        UiBuilder.StyleBannerButton(UnlockBanner, "suggested-action");
    }

    private void AppendFirmwareStatus()
    {
        if (string.IsNullOrEmpty(_firmwareMessage))
        {
            return;
        }

        var status = Gtk.Label.New(_firmwareMessage);
        status.SetWrap(true);
        status.SetXalign(0.0f);
        _body.Append(status);
    }

    private bool MissingToolsForPage()
    {
        IEnumerable<string> relevant = _page switch
        {
            "overview" => _missingTools,
            "processor" or "memory" => ["dmidecode", "pkexec"],
            "graphics" => ["glxinfo", "vulkaninfo", "timeout"],
            "audio" => ["pactl", "timeout"],
            "printers" => ["libcups", "timeout"],
            _ => [],
        };
        return relevant.Any(tool => _missingTools.Contains(tool));
    }

    private void Render()
    {
        UpdateUnlockBanner();
        ToolsBanner.SetRevealed(_snapshot is not null && MissingToolsForPage());
        _liveUpdates.Clear();
        _twoColumnLayouts.Clear();
        ClearBody();

        if (_snapshot is null)
        {
            var loading = Adw.StatusPage.New();
            loading.SetIconName("system-view-computer-symbolic");
            loading.SetTitle(Translate("Reading system information…"));
            _body.Append(loading);
            return;
        }

        switch (_page)
        {
            case "overview":
                OverviewSection.Build(_ui, _snapshot);
                break;
            case "processor":
                HardwareSections.BuildProcessor(_ui, _snapshot, _firmware, AppendFirmwareStatus);
                break;
            case "mainboard":
                HardwareSections.BuildMainboard(_ui, _snapshot);
                break;
            case "graphics":
                HardwareSections.BuildGraphics(_ui, _snapshot);
                break;
            case "drives":
                HardwareSections.BuildDrives(_ui, _snapshot, _diskViewAvailable, _diskViewOpener);
                break;
            case "memory":
                HardwareSections.BuildMemory(_ui, _snapshot, _firmware, AppendFirmwareStatus);
                break;
            case "monitors":
                PeripheralSections.BuildMonitors(_ui, _snapshot);
                break;
            case "audio":
                PeripheralSections.BuildAudio(_ui, _snapshot);
                break;
            case "inputs":
                PeripheralSections.BuildInputs(_ui, _snapshot);
                break;
            case "video":
                PeripheralSections.BuildVideo(_ui, _snapshot);
                break;
            case "printers":
                PeripheralSections.BuildPrinters(_ui, _snapshot);
                break;
            case "network":
                SystemSections.BuildNetwork(_ui, _snapshot);
                break;
            case "bluetooth":
                SystemSections.BuildBluetooth(_ui, _snapshot);
                break;
            case "system":
                SystemSections.BuildSystem(_ui, _snapshot);
                break;
            case "power":
                SystemSections.BuildPower(_ui, _snapshot);
                break;
            case "sensors":
                SystemSections.BuildSensors(_ui, _snapshot);
                break;
        }
    }

    private void OpenSettings(string panel)
    {
        if (_settingsOpener is not null)
        {
            _settingsOpener(panel);
            return;
        }

        Task.Run(() =>
        {
            try
            {
                var bus = Gio.DBusConnection.Get(Gio.BusType.Session);
                var parameters = GLib.Variant.Parse(null, $"('launch-panel', [<('{panel}', @av [])>], @a{{sv}} {{}})", null, null);
                bus.CallSync(
                    "org.gnome.Settings",
                    "/org/gnome/Settings",
                    "org.gtk.Actions",
                    "Activate",
                    parameters,
                    null,
                    Gio.DBusCallFlags.None,
                    3_000,
                    null);
            }
            catch
            {
                // Ignore if GNOME Settings is unavailable.
            }
        });
    }

    private void ShowToast(string message)
    {
        var toast = Adw.Toast.New(message);
        toast.SetTimeout(4);
        _toastOverlay.AddToast(toast);
    }

    private void ScheduleDailyUpdateCheck()
    {
        if (!_autoCheckUpdates || _updateRuntime != RuntimeKind.AppImage)
        {
            return;
        }

        if (!Updater.IsCheckDue(_updateState.LastUpdateCheckAt()))
        {
            return;
        }

        TriggerUpdateCheck(manual: false);
    }

    public void HandleCheckUpdatesAction()
    {
        if (_updateRuntime == RuntimeKind.Flatpak)
        {
            if (_softwareCenter is not null && !_softwareCenterLauncher(_softwareCenter))
            {
                ShowToast(Translate("Could not open %{app}.", ("app", _softwareCenter.Name)));
            }

            return;
        }

        TriggerUpdateCheck(manual: true);
    }

    public void TriggerUpdateCheck(bool manual)
    {
        if (_checkingUpdates)
        {
            if (manual)
            {
                ShowToast(Translate("Checking for updates…"));
            }

            return;
        }

        _checkingUpdates = true;
        _updateCheckCts?.Cancel();
        var cts = new CancellationTokenSource();
        _updateCheckCts = cts;
        if (manual)
        {
            ShowToast(Translate("Checking for updates…"));
        }

        var checker = _updateChecker;
        Task.Run(() =>
        {
            UpdateCheckResult? result = null;
            Exception? error = null;
            try
            {
                result = checker(cts.Token);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
            {
                if (_closed)
                {
                    cts.Dispose();
                    return false;
                }

                _checkingUpdates = false;
                _updateCheckCts = null;

                if (result is not null)
                {
                    _updateState.RecordUpdateCheck();
                    if (result.UpdateAvailable && result.Release is { } rel)
                    {
                        _pendingUpdate = result;
                        UpdateBanner.SetTitle(Translate("Version %{version} is available", ("version", rel.Version)));
                        UpdateBanner.SetButtonLabel(Translate("Update…"));
                        UiBuilder.StyleBannerButton(UpdateBanner, "suggested-action");
                        UpdateBanner.SetRevealed(true);
                        if (manual)
                        {
                            OpenUpdateDialog(result);
                        }
                    }
                    else
                    {
                        _pendingUpdate = null;
                        UpdateBanner.SetRevealed(false);
                        if (manual)
                        {
                            ShowToast(Translate("System View is up to date (%{version}).", ("version", result.CurrentVersion)));
                        }
                    }
                }
                else if (manual && !cts.IsCancellationRequested)
                {
                    ShowToast(Translate("Could not check for updates: %{reason}", ("reason", error?.Message ?? string.Empty)));
                }

                cts.Dispose();
                return false;
            });
        });
    }

    private void OpenUpdateDialog(UpdateCheckResult result)
    {
        UpdateDialogs.PresentUpdateDialog(
            Window,
            result,
            () => _closed,
            _updateInstaller,
            _appRelauncher,
            cts => _updateInstallCts = cts,
            () =>
            {
                _pendingUpdate = null;
                UpdateBanner.SetRevealed(false);
            },
            ShowToast);
    }

    private void ScheduleAutoCliCommandSync()
    {
        if (!_autoInstallCliCommand)
        {
            return;
        }

        var manager = _cliCommandManager;
        _ = Task.Run(() => manager.SyncOnStartup());
    }
}
