using System.Text.Json;
using SystemView.Core.Discovery;
using SystemView.Core.Export;
using SystemView.Core.Json;
using SystemView.Core.Models;
using SystemView.Core.Updater;

namespace SystemView.Core.Cli;

public static class CliRunner
{
    public const string HelpText = """
        Usage: system-view [OPTION]

        With no options, open the graphical application.

          --help                       Show this help.
          --version                    Print the version number.
          --summary                    Print a compact system and hardware overview.
          --details                    Print a detailed report. When already running as root
                                       outside Flatpak, include available CPU and RAM firmware data.
          --format=text|json           Set the report format (default: text).
          --include-identifiers        Include host and device identifiers, network names
                                       and addresses, and audio and printer names (details only).
          --check-update               Check GitHub Releases for a newer System View version.
          --self-update                Download, SHA-256 verify, and replace the running AppImage.
          --yes                        Confirm --self-update without interactive prompts.
          --cli-command                Inspect or manage the 'system-view' shell command wrapper.
          --install                    Install or update 'system-view' in ~/.local/bin (with --cli-command).
          --system                     Target /usr/local/bin via pkexec (with --cli-command --install).
          --remove                     Remove managed 'system-view' wrapper(s) (with --cli-command).

        System View does not request elevated privileges for reports on the command line.

        Examples:
          system-view --summary
          system-view --details --format=json
          system-view --details --include-identifiers
          system-view --check-update --format=json
          system-view --self-update --yes
          system-view --cli-command --install
          system-view --cli-command --install --system
          system-view --cli-command --remove
        """;

