require "libadwaita"
require "../src/i18n"
require "../src/metadata"
require "../src/app"
require "../spec/support/fixture_files"
require "../spec/support/network_fixture"
require "../spec/support/display_fixture"

# Exercise real filesystem I/O in the discovery worker. In-memory fixtures alone
# cannot detect workers that lack Crystal's I/O execution context.
class IOFixtureFiles < FixtureFiles
  @cpuinfo_path = File.tempname("system-view-cpuinfo", nil)
  @clock = Atomic(Int32).new(2_800_000)
  @temperature = Atomic(Int32).new(42_500)

  def initialize
    super
    File.write(@cpuinfo_path, files["/proc/cpuinfo"])
  end

  def read(path : String) : String
    return File.read(@cpuinfo_path).strip if path == "/proc/cpuinfo"
    return @clock.get.to_s if path == "/sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq"
    return @temperature.get.to_s if path == "/sys/class/hwmon/hwmon0/temp1_input"
    super
  end

  def set_clock(value : String)
    @clock.set(value.to_i)
  end

  def set_temperature(value : Int32)
    @temperature.set(value)
  end

  def cleanup
    File.delete(@cpuinfo_path)
  end
end

def descendants(widget : Gtk::Widget) : Array(Gtk::Widget)
  result = [widget] of Gtk::Widget
  child = widget.first_child
  while child
    result.concat(descendants(child))
    child = child.next_sibling
  end
  result
end

def check(condition : Bool, message : String)
  raise message unless condition
  puts "PASS: #{message}"
end

def screenshot(window : Gtk::Window, name : String)
  snapshot = Gtk::Snapshot.new
  Gtk::WidgetPaintable.new(window).snapshot(snapshot, window.width.to_f64, window.height.to_f64)
  texture = window.renderer.not_nil!.render_texture(snapshot.to_node.not_nil!, nil)
  check(texture.save_to_png("build/#{name}.png"), "screenshot #{name}")
end

