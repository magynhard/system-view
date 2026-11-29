require "./version"
require "./cli_json"
require "./export"
require "./desktop"
require "./display_config"
require "./audio_session"

module SystemView::CLI
  extend self

  HELP = <<-TEXT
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

    System View does not request elevated privileges on the command line.

    Examples:
      system-view --summary
      system-view --details --format=json
      system-view --details --include-identifiers
    TEXT

  def run(args : Array(String), output : IO, error : IO, *, firmware_loader : Proc(FirmwareDetails?)? = nil, &scan : Bool -> Snapshot) : Int32
    case args
    when ["--help"]
      output.puts HELP
      return 0
    when ["--version"]
      output.puts VERSION
      return 0
    end

    report = nil
    format = nil
    include_identifiers = false
    args.each do |arg|
      case arg
      when "--summary", "--details"
        return usage_error(error, "Choose exactly one of --summary and --details.") if report
        report = arg
      when "--format=text", "--format=json"
        return usage_error(error, "Specify --format only once.") if format
        format = arg
      when "--include-identifiers"
        include_identifiers = true
      when "--help", "--version"
        return usage_error(error, "#{arg} must be used on its own.")
      else
        message = arg.starts_with?("--format") ? "Expected --format=text or --format=json." : "Unknown option or argument: #{arg.inspect}."
        return usage_error(error, message)
      end
    end
    return usage_error(error, "Choose --summary or --details.") unless report
    details = report == "--details"
    return usage_error(error, "--include-identifiers requires --details.") if include_identifiers && !details

    data = scan.call(details)
    firmware = firmware_loader.try(&.call) if details
    if format == "--format=json"
      output.puts(details ? CLIJSON.details(data, include_identifiers, firmware).to_json : CLIJSON.summary(data).to_json)
    else
      output.puts text(data, details, include_identifiers, firmware)
    end
    0
  rescue ex : Exception
    error.puts "system-view: Could not produce the system report: #{ex.message.to_s.inspect}"
    1
  end

  def discover(details : Bool, files = LinuxFiles.new) : Snapshot
    root = LibSystemViewIdentity.geteuid == 0
    connectivity = details ? NetworkDiscovery.scan(files, SystemNetworkBus.new) : Connectivity.new
    data = Inventory.scan(files, desktop: root ? "" : DesktopEnvironment.detect(files), connectivity: connectivity)
    return data unless details
    data.copy_with(
      drives: DriveHealthDiscovery.scan(data.drives, SystemNetworkBus.new),
      monitors: root ? data.monitors : DisplayConfig.enrich(data.monitors),
      audio_session: root ? AudioSession.new : AudioSessionDiscovery.scan,
      printers: root ? Printers.new : PrinterDiscovery.scan
    )
  end

  private def usage_error(error : IO, message : String) : Int32
    error.puts "system-view: #{message}\nTry 'system-view --help' for usage."
    2
  end

  private def text(data : Snapshot, details : Bool, include_identifiers : Bool, firmware : FirmwareDetails?) : String
    report = if details
               SnapshotExport.full(include_identifiers ? data : without_identifiers(data), firmware,
                 include_identifiers: include_identifiers, include_monitor_serial: include_identifiers, include_unmatched_memory: true)
             else
               SnapshotExport.overview(data.copy_with(hostname: ""), include_network: false)
             end
    SnapshotExport.plain_text(report, details: details)
  end

  private def without_identifiers(data : Snapshot) : Snapshot
    network = data.connectivity.devices.map do |device|
      device.copy_with(connection: "", ssid: "", bssid: "", mac: "", permanent_mac: "")
    end
    bluetooth = data.connectivity.bluetooth.map do |adapter|
      adapter.copy_with(name: "", address: "", devices: adapter.devices.map(&.copy_with(name: "", address: "")))
    end
    data.copy_with(hostname: "", connectivity: Connectivity.new(network, bluetooth),
      audio_session: AudioSession.new(server: data.audio_session.server))
  end
end