    public static int Run(
        IReadOnlyList<string> args,
        TextWriter output,
        TextWriter error,
        Func<bool, Snapshot> scan,
        Func<FirmwareDetails?>? firmwareLoader = null,
        Func<UpdateCheckResult>? updateChecker = null,
        Func<UpdateReleaseInfo, string, Action<UpdateProgress>, string>? updateInstaller = null,
        CliCommandManager? cliCommandManager = null)
    {
        if (args.Count == 1 && args[0] == "--help")
        {
            output.WriteLine(HelpText);
            return 0;
        }

        if (args.Count == 1 && args[0] == "--version")
        {
            output.WriteLine(VersionInfo.Version);
            return 0;
        }

        string? report = null;
        string? format = null;
        var includeIdentifiers = false;
        string? updateMode = null;
        var assumeYes = false;
        var cliCommandMode = false;
        var cliInstall = false;
        var cliRemove = false;
        var cliSystem = false;

        foreach (var arg in args)
        {
            switch (arg)
            {
                case "--summary":
                case "--details":
                    if (report is not null)
                    {
                        return UsageError(error, "Choose exactly one of --summary and --details.");
                    }

                    report = arg;
                    break;
                case "--check-update":
                case "--self-update":
                    if (updateMode is not null)
                    {
                        return UsageError(error, "Choose only one of --check-update and --self-update.");
                    }

                    updateMode = arg;
                    break;
                case "--yes":
                    assumeYes = true;
                    break;
                case "--cli-command":
                    cliCommandMode = true;
                    break;
                case "--install":
                    cliInstall = true;
                    break;
                case "--remove":
                    cliRemove = true;
                    break;
                case "--system":
                    cliSystem = true;
                    break;
                case "--format=text":
                case "--format=json":
                    if (format is not null)
                    {
                        return UsageError(error, "Specify --format only once.");
                    }

                    format = arg;
                    break;
                case "--include-identifiers":
                    includeIdentifiers = true;
                    break;
                case "--help":
                case "--version":
                    return UsageError(error, $"{arg} must be used on its own.");
                default:
                    var message = arg.StartsWith("--format", StringComparison.Ordinal)
                        ? "Expected --format=text or --format=json."
                        : $"Unknown option or argument: \"{arg}\".";
                    return UsageError(error, message);
            }
        }

        if (cliCommandMode)
        {
            if (report is not null || updateMode is not null)
            {
                return UsageError(error, "--cli-command cannot be combined with report or update options.");
            }

            if (includeIdentifiers)
            {
                return UsageError(error, "--include-identifiers requires --details.");
            }

            if (assumeYes)
            {
                return UsageError(error, "--yes is only valid with --self-update.");
            }

            if (cliInstall && cliRemove)
            {
                return UsageError(error, "Cannot combine --install and --remove.");
            }

            if (cliSystem && !cliInstall)
            {
                return UsageError(error, "--system requires --install.");
            }

            return HandleCliCommand(
                cliInstall,
                cliRemove,
                cliSystem,
                format == "--format=json",
                output,
                error,
                cliCommandManager);
        }

        if (cliInstall || cliRemove || cliSystem)
        {
            return UsageError(error, "--install, --remove, and --system require --cli-command.");
        }

        if (updateMode is not null)
        {
            if (report is not null)
            {
                return UsageError(error, $"{updateMode} cannot be combined with {report}.");
            }

            if (includeIdentifiers)
            {
                return UsageError(error, "--include-identifiers requires --details.");
            }

            if (assumeYes && updateMode != "--self-update")
            {
                return UsageError(error, "--yes is only valid with --self-update.");
            }

            return HandleUpdateCommand(
                selfUpdate: updateMode == "--self-update",
                assumeYes: assumeYes,
                jsonMode: format == "--format=json",
                output: output,
                error: error,
                updateChecker: updateChecker,
                updateInstaller: updateInstaller);
        }

        if (assumeYes)
        {
            return UsageError(error, "--yes is only valid with --self-update.");
        }

        if (report is null)
        {
            return UsageError(error, "Choose --summary or --details.");
        }

        var details = report == "--details";
        if (includeIdentifiers && !details)
        {
            return UsageError(error, "--include-identifiers requires --details.");
        }

        try
        {
            var data = scan(details);
            var firmware = details ? firmwareLoader?.Invoke() : null;
            if (format == "--format=json")
            {
                output.WriteLine(details ? CliJson.SerializeDetails(data, includeIdentifiers, firmware) : CliJson.SerializeSummary(data));
            }
            else
            {
                output.WriteLine(FormatText(data, details, includeIdentifiers, firmware));
            }

            return 0;
        }
        catch (Exception ex)
        {
            error.WriteLine($"system-view: Could not produce the system report: \"{ex.Message}\"");
            return 1;
        }
    }

