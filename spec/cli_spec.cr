require "spec"
require "./support/fixture_files"
require "../src/cli"

private def cli_snapshot : SystemView::Snapshot
  data = SystemView::Inventory.scan(FixtureFiles.new, connectivity: SystemView::Connectivity.new)
  address = SystemView::NetworkAddress.new(addresses: ["192.0.2.10/24"], gateway: "192.0.2.1",
    dns: ["192.0.2.53"], domains: ["private.example"], available: true)
  network = SystemView::NetworkDevice.new("wlan0", "wifi", name: "Example Wireless Card", ipv4: address,
    mac: "02:00:00:00:00:01", permanent_mac: "02:00:00:00:00:02",
    connection: "My Profile", ssid: "My Wi-Fi", bssid: "02:00:00:00:00:03")
  device = SystemView::BluetoothDevice.new("My Phone", "02:00:00:00:00:04", connected: true, paired: true)
  adapter = SystemView::BluetoothAdapter.new("hci0", name: "My Bluetooth", address: "02:00:00:00:00:05", devices: [device])
  data.copy_with(hostname: "private-host",
    monitors: [data.monitors.first.copy_with(serial: "SERIAL-123")],
    connectivity: SystemView::Connectivity.new([network], [adapter]),
    audio_session: SystemView::AudioSession.new(server: "PipeWire", output: "My Speakers", input: "My Microphone"),
    printers: SystemView::Printers.new(["My_Printer"], available: true))
end

private def cli_call(args : Array(String), *, firmware_loader : Proc(SystemView::FirmwareDetails?)? = nil, &scan : Bool -> SystemView::Snapshot)
  output = IO::Memory.new
  error = IO::Memory.new
  status = SystemView::CLI.run(args, output, error, firmware_loader: firmware_loader, &scan)
  {status, output.to_s, error.to_s}
end