SystemView::I18n.setup
gtk_thread = Thread.current
app = SystemView::App.new
factory = -> do
  SystemView::RESOURCE._register
  Gtk::IconTheme.for_display(Gdk::Display.default.not_nil!).add_resource_path("/de/magynhard/SystemView/icons")
  icon_theme = Gtk::IconTheme.for_display(Gdk::Display.default.not_nil!)
  {"graphics", "processor", "mainboard", "memory", "overview", "drive", "display", "audio", "camera", "keyboard", "network", "bluetooth", "system", "battery", "temperature", "printer", "desktop", "clock", "speakers", "microphone", "copy", "menu", "refresh", "sidebar", "previous", "next", "warning", "computer"}.each do |name|
    icon = icon_theme.lookup_icon("system-view-#{name}-symbolic", nil, 16, 1, Gtk::TextDirection::None, Gtk::IconLookupFlags::None)
    check(icon.file.try(&.uri).try(&.includes?("/icons/scalable/actions/system-view-#{name}-symbolic.svg")) == true,
      "#{name} icon is loaded from the themed symbolic resources")
  end
  files = IOFixtureFiles.new
  files.files["/sys/class/dmi/id/sys_vendor"] = "Example Vendor"
  files.files["/sys/class/dmi/id/product_name"] = "Redundant Board"
  2.times { |index| files.files["/run/udev/data/+dmi:id"] += "E:MEMORY_DEVICE_#{index}_MANUFACTURER=Example Memory\n" }
  files.links["/sys/class/drm/card0/device"] = "0000:01:00.0"
  at_exit { files.cleanup }
  firmware = SystemView::Firmware.parse("Handle 0x0016, DMI type 4, 48 bytes\nProcessor Information\n\tSocket Designation: AM4\n\tVoltage: 1.1 V\n\tExternal Clock: 100 MHz\n\tCurrent Speed: 3400 MHz\n\tMax Speed: 4650 MHz\n\tUpgrade: Socket AM4\nHandle 0x0017, DMI type 17, 40 bytes\nMemory Device\n\tSize: 16 GB\n\tLocator: DIMM 0\n\tManufacturer: Unknown\n\tPart Number: CMK32GX4M2E3200C16\n\tConfigured Voltage: 1.2 V\n")
  firmware.processors.first.capabilities << "MMX (MMX technology supported)"
  firmware.memory[0] = firmware.memory.first.copy_with(manufacturer: "Corsair")
  requests = Atomic(Int32).new(0)
  settings_requests = [] of String
  settings_available = Atomic(Bool).new(true)
  disk_view_available = Atomic(Bool).new(true)
  disk_view_requests = Atomic(Int32).new(0)
  loader = -> do
    attempt = requests.add(1)
    sleep 350.milliseconds
    attempt == 0 ? SystemView::FirmwareResult.new(cancelled: true) : SystemView::FirmwareResult.new(details: firmware)
  end
  network_loader = -> do
    # Force collection in the worker with old UI wrappers awaiting release.
    # Finalizers must still be drained by the GTK loop, never by this worker.
    GC.collect
    SystemView::NetworkDiscovery.scan(network_files, FixtureNetworkBus.new)
  end
  graphics_loader = ->(cards : Array(SystemView::GraphicsCard)) do
    cards.map_with_index do |card, index|
      index == 0 ? card.copy_with(clock_mhz: 1800_u64, memory_clock_mhz: 1124_u64, opengl: "4.6", glsl: "4.60", opengl_es: "3.2", vulkan: "1.3.280", vulkan_driver: "Example driver", renderer: "AMD Radeon RX 7600 (radeonsi, navi33, LLVM 20.1.8, DRM 3.64, 6.18.0-example)") : card
    end
  end
  display_loader = ->(monitors : Array(SystemView::Monitor)) { SystemView::DisplayConfig.enrich(monitors, display_reply) }
  drive_health_loader = ->(drives : Array(SystemView::Drive)) do
    drives.map { |drive| drive.copy_with(health: SystemView::DriveHealth.new(failing: false, temperature: 30.0, power_on_hours: 42_u64)) }
  end
  window = SystemView::Window.new(app, files, desktop_name: "GNOME 50.5", firmware_loader: loader,
    network_loader: network_loader, graphics_loader: graphics_loader, display_loader: display_loader,
    drive_health_loader: drive_health_loader,
    runtime_info: SystemView::RuntimeInfo.new(session: "Wayland", architecture: "x86_64", virtualization: "KVM/QEMU", container: "Podman", app_format: "Flatpak"),
    audio_session_loader: -> { SystemView::AudioSession.new(server: "PulseAudio (on PipeWire 1.2)", output: "Speakers", input: "Microphone") },
    printer_loader: -> { SystemView::Printers.new(names: ["Office_Printer"], available: true) },
    settings_availability_loader: -> { settings_available.get },
    optional_tools_loader: -> { ["vulkaninfo", "libcups"] },
    disk_view_available_loader: -> { disk_view_available.get },
    disk_view_opener: -> { disk_view_requests.add(1); nil },
    settings_opener: ->(panel : String) { settings_requests << panel; nil })
  window.present
  phase = -8
  tracked_clock : Adw::ActionRow? = nil
  tracked_sensor : Adw::ActionRow? = nil
  ticks = 0
  resize_cycles = 0
  network_column_width = 0
  network_content_width = 0
  copied_text : String? = nil
  GLib.timeout(200.milliseconds) do
    begin
      ticks += 1
      raise "UI test timed out" if ticks > 160
      widgets = descendants(window)
      if error_page = widgets.select(Adw::StatusPage).find { |page| page.title == "Could not read system information" }
        raise "Discovery failed: #{error_page.description}"
      end
      split = widgets.select(Adw::OverlaySplitView).first
      navigation = widgets.select(Gtk::ListBox).find { |list| list.has_css_class("navigation-sidebar") }.not_nil!
      navigation_rows = descendants(navigation).select(Gtk::ListBoxRow).to_h { |row| {row.name, row} }
      rows = widgets.select(Adw::ActionRow)
      banner = widgets.select(Adw::Banner).first
      unlock_action = window.lookup_action("hardware-details").not_nil!
      case phase
      when -8
        if rows.any? { |row| row.subtitle.try(&.includes?("Example CPU 9000")) }
          check(Thread.current == gtk_thread, "GTK callbacks stay on the original application thread")
          check(!window.lookup_action("back").not_nil!.enabled? && !window.lookup_action("forward").not_nil!.enabled?, "history starts with no previous or next page")
          navigation.select_row(navigation_rows["processor"])
          locked_rows = descendants(window).select(Adw::ActionRow)
          check(banner.revealed? && banner.title == "Some hardware details are locked", "CPU page shows the unlock banner")
          socket = locked_rows.find { |row| row.title == "Socket" }.not_nil!
          check(!socket.sensitive? && socket.subtitle.to_s.empty?, "locked CPU fields are visible, empty and disabled")
          features = locked_rows.find { |row| row.title == "Processor Features" }.not_nil!
          check(!features.sensitive? && features.subtitle.to_s.empty?, "renamed processor features are visible before unlocking")
          check(locked_rows.none? { |row| row.title == "Flags" }, "raw CPU flags section is removed")
          phase = -7
        end
      when -7
        screenshot(window, "system-view-processor-locked")
        navigation.select_row(navigation_rows["memory"])
        locked_rows = descendants(window).select(Adw::ActionRow).select { |row| {"Voltage", "Minimum voltage", "Maximum voltage"}.includes?(row.title) }
        check(banner.revealed? && !locked_rows.empty?, "RAM page shares the unlock banner and has voltage placeholders")
        check(locked_rows.all? { |row| !row.sensitive? && row.subtitle.to_s.empty? }, "all locked RAM voltages are empty and disabled")
        phase = -6
      when -6
        screenshot(window, "system-view-memory-locked")
        window.set_default_size(360, 780)
        phase = -5
      when -5
        if window.width.in?(340..380) && split.collapsed?
          check(banner.revealed?, "unlock banner fits the narrow layout")
          screenshot(window, "system-view-memory-locked-narrow")
          window.set_default_size(1040, 780)
          phase = -4
        end
      when -4
        next true unless window.width >= 1000 && !split.collapsed?
        button = descendants(banner).select(Gtk::Button).first
        check(button.has_css_class("suggested-action"), "unlock button uses primary styling")
        check(banner.button_label == "Unlock…", "banner labels its unlock action")
        button.clicked_signal.emit
        check(!unlock_action.enabled?, "unlock is disabled while authorization is pending")
        navigation.select_row(navigation_rows["processor"])
        unlock_action.activate(nil)
        phase = -3
      when -3
        if requests.get >= 1 && unlock_action.enabled?
          socket = rows.find { |row| row.title == "Socket" }.not_nil!
          check(banner.revealed? && !socket.sensitive? && socket.subtitle.to_s.empty?, "cancelled authorization leaves all hardware details locked")
          descendants(banner).select(Gtk::Button).first.clicked_signal.emit
          phase = -2
        end
      when -2
        if !banner.revealed?
          socket = rows.find { |row| row.title == "Socket" }.not_nil!
          check(socket.sensitive? && socket.subtitle == "AM4", "successful unlock populates and enables CPU fields")
          check(!unlock_action.enabled?, "already unlocked details cannot start another query")
          navigation.select_row(navigation_rows["memory"])
          phase = -1
        end
      when -1
        voltage = rows.find { |row| row.title == "Voltage" }.not_nil!
        check(!banner.revealed? && voltage.sensitive? && voltage.subtitle == "1.2 V", "one successful authorization also unlocks RAM")
        check(rows.find { |row| row.title == "Maximum voltage" }.not_nil!.subtitle == "1.35 V", "unlock retains readable values absent from the additional response")
        unlock_action.activate(nil)
        check(requests.get == 2, "switching sections reuses the successful unlock without another query")
        navigation.select_row(navigation_rows["overview"])
        phase = 0
      when 0
        if rows.any? { |row| row.subtitle.try(&.includes?("Example CPU 9000")) }
          check(navigation.selected_row.not_nil!.name == "overview", "overview selected on startup")
          check(widgets.select(Adw::Banner).any? { |item| item.title == "Some features need additional software" && item.revealed? }, "summary shows missing software")
          notice = widgets.select(Adw::Banner).find { |item| item.title == "Some features need additional software" }.not_nil!
          check(descendants(notice).select(Gtk::Button).any? { |button| button.has_css_class("suggested-action") }, "optional software button uses primary styling")
          {"Back", "Forward", "Toggle sidebar"}.each do |tooltip|
            button = widgets.select(Gtk::Button).find { |item| item.tooltip_text == tooltip }.not_nil!
            check(button.has_css_class("flat"), "#{tooltip} button uses flat styling")
          end
          screenshot(window, "system-view-overview")
          window.lookup_action("optional-tools").not_nil!.activate(nil)
          dialog = descendants(window).select(Adw::AlertDialog).find { |item| item.heading == "Optional software" }.not_nil!
          check(descendants(dialog.extra_child.not_nil!).select(Gtk::Label).any? { |label| label.selectable? && label.text.includes?("vulkaninfo") }, "optional software details are selectable")
          dialog.force_close
          check(navigation_rows["overview"].tooltip_text == "Summary", "navigation names the summary")
          expected_navigation = %w(overview processor mainboard memory graphics audio drives monitors video inputs printers system network bluetooth power sensors)
          check(navigation_rows.values.sort_by(&.index).map(&.name) == expected_navigation, "sidebar follows the agreed section order")
          expected_headers = {"processor" => "Hardware", "monitors" => "Peripherals", "system" => "System"}
          navigation_rows.each do |id, row|
            header = row.header.as?(Gtk::Label)
            check(header.try(&.text) == expected_headers[id]?, "sidebar group boundary for #{id}")
          end
          check(navigation_rows["video"].tooltip_text == "Cameras", "camera navigation uses the Cameras label")
          content_controls = widgets.select(Gtk::Box).find { |box| box.name == "content-controls" }.not_nil!
          check(!content_controls.visible?, "sidebar header contains navigation controls while sidebar is open")
          split.show_sidebar = false
          check(content_controls.visible?, "content header exposes navigation controls while sidebar is hidden")
          split.show_sidebar = true
          check(!content_controls.visible?, "navigation controls return to the sidebar header")
          back = window.lookup_action("back").not_nil!
          forward = window.lookup_action("forward").not_nil!
          navigation.select_row(navigation_rows["graphics"])
          navigation.select_row(navigation_rows["processor"])
          back.activate(nil)
          check(navigation.selected_row.not_nil!.name == "graphics" && forward.enabled?, "back restores the previous page")
          forward.activate(nil)
          check(navigation.selected_row.not_nil!.name == "processor" && !forward.enabled?, "forward restores the next page")
          back.activate(nil)
          navigation.select_row(navigation_rows["memory"])
          check(!forward.enabled?, "new navigation discards forward history")
          navigation.select_row(navigation_rows["overview"])
          check(!split.collapsed? && split.show_sidebar?, "wide sidebar is visible (width=#{window.width}, collapsed=#{split.collapsed?}, shown=#{split.show_sidebar?})")
          hardware_summary = widgets.select(Adw::PreferencesGroup).find! { |group| group.title == "Hardware summary" }
          hardware_titles = descendants(hardware_summary).select(Adw::ActionRow).map(&.title)
          check(hardware_titles == %w(Processor Mainboard Memory Graphics Storage Monitors Network), "hardware summary follows the expected order")
          check(rows.any? { |row| row.subtitle.try(&.includes?("Exact GPU 5000")) }, "resolved GPU model displayed")
          check(rows.any? { |row| row.title == "Graphics" && row.subtitle.try(&.includes?(" · 7.5 GiB")) }, "overview includes GPU memory beside manufacturer and model")
          check(rows.any? { |row| row.subtitle.try(&.includes?("Example NVMe 1TB")) }, "physical drives displayed")
          check(rows.any? { |row| row.title == "Memory" && row.subtitle == "Example Memory · TEST-16G-DDR4 · 32.0 GiB · DDR4" }, "overview shows the identical RAM manufacturer/model before capacity and type")
          check(widgets.select(Gtk::Label).none? { |label| label.text.includes?("Redundant Board") }, "overview subtitle contains only the operating system, without the computer model")
          check(widgets.select(Gtk::Label).none? { |label| label.text == "Memory (RAM)" }, "memory navigation uses the shorter name")
          check(rows.any? { |row| row.title == "Monitors" && row.subtitle == "Dell · ExamplePanel · 1920 × 1080 · DP-1" }, "overview shows monitor connection after its preferred resolution")
          check(rows.any? { |row| row.title == "Desktop Environment" && row.subtitle == "GNOME 50.5" }, "overview includes desktop name and version")
          check(rows.any? { |row| row.title == "Uptime" && row.subtitle == "2 d 4 h 33 min" }, "overview shows the uptime")
          uptime = rows.find { |row| row.title == "Uptime" }.not_nil!
          check(descendants(uptime).select(Gtk::Image).any? { |image| image.icon_name == "system-view-clock-symbolic" }, "uptime row has a clock icon")
          network_row = rows.find { |row| row.title == "Network" }.not_nil!
          check(network_row.subtitle.to_s.includes?("Ethernet (LAN) · enp1s0 · Connected · 2.5 Gbit/s · 192.0.2.10"), "LAN overview row includes the IPv4 address")
          check(network_row.subtitle.to_s.includes?("Bluetooth · Example Bluetooth · Active"), "Bluetooth overview row reports an active adapter")
          kernel = rows.find { |row| row.title == "Kernel" }.not_nil!
          check(descendants(kernel).select(Gtk::Image).any? { |image| image.icon_name == "system-view-processor-symbolic" }, "kernel row has a leading icon")
          { {"Processor", "processor"}, {"Mainboard", "mainboard"}, {"Graphics", "graphics"},
           {"Monitors", "monitors"}, {"Memory", "memory"}, {"Storage", "drives"},
           {"Network", "network"}, {"Operating System", "system"}, {"Kernel", "system"},
           {"Desktop Environment", "system"}, {"Uptime", "system"} }.each do |title, page|
            item = descendants(window).select(Adw::ActionRow).find { |row| row.title == title }.not_nil!
            check(item.activatable?, "overview #{title} is keyboard/click activatable")
            item.activate
            check(navigation.selected_row.not_nil!.name == page, "overview #{title} opens its matching section")
            navigation.select_row(navigation_rows["overview"])
          end
          (1..15).each do |index|
            navigation.select_row(navigation.row_at_index(index))
            page = navigation.selected_row.not_nil!.name
            detail_rows = descendants(window).select(Adw::ActionRow)
            if {"mainboard", "memory", "monitors", "audio", "inputs", "network", "bluetooth", "system", "power"}.includes?(page)
              layouts = descendants(window).select(Gtk::FlowBox)
              expected_columns = {"memory", "audio"}.includes?(page) ? 3 : 2
              check(!layouts.empty? && layouts.all? { |layout| layout.max_children_per_line == expected_columns }, "detail page #{index} uses at most #{expected_columns} columns")
            end
            check(!detail_rows.empty?, "detail page #{index} has real information")
            missing_banner = descendants(window).select(Adw::Banner).find { |item| item.title == "Some features need additional software" }.not_nil!
            check(missing_banner.revealed? == {"graphics", "printers"}.includes?(page), "missing software notice is limited to affected page #{page}")
            check(detail_rows.none? { |row| {"Capacity source", "Model identification"}.includes?(row.title) }, "detail page #{index} omits data provenance")
            check(descendants(window).select(Adw::PreferencesGroup).all? { |group| group.description.to_s.empty? }, "detail page #{index} omits implementation explanations")
            if page == "graphics"
              check(detail_rows.any? { |row| row.title == "GPU model" && row.subtitle == "Unknown" }, "generic PCI family is not presented as an exact model")
              check(detail_rows.any? { |row| row.title == "Dedicated video memory" && row.subtitle == "7.5 GiB" }, "video memory uses base 1024 and GiB")
              check(detail_rows.any? { |row| row.title == "Current GPU clock" && row.subtitle == "1800 MHz" }, "GPU page shows the current clock")
              check(detail_rows.any? { |row| row.title == "OpenGL" && row.subtitle == "4.6" }, "GPU page shows verified OpenGL support")
              check(detail_rows.any? { |row| row.title == "Vulkan" && row.subtitle == "1.3.280" }, "GPU page shows the physical-device Vulkan version")
              check(detail_rows.any? { |row| row.title == "Current PCIe link" && row.subtitle == "PCIe 3.0 · 8.0 GT/s · x8" }, "GPU page shows the current PCIe link")
              check(detail_rows.any? { |row| row.title == "Maximum PCIe link" && row.subtitle == "PCIe 4.0 · 16.0 GT/s · x16" }, "GPU page shows the maximum PCIe link")
              check(detail_rows.any? { |row| row.title == "GPU utilization" && row.subtitle == "27.0 %" }, "GPU utilization is displayed")
              check(detail_rows.any? { |row| row.title == "GPU power" && row.subtitle == "42.5 W" }, "GPU power is displayed")
              check(detail_rows.any? { |row| row.title == "Connected monitors" && row.subtitle.try(&.includes?("75.0 Hz")) }, "GPU page links its attached displays and refresh rates")
            elsif page == "processor"
              check(detail_rows.any? { |row| row.title == "Socket" && row.subtitle == "AM4" }, "additional CPU details include the physical socket type")
              check(detail_rows.any? { |row| row.title == "Processor Features" && row.subtitle.try(&.includes?("MMX")) }, "processor features retain their firmware values under the new label")
              check(detail_rows.none? { |row| row.title == "Flags" }, "CPU flags are no longer displayed")
              check(descendants(window).select(Adw::PreferencesGroup).none? { |group| group.title == "Instruction sets and CPU features" }, "the instruction-set section is removed entirely")
              check(detail_rows.count { |row| row.title == "CPU family" } == 1, "CPU identification is not duplicated")
              check(detail_rows.any? { |row| row.title == "Socket count" && row.subtitle == "1" }, "CPU socket quantity is explicitly labelled")
              check(detail_rows.any? { |row| row.title == "Base clock" && row.subtitle == "3.4 GHz" }, "CPU details show clock speeds")
              check(detail_rows.any? { |row| row.title == "L3 cache (Data and instructions)" && row.subtitle.try(&.includes?("32.0 MiB total")) }, "shared L3 cache is counted once")
            elsif page == "mainboard"
              check(detail_rows.any? { |row| row.title == "Boot mode" && row.subtitle == "UEFI" }, "mainboard shows the boot mode")
              check(detail_rows.any? { |row| row.title == "Secure Boot" && row.subtitle == "Active" }, "mainboard shows the Secure Boot state")
              check(detail_rows.any? { |row| row.title == "TPM" && row.subtitle == "TPM 2.0" }, "mainboard shows the TPM version")
            elsif page == "drives"
              disk_button = descendants(window).select(Gtk::Button).find { |item| item.tooltip_text == "Open Disk View" }.not_nil!
              disk_button.clicked_signal.emit
              check(disk_view_requests.get == 1, "drive header opens Disk View")
            elsif page == "memory"
              check(detail_rows.any? { |row| row.title == "Voltage" && row.subtitle == "1.2 V" }, "precise module voltage is displayed")
              check(detail_rows.any? { |row| row.subtitle.try(&.includes?("Corsair Vengeance LPX · CMK32GX4M2E3200C16")) }, "RAM manufacturer and series precede the model identifier")
              check(detail_rows.first.title == "Installed RAM" && detail_rows.first.subtitle == "32.0 GiB", "installed capacity comes first on RAM page")
              memory_group = descendants(window).select(Adw::PreferencesGroup).find { |group| group.title == "Memory" }.not_nil!
              check(memory_group.parent.is_a?(Gtk::Box), "memory summary spans the full content width")
              check(detail_rows.any? { |row| row.title == "Usable RAM" && row.subtitle == "30.5 GiB" }, "RAM details use base 1024 and GiB")
              check(detail_rows.any? { |row| row.subtitle.try(&.includes?("TEST-16G-DDR4")) }, "RAM page includes module identification")
              check(detail_rows.count { |row| row.title == "Timings (CL–tRCD–tRP–tRAS)" && row.subtitle == "Not reported" } == 2, "each module exposes missing timings without inferring them from its part number")
            elsif page == "monitors"
              check(detail_rows.any? { |row| row.subtitle == "ExamplePanel" }, "monitor details are populated")
              check(descendants(window).select(Gtk::Label).any? { |label| label.text == "Monitor 2 (Primary)" && label.has_css_class("heading") }, "monitor heading uses desktop numbering and primary status")
              check(detail_rows.any? { |row| row.title == "Current refresh rate" && row.subtitle == "75.0 Hz" }, "monitor current refresh is distinct from its preferred timing")
              settings = descendants(window).select(Gtk::Button).find { |button| button.tooltip_text == "Open display settings" }.not_nil!
              settings.clicked_signal.emit
              check(settings_requests.last == "display", "monitor settings open the display panel")
            elsif page == "audio"
              check(detail_rows.any? { |row| row.subtitle == "Example USB Audio" }, "audio details are populated")
              driver = detail_rows.find { |row| row.title == "Driver" }.not_nil!
              codecs = detail_rows.find { |row| row.title == "Codecs" }.not_nil!
              check(driver.parent == codecs.parent, "audio driver and codecs share a group")
              sound_settings = descendants(window).select(Gtk::Button).find { |button| button.tooltip_text == "Open sound settings" }.not_nil!
              sound_settings.clicked_signal.emit
              check(settings_requests.last == "sound", "sound settings button opens the requested panel")
              check(detail_rows.any? { |row| row.title == "Audio server" && row.subtitle == "PulseAudio (on PipeWire 1.2)" }, "audio server is displayed")
              check(detail_rows.any? { |row| row.title == "Default output" && row.subtitle == "Speakers" }, "default audio output is displayed")
              check(detail_rows.any? { |row| row.title == "Default input" && row.subtitle == "Microphone" }, "default audio input is displayed")
              { {"Audio server", "system-view-audio-symbolic"}, {"Default output", "system-view-speakers-symbolic"}, {"Default input", "system-view-microphone-symbolic"} }.each do |title, icon|
                audio_row = detail_rows.find { |row| row.title == title }.not_nil!
                check(descendants(audio_row).select(Gtk::Image).any? { |image| image.icon_name == icon }, "#{title} has its audio icon")
              end
            elsif page == "video"
              check(descendants(window).select(Gtk::Label).any? { |label| label.text == "Cameras" }, "camera page uses the Cameras label")
            elsif page == "inputs"
              check(detail_rows.any? { |row| row.subtitle == "Keyboard" }, "input devices are classified")
              { {"Open keyboard settings", "keyboard"}, {"Open mouse and touchpad settings", "mouse"} }.each do |tooltip, panel|
                button = descendants(window).select(Gtk::Button).find { |item| item.tooltip_text == tooltip }.not_nil!
                button.clicked_signal.emit
                check(settings_requests.last == panel, "#{tooltip} opens the matching panel")
              end
            elsif page == "network"
              check(detail_rows.any? { |row| row.title == "Link speed" && row.subtitle == "2.5 Gbit/s" }, "LAN link speed uses bits per second")
              check(detail_rows.any? { |row| row.title == "SSID" && row.subtitle == "Test ä" }, "Wi-Fi SSID is decoded correctly")
              check(detail_rows.any? { |row| row.title == "Link speed" && row.subtitle == "866.7 Mbit/s" }, "Wi-Fi link speed is converted from kbit/s")
              check(detail_rows.any? { |row| row.title == "IPv4 · DNS servers" && row.subtitle == "192.0.2.53\n192.0.2.54" }, "LAN DNS servers stay scoped to their interface")
              address_groups = descendants(window).select(Adw::PreferencesGroup).select do |group|
                titles = descendants(group).select(Adw::ActionRow).map(&.title)
                titles.includes?("IPv4 · IP addresses") && titles.includes?("IPv6 · IP addresses")
              end
              check(!address_groups.empty? && address_groups.all? { |group| group.title.to_s.empty? }, "IPv4 and IPv6 share an untitled box per interface")
              check(!banner.revealed?, "network information needs no hardware unlock banner")
              check(descendants(window).select(Gtk::Label).any? { |label| label.text == "Ethernet (LAN) · enp1s0 · Wired connection" && label.has_css_class("heading") }, "network headings include the connection profile")
              check(descendants(window).select(Gtk::Label).any? { |label| label.text == "Ethernet (LAN) · enp2s0" && label.has_css_class("heading") }, "network headings omit missing profiles")
              { {"Open network settings", "network"} }.each do |tooltip, panel|
                button = descendants(window).select(Gtk::Button).find { |item| item.tooltip_text == tooltip }.not_nil!
                button.clicked_signal.emit
                check(settings_requests.last == panel, "#{tooltip} opens the matching panel")
              end
            elsif page == "bluetooth"
              check(detail_rows.any? { |row| row.title == "Bluetooth version" && row.subtitle == "5.3" }, "Bluetooth adapter details are populated")
              check(detail_rows.any? { |row| row.title == "Link speed" && row.subtitle == "Not reported" }, "Bluetooth speed is not guessed from its version")
              labels = descendants(window).select(Gtk::Label)
              check(labels.any? { |label| label.text == "hci0 · Example Bluetooth" && label.has_css_class("heading") }, "Bluetooth adapter has a full-width heading with its identifier")
              check(labels.any? { |label| label.text == "Headphones" && label.has_css_class("heading") }, "Bluetooth device has a full-width heading")
              descendants(window).select(Gtk::Button).find { |item| item.tooltip_text == "Open Bluetooth settings" }.not_nil!.clicked_signal.emit
              check(settings_requests.last == "bluetooth", "Bluetooth settings open the matching panel")
            elsif page == "printers"
              check(detail_rows.any? { |row| row.title == "Printer" && row.subtitle == "Office_Printer" }, "configured printer is displayed")
              descendants(window).select(Gtk::Button).find { |item| item.tooltip_text == "Open printer settings" }.not_nil!.clicked_signal.emit
              check(settings_requests.last == "printers", "printer settings open the matching panel")
            elsif page == "system"
              check(detail_rows.none? { |row| row.title == "Computer model" }, "OS page omits redundant computer model")
              check(detail_rows.any? { |row| row.title == "Uptime" && row.subtitle == "2 d 4 h 33 min" }, "OS page shows the uptime")
              check(detail_rows.any? { |row| row.title == "Session type" && row.subtitle == "Wayland" }, "OS page shows the session type")
              check(detail_rows.any? { |row| row.title == "System architecture" && row.subtitle == "x86_64" }, "OS page shows the system architecture")
              check(detail_rows.any? { |row| row.title == "Virtualization" && row.subtitle == "KVM/QEMU" }, "OS page shows the virtual machine")
              check(detail_rows.any? { |row| row.title == "Container" && row.subtitle == "Podman" }, "OS page distinguishes the host container")
              check(detail_rows.any? { |row| row.title == "Application format" && row.subtitle == "Flatpak" }, "OS page shows the application format")
              descendants(window).select(Gtk::Button).find { |button| button.tooltip_text == "Open system settings" }.not_nil!.clicked_signal.emit
              check(settings_requests.last == "system", "system settings button opens the system panel")
            elsif page == "power"
              check(detail_rows.any? { |row| row.title == "Connected" && row.subtitle == "Yes" }, "power adapter status is displayed")
              check(detail_rows.any? { |row| row.title == "Charge" && row.subtitle == "80.0 %" }, "battery charge is displayed")
              check(detail_rows.any? { |row| row.title == "Battery health" && row.subtitle == "90.0 %" }, "battery health is displayed")
              check(detail_rows.any? { |row| row.title == "Estimated time to full" && row.subtitle == "30 min" }, "estimated charging time is displayed")
              descendants(window).select(Gtk::Button).find { |button| button.tooltip_text == "Open power settings" }.not_nil!.clicked_signal.emit
              check(settings_requests.last == "power", "power settings button opens the power panel")
            elsif page == "sensors"
              check(detail_rows.any? { |row| row.title == "CPU Package" && row.subtitle == "42.5 °C" }, "sensor temperature is displayed")
              check(detail_rows.any? { |row| row.title == "Fan 1" && row.subtitle == "1200 rpm" }, "fan speed is displayed")
            elsif page == "video"
              check(detail_rows.any? { |row| row.title == "Name" && row.subtitle == "Example Camera" }, "video device is displayed")
              check(detail_rows.any? { |row| row.title == "Device" && row.subtitle == "/dev/video0" }, "video device path is displayed")
              check(detail_rows.none? { |row| row.subtitle == "Example metadata" }, "metadata-only video endpoints are excluded")
            end
          end
          check(widgets.select(Gtk::MenuButton).any? { |button| button.tooltip_text == "Copy system information" }, "copy menu is available in the header bar")
          menu = widgets.select(Gtk::MenuButton).find { |button| button.tooltip_text == "Main menu" }.not_nil!
          model = menu.menu_model.not_nil!
          actions = (0...model.n_items).map { |i| model.item_attribute_value(i, "action", nil).try(&.to_s(false)) }
          check(actions == ["'win.check-updates'", "'win.about'", "'win.close'"], "main menu contains check-updates, about, and close (no refresh)")
          clipboard = Gdk::Display.default.not_nil!.clipboard
          window.lookup_action("copy-overview").not_nil!.activate(nil)
          clipboard.read_text_async(nil) { |_, result| copied_text = clipboard.read_text_finish(result) || ""; nil }
          phase = -24
        end
      when -24
        if text = copied_text
          check(text.starts_with?("System View — Summary\n=====================\n\nHardware summary\n----------------"), "copy overview uses the CLI text layout")
          check(text.includes?("192.0.2.10"), "copy overview retains its network information")
          clipboard = Gdk::Display.default.not_nil!.clipboard
          copied_text = nil
          window.lookup_action("copy-all").not_nil!.activate(nil)
          clipboard.read_text_async(nil) { |_, result| copied_text = clipboard.read_text_finish(result) || ""; nil }
          phase = -25
        end
      when -25
        if text = copied_text
          check(text.starts_with?("System View — Detailed report\n=============================") && text.includes?("\n\nProcessor\n---------\n\n  Identification"), "copy all uses the CLI text layout")
          check(text.includes?("Socket type: Socket AM4") && text.includes?("Voltage: 1.2 V"), "copy all includes unlocked CPU and RAM firmware values")
          window.set_default_size(600, 780)
          phase = 1
        end
      when 1
        if window.width.in?(500..620) && split.collapsed? && !split.show_sidebar?
          check(true, "narrow window collapses and hides sidebar")
          split.show_sidebar = true
          phase = 2
        end
      when 2
        check(split.show_sidebar?, "sidebar can be opened as an overlay")
        screenshot(window, "system-view-narrow-sidebar")
        navigation.select_row(navigation_rows["overview"])
        navigation.row_activated_signal.emit(navigation_rows["overview"])
        check(!split.show_sidebar?, "selecting a page dismisses overlay")
        window.set_default_size(360, 780)
        phase = 3
      when 3
        if window.width.in?(340..380)
          check(split.collapsed?, "minimum-width layout stays collapsed")
          screenshot(window, "system-view-narrow")
          item = descendants(window).select(Adw::ActionRow).find { |row| row.title == "Memory" }.not_nil!
          item.activate
          check(navigation.selected_row.not_nil!.name == "memory" && !split.show_sidebar?, "overview navigation also works with the collapsed sidebar")
          navigation.select_row(navigation_rows["processor"])
          settings_available.set(false)
          disk_view_available.set(false)
          refresh = widgets.select(Gtk::Button).find { |button| button.icon_name == "system-view-refresh-symbolic" }.not_nil!
          check(refresh.tooltip_text == "Refresh view" && refresh.sensitive?, "refresh button is available at minimum width")
          refresh.clicked_signal.emit
          check(!refresh.sensitive?, "refresh button starts discovery and is disabled while loading")
          phase = 4
        end
      when 4
        if window.lookup_action("refresh").not_nil!.enabled?
          check(navigation.selected_row.not_nil!.name == "processor", "refresh preserves selected detail page")
          check(rows.any? { |row| row.subtitle == "Example CPU 9000" }, "asynchronous refresh updates detail data")
          tracked_clock = rows.find { |row| row.title == "Current clock range" }.not_nil!
          files.set_clock("1000000")
          phase = -15
        end
      when -15
        if tracked_clock.try(&.subtitle) == "1.0 GHz – 3.4 GHz"
          check(rows.any? { |row| row == tracked_clock }, "live clock updates without rebuilding the page")
          check(navigation.selected_row.not_nil!.name == "processor", "live updates preserve the selected page")
          navigation.select_row(navigation_rows["sensors"])
          tracked_sensor = descendants(window).select(Adw::ActionRow).find { |row| row.title == "CPU Package" }.not_nil!
          files.set_temperature(51_000)
          phase = -16
        end
      when -16
        if tracked_sensor.try(&.subtitle) == "51.0 °C"
          check(rows.any? { |row| row == tracked_sensor }, "sensor readings update without rebuilding the page")
          navigation.select_row(navigation_rows["processor"])
          window.set_default_size(1040, 780)
          phase = 5
        end
      when 5
        if window.width >= 1000 && !split.collapsed? && split.show_sidebar?
          check(true, "expanding restores persistent sidebar")
          screenshot(window, "system-view-processor")
          GC.collect
          window.set_default_size(800, 780)
          phase = -10
        end
      when -10
        if window.width.in?(780..820) && split.collapsed?
          groups = widgets.select(Adw::PreferencesGroup)
          identification = groups.find { |group| group.title == "Identification" }.not_nil!
          topology = groups.find { |group| group.title == "Topology and socket" }.not_nil!
          check(identification.parent.not_nil!.compute_bounds(window).origin.y == topology.parent.not_nil!.compute_bounds(window).origin.y, "processor groups use two columns at medium width") if resize_cycles == 0
          GC.collect
          window.set_default_size(1040, 780)
          phase = -11
        end
      when -11
        if window.width >= 1000 && !split.collapsed?
          resize_cycles += 1
          if resize_cycles < 10
            GC.collect
            window.set_default_size(800, 780)
            phase = -10
          else
            check(true, "repeated breakpoint transitions survive garbage collection")
            window.set_default_size(360, 780)
            phase = -12
          end
        end
      when -12
        if window.width.in?(340..380)
          groups = widgets.select(Adw::PreferencesGroup)
          identification = groups.find { |group| group.title == "Identification" }.not_nil!
          topology = groups.find { |group| group.title == "Topology and socket" }.not_nil!
          check(identification.parent.not_nil!.compute_bounds(window).origin.y < topology.parent.not_nil!.compute_bounds(window).origin.y, "processor groups stack in narrow windows")
          window.set_default_size(1600, 780)
          phase = -13
        end
      when -13
        if window.width >= 1500
          groups = widgets.select(Adw::PreferencesGroup)
          identification = groups.find { |group| group.title == "Identification" }.not_nil!
          topology = groups.find { |group| group.title == "Topology and socket" }.not_nil!
          processor = groups.find { |group| group.title == "Clock speed" }.not_nil!
          y = identification.parent.not_nil!.compute_bounds(window).origin.y
          check(y == topology.parent.not_nil!.compute_bounds(window).origin.y && y == processor.parent.not_nil!.compute_bounds(window).origin.y, "processor groups use three columns in wide windows")
          window.set_default_size(1040, 780)
          phase = -14
        end
      when -14
        if window.width.in?(1000..1100)
          scroll = widgets.select(Gtk::ScrolledWindow).find { |view| descendants(view).any? { |child| child.is_a?(Adw::Clamp) } }.not_nil!
          scroll.vadjustment.value = scroll.vadjustment.upper - scroll.vadjustment.page_size
          phase = 6
        end
      when 6
        screenshot(window, "system-view-caches")
        navigation.select_row(navigation_rows["memory"])
        phase = 7
      when 7
        scroll = descendants(window).select(Gtk::ScrolledWindow).find { |view| descendants(view).any? { |child| child.is_a?(Adw::Clamp) } }.not_nil!
        check(scroll.vadjustment.value == 0.0, "switching pages starts at the top")
        check(!banner.revealed? && !unlock_action.enabled? && requests.get == 2, "refresh preserves the shared unlocked state")
        screenshot(window, "system-view-memory")
        navigation.select_row(navigation_rows["monitors"])
        phase = 8
      when 8
        monitor_layout = widgets.select(Gtk::FlowBox).first
        monitor_groups = descendants(monitor_layout).select(Adw::PreferencesGroup)
        monitor_heading = widgets.select(Gtk::Label).find { |label| label.text == "Monitor 2 (Primary)" && label.has_css_class("heading") }.not_nil!
        check(monitor_heading.parent == monitor_layout.parent && monitor_heading.width >= monitor_layout.width, "monitor heading spans the full width above its boxes")
        first = monitor_groups[0].parent.not_nil!.compute_bounds(monitor_layout)
        second = monitor_groups[1].parent.not_nil!.compute_bounds(monitor_layout)
        check(first.origin.y == second.origin.y && (first.size.width - second.size.width).abs <= 1, "monitor groups have equal-width columns")
        screenshot(window, "system-view-monitors")
        navigation.select_row(navigation_rows["audio"])
        phase = 9
      when 9
        screenshot(window, "system-view-audio")
        navigation.select_row(navigation_rows["drives"])
        phase = -9
      when -9
        check(widgets.select(Gtk::FlowBox).size == 2 && widgets.select(Adw::PreferencesGroup).size == 8, "each drive includes its health group")
        check(rows.any? { |row| row.title == "Status (SMART)" && row.subtitle == "OK" }, "SMART status is displayed")
        check(rows.any? { |row| row.title == "Temperature" && row.subtitle == "30.0 °C" }, "drive temperature is displayed")
        check(rows.any? { |row| row.title == "Power-on hours" && row.subtitle == "42" }, "drive power-on hours are displayed")
        screenshot(window, "system-view-drives")
        navigation.select_row(navigation_rows["inputs"])
        phase = 10
      when 10
        screenshot(window, "system-view-inputs")
        navigation.select_row(navigation_rows["network"])
        phase = 11
      when 11
        network_layout = widgets.select(Gtk::FlowBox).first
        check(widgets.select(Gtk::FlowBox).all? { |box| box.min_children_per_line == 2 }, "wide network layouts require two columns")
        network_groups = descendants(network_layout).select(Adw::PreferencesGroup)
        first = network_groups[0].parent.not_nil!.compute_bounds(network_layout)
        second = network_groups[1].parent.not_nil!.compute_bounds(network_layout)
        check(first.origin.y == second.origin.y && (first.size.width - second.size.width).abs <= 1, "network columns have equal widths")
        network_column_width = network_groups[0].parent.not_nil!.width
        network_content_width = network_layout.parent.not_nil!.width
        screenshot(window, "system-view-network")
        navigation.select_row(navigation_rows["system"])
        phase = -21
      when -21, -22
        page = navigation.selected_row.not_nil!.name
        layout = widgets.select(Gtk::FlowBox).first
        first, second = descendants(layout).select(Adw::PreferencesGroup).map { |group| group.parent.not_nil! }
        check(layout.homogeneous? && (first.width - second.width).abs <= 1, "#{page} uses equal-width columns")
        check((first.width - network_column_width).abs <= 1, "#{page} matches the network column width")
        screenshot(window, "system-view-#{page}")
        navigation.select_row(navigation_rows[phase == -21 ? "power" : "sensors"])
        phase -= 1
      when -23
        group = widgets.select(Adw::PreferencesGroup).first
        check(group.parent.is_a?(Gtk::Box) && group.width == network_content_width, "a single sensor group fills the same content width as network")
        screenshot(window, "system-view-sensors")
        navigation.select_row(navigation_rows["network"])
        window.set_default_size(360, 780)
        phase = 12
      when 12
        if window.width.in?(340..380)
          check(split.collapsed?, "network page supports the minimum-width layout")
          check(widgets.select(Gtk::FlowBox).all? { |box| box.min_children_per_line == 1 }, "narrow network layouts stack their columns")
          scroll = widgets.select(Gtk::ScrolledWindow).find { |view| descendants(view).any? { |child| child.is_a?(Adw::Clamp) } }.not_nil!
          check(scroll.hadjustment.upper <= scroll.hadjustment.page_size + 1, "network details fit without horizontal scrolling")
          screenshot(window, "system-view-network-narrow")
          window.lookup_action("refresh").not_nil!.activate(nil)
          phase = 13
        end
      when 13
        if window.lookup_action("refresh").not_nil!.enabled?
          check(navigation.selected_row.not_nil!.name == "network", "refresh keeps the network page selected")
          check(rows.any? { |row| row.title == "IPv4 · IP addresses" && row.subtitle == "192.0.2.10/24" }, "refresh reloads per-interface network addresses")
          button = widgets.select(Gtk::Button).find { |item| item.tooltip_text == "Open network settings" }.not_nil!
          check(!button.visible?, "settings button is hidden when the service becomes unavailable")
          navigation.select_row(navigation_rows["drives"])
          check(descendants(window).select(Gtk::Button).none? { |item| item.tooltip_text == "Open Disk View" }, "Disk View button is hidden when it is unavailable")
          navigation.select_row(navigation_rows["network"])
          phase = 14
        end
      when 14
        navigation.select_row(navigation_rows["graphics"])
        phase = 15
      when 15
        screenshot(window, "system-view-graphics-narrow")
        window.set_default_size(1040, 780)
        phase = 16
      when 16
        next true unless window.width >= 1000
        graphics_columns = widgets.select(Gtk::FlowBox)
        check(graphics_columns.size == 2 && graphics_columns.all? { |box| box.max_children_per_line == 2 }, "each GPU has at most two columns")
        graphics_columns.each do |box|
          titles = descendants(box).select(Adw::PreferencesGroup).map(&.title)
          check(titles == ["Identification", "PCI and driver", "Memory and clocks", "Graphics APIs"], "each GPU retains its own graphics detail groups")
          groups = descendants(box).select(Adw::PreferencesGroup)
          check(groups[0].parent.not_nil!.compute_bounds(box).origin.y == groups[1].parent.not_nil!.compute_bounds(box).origin.y, "GPU groups appear side by side at desktop width")
        end
        screenshot(window, "system-view-graphics")
        # Exercise in-app AppImage updater flow in a secondary window without network access
        tmp_appimage = File.tempname("system-view-appimage", ".AppImage")
        File.write(tmp_appimage, "old-appimage")
        File.chmod(tmp_appimage, 0o755)
        tmp_state = File.tempname("system-view-update-state", ".json")
        File.delete(tmp_state) if File.exists?(tmp_state)
        relaunched = Atomic(Int32).new(0)
        fake_rel = SystemView::UpdateReleaseInfo.new(
          version: "9.9.9",
          tag_name: "9.9.9",
          release_url: "https://github.com/magynhard/system-view.cr/releases/tag/9.9.9",
          notes: "- Faster Flatpak publishing\n- In-app AppImage updater",
          asset_name: "System_View-9.9.9-x86_64.AppImage",
          asset_url: "https://github.com/magynhard/system-view.cr/releases/download/9.9.9/System_View-9.9.9-x86_64.AppImage",
          sha256_url: "https://github.com/magynhard/system-view.cr/releases/download/9.9.9/System_View-9.9.9-x86_64.AppImage.sha256",
          asset_size: 36_000_000_u64
        )
        upd_window = SystemView::Window.new(
          app, files,
          desktop_name: "GNOME 50.5",
          firmware_loader: loader,
          network_loader: network_loader,
          graphics_loader: graphics_loader,
          display_loader: display_loader,
          drive_health_loader: drive_health_loader,
          audio_session_loader: -> { SystemView::AudioSession.new },
          printer_loader: -> { SystemView::Printers.new },
          settings_availability_loader: -> { false },
          optional_tools_loader: -> { [] of String },
          disk_view_available_loader: -> { false },
          update_state: SystemView::UpdateState.new(tmp_state),
          update_runtime: SystemView::RuntimeKind::AppImage,
          auto_check_updates: true,
          update_checker: ->(_c : Gio::Cancellable?) {
            SystemView::UpdateCheckResult.new(
              current_version: SystemView::VERSION,
              update_available: true,
              release: fake_rel,
              runtime: SystemView::RuntimeKind::AppImage,
              appimage_path: tmp_appimage
            )
          },
          update_installer: ->(rel : SystemView::UpdateReleaseInfo, target : String, _c : Gio::Cancellable?, on_prog : Proc(SystemView::UpdateProgress, Nil)) {
            on_prog.call(SystemView::UpdateProgress.new("downloading", 0.5, "50%"))
            File.write(target, "new-appimage-#{rel.version}")
            on_prog.call(SystemView::UpdateProgress.new("done", 1.0, "Done"))
            target
          },
          app_relauncher: ->(_p : String) { relaunched.add(1); true }
        )
        upd_window.present
        upd_phase = 0
        GLib.timeout(100.milliseconds) do
          begin
            upd_widgets = descendants(upd_window)
            upd_banner = upd_widgets.select(Adw::Banner).find { |b| b.name == "update-banner" }
            case upd_phase
            when 0
              if upd_banner && upd_banner.revealed?
                check(upd_banner.title.includes?("9.9.9"), "daily startup update check revealed update banner with version")
                descendants(upd_banner).select(Gtk::Button).first.clicked_signal.emit
                upd_phase = 1
              end
            when 1
              if install_btn = upd_widgets.select(Gtk::Button).find { |b| b.name == "update-install-button" }
                check(true, "update dialog opened from banner with Download & Install button")
                screenshot(upd_window, "system-view-update-dialog")
                install_btn.clicked_signal.emit
                upd_phase = 2
              end
            when 2
              if restart_btn = upd_widgets.select(Gtk::Button).find { |b| b.name == "update-restart-button" && b.visible? }
                check(File.read(tmp_appimage) == "new-appimage-9.9.9", "in-app updater replaced AppImage file cleanly")
                check(!upd_banner.not_nil!.revealed?, "update banner hidden after update completes")
                restart_btn.clicked_signal.emit
                check(relaunched.get == 1, "Restart Now relaunched updated AppImage")
                File.delete(tmp_appimage) if File.exists?(tmp_appimage)
                File.delete(tmp_state) if File.exists?(tmp_state)
                window.lookup_action("refresh").not_nil!.activate(nil)
                window.close
                app.quit
                check(true, "closing during a refresh is safe")
                upd_phase = 3
              end
            end
            upd_phase < 3
          rescue err
            STDERR.puts(err.inspect_with_backtrace)
            exit(1)
          end
        end
        phase = 17
      end
      phase < 17
    rescue error
      STDERR.puts(error.inspect_with_backtrace)
      exit(1)
    end
  end
  window
end
app.window_factory = factory
exit(SystemView::GtkRuntime.run(app))