    private static int HandleUpdateCommand(
        bool selfUpdate,
        bool assumeYes,
        bool jsonMode,
        TextWriter output,
        TextWriter error,
        Func<UpdateCheckResult>? updateChecker,
        Func<UpdateReleaseInfo, string, Action<UpdateProgress>, string>? updateInstaller)
    {
        try
        {
            var result = updateChecker is not null ? updateChecker() : Updater.Updater.CheckForUpdate();
            if (updateChecker is null)
            {
                new UpdateState().RecordUpdateCheck();
            }

            if (!selfUpdate)
            {
                if (jsonMode)
                {
                    var rel = result.Release;
                    var payload = new CliUpdateCheckJson(
                        result.CurrentVersion,
                        rel?.Version,
                        result.UpdateAvailable,
                        result.Runtime.ToString().ToLowerInvariant(),
                        result.CanSelfUpdate,
                        rel?.ReleaseUrl,
                        rel?.AssetName,
                        rel?.Notes);
                    output.WriteLine(JsonSerializer.Serialize(payload, SystemViewJsonContext.Default.CliUpdateCheckJson));
                }
                else if (result.UpdateAvailable && result.Release is { } rel)
                {
                    output.WriteLine($"Update available: {result.CurrentVersion} -> {rel.Version}");
                    output.WriteLine($"Release: {rel.ReleaseUrl}");
                    if (result.CanSelfUpdate)
                    {
                        output.WriteLine("Run `system-view --self-update --yes` to download and install the AppImage update.");
                    }
                    else if (result.Runtime == RuntimeKind.Flatpak)
                    {
                        output.WriteLine($"Update via GNOME Software / Discover or `flatpak update {Updater.Updater.AppId}`.");
                    }
                }
                else
                {
                    output.WriteLine($"System View is up to date ({result.CurrentVersion}).");
                }

                return 0;
            }

            if (!result.UpdateAvailable || result.Release is not { } release)
            {
                if (jsonMode)
                {
                    var payload = new CliSelfUpdateUpToDateJson(false, result.CurrentVersion, "Already up to date");
                    output.WriteLine(JsonSerializer.Serialize(payload, SystemViewJsonContext.Default.CliSelfUpdateUpToDateJson));
                }
                else
                {
                    output.WriteLine($"System View is already up to date ({result.CurrentVersion}).");
                }

                return 0;
            }

            if (!result.CanSelfUpdate || string.IsNullOrEmpty(result.AppImagePath))
            {
                var msg = result.Runtime == RuntimeKind.Flatpak
                    ? $"Self-update is only available for AppImage builds. Update Flatpak with `flatpak update {Updater.Updater.AppId}`."
                    : result.Runtime != RuntimeKind.AppImage
                        ? $"Self-update is only available when running the AppImage package. Release URL: {release.ReleaseUrl}"
                        : $"Release {release.Version} does not provide a matching AppImage and SHA-256 asset.";
                error.WriteLine($"system-view: {msg}");
                return 1;
            }

            if (!assumeYes)
            {
                error.WriteLine($"system-view: Update {result.CurrentVersion} -> {release.Version} ready. Re-run with --yes to install non-interactively.");
                return 2;
            }

            void OnProgress(UpdateProgress prog)
            {
                if (!jsonMode && !string.IsNullOrEmpty(prog.Detail))
                {
                    output.WriteLine($"{prog.Stage}: {prog.Detail}");
                }
            }

            var updatedPath = updateInstaller is not null
                ? updateInstaller(release, result.AppImagePath, OnProgress)
                : Updater.Updater.InstallAppImageUpdate(release, result.AppImagePath, OnProgress);

            if (jsonMode)
            {
                var payload = new CliSelfUpdateInstalledJson(true, result.CurrentVersion, release.Version, updatedPath);
                output.WriteLine(JsonSerializer.Serialize(payload, SystemViewJsonContext.Default.CliSelfUpdateInstalledJson));
            }
            else
            {
                output.WriteLine($"Updated System View to {release.Version} ({updatedPath}). Restart to use the new version.");
            }

            return 0;
        }
        catch (UpdateException ex)
        {
            error.WriteLine($"system-view: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            error.WriteLine($"system-view: Update failed: {ex.Message}");
            return 1;
        }
    }

    private static int HandleCliCommand(
        bool installMode,
        bool removeMode,
        bool systemMode,
        bool jsonMode,
        TextWriter output,
        TextWriter error,
        CliCommandManager? cliCommandManager)
    {
        try
        {
            var manager = cliCommandManager ?? new CliCommandManager();
            CliCommandActionResult? actionResult = null;
            CliCommandStatus status;

            if (installMode)
            {
                actionResult = systemMode ? manager.InstallSystem() : manager.InstallUser();
                status = actionResult.Status;
            }
            else if (removeMode)
            {
                actionResult = manager.RemoveAll();
                status = actionResult.Status;
            }
            else
            {
                status = manager.InspectStatus();
            }

            if (jsonMode)
            {
                var dto = CliCommandManager.ToJson(status, actionResult);
                output.WriteLine(JsonSerializer.Serialize(dto, SystemViewJsonContext.Default.CliCommandStatusJson));
                return 0;
            }

            if (actionResult is not null)
            {
                output.WriteLine(actionResult.Message);
                if (installMode && !systemMode && !status.UserBinInPath)
                {
                    output.WriteLine($"Note: {Path.GetDirectoryName(status.UserPath)} is not currently in your PATH.");
                }

                return 0;
            }

            output.WriteLine($"Command:  {CliCommandManager.CommandName}");
            output.WriteLine($"Runtime:  {status.Runtime}");
            output.WriteLine($"User:     {FormatCliSlot(status.UserPath, status.UserInstalled, status.UserUpToDate, status.UserConflict)}");
            output.WriteLine($"System:   {FormatCliSlot(status.SystemPath, status.SystemInstalled, status.SystemUpToDate, status.SystemConflict)}");
            if (!status.UserBinInPath)
            {
                output.WriteLine($"PATH:     {Path.GetDirectoryName(status.UserPath)} is not in PATH");
            }

            return 0;
        }
        catch (CliCommandException ex)
        {
            var msg = ex.Cancelled ? "Authorization was cancelled." : ex.Message;
            error.WriteLine($"system-view: {msg}");
            return 1;
        }
        catch (Exception ex)
        {
            error.WriteLine($"system-view: {ex.Message}");
            return 1;
        }
    }

    private static string FormatCliSlot(string path, bool installed, bool upToDate, bool conflict)
    {
        if (conflict)
        {
            return $"external file at {path}";
        }

        if (!installed)
        {
            return $"not installed ({path})";
        }

        return upToDate ? $"installed ({path})" : $"outdated ({path})";
    }

    public static Snapshot Discover(bool details, LinuxFiles? files = null)
    {
        files ??= new LinuxFiles();
        var root = ProcessIdentity.GetEffectiveUid() == 0;
        var connectivity = details ? NetworkDiscovery.Scan(files, new SystemNetworkBus()) : new Connectivity();
        var data = Inventory.Scan(files, desktop: root ? string.Empty : DesktopEnvironment.Detect(files), connectivity: connectivity);
        if (!details)
        {
            return data;
        }

        return data with
        {
            Drives = DriveHealthDiscovery.Scan(data.Drives, new SystemNetworkBus()),
            Monitors = root ? data.Monitors : DisplayConfig.Enrich(data.Monitors),
            AudioSession = root ? new AudioSession() : AudioSessionDiscovery.Scan(),
            Printers = root ? new Printers() : PrinterDiscovery.Scan(),
        };
    }

    private static int UsageError(TextWriter error, string message)
    {
        error.WriteLine($"system-view: {message}\nTry 'system-view --help' for usage.");
        return 2;
    }

    private static string FormatText(Snapshot data, bool details, bool includeIdentifiers, FirmwareDetails? firmware)
    {
        var report = details
            ? SnapshotExport.Full(
                includeIdentifiers ? data : WithoutIdentifiers(data),
                firmware,
                includeIdentifiers: includeIdentifiers,
                includeMonitorSerial: includeIdentifiers,
                includeUnmatchedMemory: true)
            : SnapshotExport.Overview(data with { Hostname = string.Empty }, includeNetwork: false);
        return SnapshotExport.PlainText(report, details);
    }

    private static Snapshot WithoutIdentifiers(Snapshot data)
    {
        var network = data.Connectivity.Devices
            .Select(d => d with { Connection = string.Empty, Ssid = string.Empty, Bssid = string.Empty, Mac = string.Empty, PermanentMac = string.Empty })
            .ToList();
        var bluetooth = data.Connectivity.Bluetooth
            .Select(a => a with
            {
                Name = string.Empty,
                Address = string.Empty,
                Devices = a.Devices.Select(d => d with { Name = string.Empty, Address = string.Empty }).ToList(),
            })
            .ToList();
        return data with
        {
            Hostname = string.Empty,
            Connectivity = new Connectivity(network, bluetooth),
            AudioSession = new AudioSession(Server: data.AudioSession.Server),
        };
    }
}