describe SystemView::CLI do
  it "prints only the version and shows all public options in help without discovery" do
    cli_call(["--version"]) { raise "unexpected scan" }.should eq({0, "#{SystemView::VERSION}\n", ""})
    status, help, error = cli_call(["--help"]) { raise "unexpected scan" }
    status.should eq(0)
    error.should be_empty
    %w(--help --version --summary --details --format=text|json --include-identifiers).each do |flag|
      help.should contain(flag)
    end
    help.should_not contain(SystemView::PrinterDiscovery::HELPER_ARGUMENT)
  end

  it "rejects invalid combinations and operands before discovery" do
    [
      ["--all"], ["--format=json"], ["--include-identifiers"], ["--summary", "--details"],
      ["--summary", "--include-identifiers"], ["--details", "--format=yaml"],
      ["--details", "--format=text", "--format=json"], ["--summary", "cpu"], ["--help", "--version"],
    ].each do |args|
      status, output, error = cli_call(args) { raise "unexpected scan" }
      status.should eq(2)
      output.should be_empty
      error.should contain("Try 'system-view --help'")
    end
  end

  it "reports discovery errors on stderr with a distinct status" do
    status, output, error = cli_call(["--details", "--format=json"]) { raise "unreadable inventory" }
    status.should eq(1)
    output.should be_empty
    error.should contain("unreadable inventory")
  end

  it "writes a compact overview in text by default or as typed JSON" do
    status, text, error = cli_call(["--summary"]) do |details|
      details.should be_false
      cli_snapshot
    end
    status.should eq(0)
    error.should be_empty
    text.should start_with("System View — Summary\n=====================\n\nHardware summary\n----------------\n\n")
    text.should contain("  Processor: Example CPU 9000\n    - 2 cores · 4 threads")
    text.should contain("\n\nSystem\n------\n\n  Operating System:")
    text.should_not contain("**")
    text.should_not contain("private-host")
    text.should_not contain("Example Wireless Card")
    cli_call(["--summary", "--format=text"]) { cli_snapshot }.should eq({0, text, ""})

    status, output, error = cli_call(["--format=json", "--summary"]) { cli_snapshot }
    status.should eq(0)
    error.should be_empty
    json = JSON.parse(output)
    json["schema_version"].as_i.should eq(1)
    json["report"].as_s.should eq("summary")
    json["processor"]["cores"].as_i.should eq(2)
    json["memory"]["installed_bytes"].as_i64.should eq(cli_snapshot.memory.installed.to_i64)
    json["network"]?.should be_nil
    json["system"]["hostname"]?.should be_nil
  end

  it "underlines detail groups and indents subgroup headings and values" do
    status, text, error = cli_call(["--details"]) { cli_snapshot }
    status.should eq(0)
    error.should be_empty
    text.should start_with("System View — Detailed report\n=============================\n\nGraphics\n--------\n\n")
    text.should contain("\n\nProcessor\n---------\n\n  Identification\n    Model: Example CPU 9000")
    text.should contain("\n\n  Clock speed\n    Base clock:")
    text.should contain("\n\n    PCI and driver\n      PCI ID:")
    text.should contain("\n\nMonitors\n--------\n\n  Monitor 1\n    Manufacturer:")
  end

  it "shows identifying fields only when asked, in either format" do
    sensitive = [
      "private-host", "SERIAL-123", "192.0.2.10/24", "192.0.2.1", "192.0.2.53", "private.example",
      "02:00:00:00:00:01", "02:00:00:00:00:02", "02:00:00:00:00:03", "02:00:00:00:00:04", "02:00:00:00:00:05",
      "My Profile", "My Wi-Fi", "My Phone", "My Bluetooth", "My Speakers", "My Microphone", "My_Printer",
    ]
    %w(text json).each do |format|
      args = ["--details", "--format=#{format}"]
      status, plain, error = cli_call(args) do |details|
        details.should be_true
        cli_snapshot
      end
      status.should eq(0)
      error.should be_empty
      status, identified, error = cli_call(args + ["--include-identifiers"]) { cli_snapshot }
      status.should eq(0)
      error.should be_empty
      sensitive.each do |value|
        plain.should_not contain(value)
        identified.should contain(value)
      end
      plain.should contain("Example Wireless Card")
      if format == "json"
        report = JSON.parse(plain)
        report["report"].as_s.should eq("details")
        report["network"][0]["ipv4"]["addresses"]?.should be_nil
        report["monitors"][0]["serial"]?.should be_nil
        report["printers"]["count"].as_i.should eq(1)
        JSON.parse(identified)["network"][0]["ipv4"]["addresses"][0].as_s.should eq("192.0.2.10/24")
      else
        plain.should_not contain("IP addresses")
        plain.should contain("Detected printers: 1")
      end
    end
  end

  it "does not emit terminal control characters in text" do
    _, text, _ = cli_call(["--summary"]) { cli_snapshot.copy_with(os: "Example\e[31m OS") }
    text.should_not contain("\e")
  end

  it "adds available CPU and RAM firmware data to details without exposing identifiers" do
    fixture = <<-DMI
      Handle 0x0016, DMI type 4, 48 bytes
      \tSocket Designation: AM4
      \tVoltage: 1.1 V
      \tExternal Clock: 100 MHz
      Handle 0x0017, DMI type 17, 40 bytes
      \tLocator: DIMM 99
      \tConfigured Voltage: 1.200 V
      \tSerial Number: private-dimm
      DMI
    loader = -> : SystemView::FirmwareDetails? { SystemView::Firmware.parse(fixture) }
    status, text, error = cli_call(["--details"], firmware_loader: loader) { cli_snapshot }
    status.should eq(0)
    error.should be_empty
    text.should contain("Socket: AM4")
    text.should contain("Location: DIMM 99\n    Voltage: 1.200 V")
    text.should_not contain("private-dimm")
    text.should_not contain("private-host")

    args = ["--details", "--format=json"]
    _, output, _ = cli_call(args, firmware_loader: loader) { cli_snapshot }
    json = JSON.parse(output)
    json["firmware"]["processors"][0]["external_clock_mhz"].as_f.should eq(100.0)
    json["firmware"]["memory"][0]["voltage_volts"].as_f.should eq(1.2)
    output.should_not contain("private-dimm")
    output.should_not contain("private-host")
    _, output, _ = cli_call(args) { cli_snapshot }
    JSON.parse(output)["firmware"]?.should be_nil
  end

  it "does not query firmware for summary, help or version" do
    loader = -> : SystemView::FirmwareDetails? { raise "unexpected firmware query" }
    %w(--summary --help --version).each do |flag|
      cli_call([flag], firmware_loader: loader) { cli_snapshot }[0].should eq(0)
    end
  end

  it "supports --check-update and --self-update non-interactively without running hardware discovery" do
    rel = SystemView::UpdateReleaseInfo.new(
      version: "0.4.6",
      tag_name: "0.4.6",
      release_url: "https://github.com/magynhard/system-view.cr/releases/tag/0.4.6",
      notes: "Updater notes",
      asset_name: "System_View-0.4.6-x86_64.AppImage",
      asset_url: "https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.AppImage",
      sha256_url: "https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.AppImage.sha256",
      asset_size: 1024_u64
    )
    check_res = SystemView::UpdateCheckResult.new(
      current_version: "0.4.5",
      update_available: true,
      release: rel,
      runtime: SystemView::RuntimeKind::AppImage,
      appimage_path: "/tmp/System_View-0.4.5-x86_64.AppImage"
    )
    checker = -> { check_res }

    out_io = IO::Memory.new
    err_io = IO::Memory.new
    status = SystemView::CLI.run(["--check-update", "--format=json"], out_io, err_io, update_checker: checker) { raise "unexpected scan" }
    status.should eq(0)
    err_io.to_s.should be_empty
    parsed = JSON.parse(out_io.to_s)
    parsed["update_available"].as_bool.should be_true
    parsed["latest_version"].as_s.should eq("0.4.6")
    parsed["can_self_update"].as_bool.should be_true

    # Without --yes, --self-update refuses non-interactive replacement
    out_no = IO::Memory.new
    err_no = IO::Memory.new
    status = SystemView::CLI.run(["--self-update"], out_no, err_no, update_checker: checker) { raise "unexpected scan" }
    status.should eq(2)
    err_no.to_s.should contain("--yes")

    # With --yes, --self-update installs and emits JSON result
    installed_target : String? = nil
    installer = ->(_r : SystemView::UpdateReleaseInfo, target : String, _cb : Proc(SystemView::UpdateProgress, Nil)) {
      installed_target = target
      target
    }
    out_yes = IO::Memory.new
    err_yes = IO::Memory.new
    status = SystemView::CLI.run(["--self-update", "--yes", "--format=json"], out_yes, err_yes, update_checker: checker, update_installer: installer) { raise "unexpected scan" }
    status.should eq(0)
    installed_target.should eq("/tmp/System_View-0.4.5-x86_64.AppImage")
    JSON.parse(out_yes.to_s)["updated"].as_bool.should be_true
  end
end
