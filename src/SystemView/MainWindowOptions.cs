using SystemView.Core.Cli;
using SystemView.Core.Discovery;
using SystemView.Core.Models;
using SystemView.Core.Updater;

namespace SystemView;

public sealed class MainWindowOptions
{
    public LinuxFiles? Files { get; init; }
    public FirmwareDetails? Firmware { get; init; }
    public string? DesktopName { get; init; }
    public Func<FirmwareResult>? FirmwareLoader { get; init; }
    public Func<Connectivity>? NetworkLoader { get; init; }
    public Func<IReadOnlyList<GraphicsCard>, IReadOnlyList<GraphicsCard>>? GraphicsLoader { get; init; }
    public Func<IReadOnlyList<SystemView.Core.Models.Monitor>, IReadOnlyList<SystemView.Core.Models.Monitor>>? DisplayLoader { get; init; }
    public Func<IReadOnlyList<Drive>, IReadOnlyList<Drive>>? DriveHealthLoader { get; init; }
    public RuntimeInfo? RuntimeInfo { get; init; }
    public Func<AudioSession>? AudioSessionLoader { get; init; }
    public Action<string>? SettingsOpener { get; init; }
    public Func<Printers>? PrinterLoader { get; init; }
    public Func<bool>? SettingsAvailabilityLoader { get; init; }
    public Func<IReadOnlyList<string>>? OptionalToolsLoader { get; init; }
    public Func<bool>? DiskViewAvailableLoader { get; init; }
    public Action? DiskViewOpener { get; init; }
    public UpdateState? UpdateState { get; init; }
    public RuntimeKind? UpdateRuntime { get; init; }
    public SoftwareCenterInfo? SoftwareCenter { get; init; }
    public bool AutoCheckUpdates { get; init; } = true;
    public Func<CancellationToken, UpdateCheckResult>? UpdateChecker { get; init; }
    public Func<UpdateReleaseInfo, string, CancellationToken, Action<UpdateProgress>, string>? UpdateInstaller { get; init; }
    public Func<SoftwareCenterInfo, bool>? SoftwareCenterLauncher { get; init; }
    public Func<string, bool>? AppRelauncher { get; init; }
    public CliCommandManager? CliCommandManager { get; init; }
    public bool AutoInstallCliCommand { get; init; } = true;
}
