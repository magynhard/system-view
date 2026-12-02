require "./version"
require "./cli_json"
require "./export"
require "./desktop"
require "./display_config"
require "./audio_session"
require "./updater"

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
      --check-update               Check GitHub Releases for a newer System View version.
      --self-update                Download, SHA-256 verify, and replace the running AppImage.
      --yes                        Confirm --self-update without interactive prompts.

    System View does not request elevated privileges for reports on the command line.

    Examples:
      system-view --summary
      system-view --details --format=json
      system-view --details --include-identifiers
      system-view --check-update --format=json
      system-view --self-update --yes
    TEXT

  def run(
    args : Array(String),
    output : IO,
    error : IO,
    *,
    firmware_loader : Proc(FirmwareDetails?)? = nil,
    update_checker : Proc(UpdateCheckResult)? = nil,
    update_installer : Proc(UpdateReleaseInfo, String, Proc(UpdateProgress, Nil), String)? = nil,
    &scan : Bool -> Snapshot
  ) : Int32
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
    update_mode : String? = nil
    assume_yes = false
    args.each do |arg|
      case arg
      when "--summary", "--details"
        return usage_error(error, "Choose exactly one of --summary and --details.") if report
        report = arg
      when "--check-update", "--self-update"
        return usage_error(error, "Choose only one of --check-update and --self-update.") if update_mode
        update_mode = arg
      when "--yes"
        assume_yes = true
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

    if update_mode
      return usage_error(error, "#{update_mode} cannot be combined with #{report}.") if report
      return usage_error(error, "--include-identifiers requires --details.") if include_identifiers
      return usage_error(error, "--yes is only valid with --self-update.") if assume_yes && update_mode != "--self-update"
      json_mode = format == "--format=json"
      return handle_update_command(
        update_mode == "--self-update",
        assume_yes,
        json_mode,
        output,
        error,
        update_checker,
        update_installer
      )
    end

    return usage_error(error, "--yes is only valid with --self-update.") if assume_yes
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

  private def handle_update_command(
    self_update : Bool,
    assume_yes : Bool,
    json_mode : Bool,
    output : IO,
    error : IO,
    update_checker : Proc(UpdateCheckResult)?,
    update_installer : Proc(UpdateReleaseInfo, String, Proc(UpdateProgress, Nil), String)?,
  ) : Int32
    result = update_checker ? update_checker.call : Updater.check_for_update
    UpdateState.new.record_update_check unless update_checker

    unless self_update
      if json_mode
        rel = result.release
        payload = {
          "current_version"  => result.current_version,
          "latest_version"   => rel.try(&.version),
          "update_available" => result.update_available,
          "runtime"          => result.runtime.to_s.downcase,
          "can_self_update"  => result.can_self_update?,
          "release_url"      => rel.try(&.release_url),
          "asset_name"       => rel.try(&.asset_name),
          "notes"            => rel.try(&.notes),
        }
        output.puts payload.to_json
      elsif result.update_available && (rel = result.release)
        output.puts "Update available: #{result.current_version} -> #{rel.version}"
        output.puts "Release: #{rel.release_url}"
        if result.can_self_update?
          output.puts "Run `system-view --self-update --yes` to download and install the AppImage update."
        elsif result.runtime.flatpak?
          output.puts "Update via GNOME Software / Discover or `flatpak update #{Updater::APP_ID}`."
        end
      else
        output.puts "System View is up to date (#{result.current_version})."
      end
      return 0
    end

    unless result.update_available && (rel = result.release)
      if json_mode
        output.puts({"updated" => false, "current_version" => result.current_version, "message" => "Already up to date"}.to_json)
      else
        output.puts "System View is already up to date (#{result.current_version})."
      end
      return 0
    end

    unless result.can_self_update? && (appimage_path = result.appimage_path)
      msg = if result.runtime.flatpak?
              "Self-update is only available for AppImage builds. Update Flatpak with `flatpak update #{Updater::APP_ID}`."
            elsif !result.runtime.app_image?
              "Self-update is only available when running the AppImage package. Release URL: #{rel.release_url}"
            else
              "Release #{rel.version} does not provide a matching AppImage and SHA-256 asset."
            end
      error.puts "system-view: #{msg}"
      return 1
    end

    unless assume_yes
      error.puts "system-view: Update #{result.current_version} -> #{rel.version} ready. Re-run with --yes to install non-interactively."
      return 2
    end

    on_progress = ->(prog : UpdateProgress) {
      output.puts "#{prog.stage}: #{prog.detail}" unless json_mode || prog.detail.empty?
    }
    updated_path = if installer = update_installer
                     installer.call(rel, appimage_path, on_progress)
                   else
                     Updater.install_appimage_update(rel, appimage_path) do |prog|
                       on_progress.call(prog)
                     end
                   end

    if json_mode
      output.puts({
        "updated"          => true,
        "previous_version" => result.current_version,
        "new_version"      => rel.version,
        "appimage_path"    => updated_path,
      }.to_json)
    else
      output.puts "Updated System View to #{rel.version} (#{updated_path}). Restart to use the new version."
    end
    0
  rescue ex : UpdateError
    error.puts "system-view: #{ex.message}"
    1
  rescue ex : Exception
    error.puts "system-view: Update failed: #{ex.message}"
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
