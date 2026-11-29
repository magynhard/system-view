require "libadwaita"
require "./i18n"
require "./metadata"
require "./app"
require "./cli"

if ARGV == [SystemView::PrinterDiscovery::HELPER_ARGUMENT]
  exit 1 if LibSystemViewIdentity.geteuid == 0
  names = SystemView::PrinterDiscovery.cups_names
  exit 1 unless names
  puts names.to_json
elsif ARGV.empty?
  if LibSystemViewIdentity.geteuid == 0
    STDERR.puts "system-view: Start the graphical application without sudo. Use --details for a privileged report."
    exit 1
  end
  exit(SystemView::GtkRuntime.run(SystemView::App.new))
else
  exit(SystemView::CLI.run(ARGV, STDOUT, STDERR, firmware_loader: -> { SystemView::FirmwareQuery.read_as_root }) do |details|
    SystemView::CLI.discover(details)
  end)
end
