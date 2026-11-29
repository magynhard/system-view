require "./inventory"
require "./firmware"
require "./drive_health"

module SystemView
  # English reports shared by the clipboard and CLI, independent of UI locale.
  module SnapshotExport
    extend self

    def overview(data : Snapshot, *, include_network : Bool = true) : String
      lines = ["# System View — #{report_title(data)}"]
      lines << "## Summary"
      overview_section(lines, data, include_network)
      lines.join("\n")
    end

    def full(data : Snapshot, firmware : FirmwareDetails? = nil, *, include_identifiers : Bool = true, include_monitor_serial : Bool = false, include_unmatched_memory : Bool = false) : String
      lines = ["# System View — #{report_title(data)}"]
      lines << "## Graphics"
      graphics_section(lines, data)
      lines << "## Processor"
      processor_section(lines, data, firmware)
      lines << "## Mainboard"
      mainboard_section(lines, data)
      lines << "## Drives"
      drives_section(lines, data)
      lines << "## Memory"
      memory_section(lines, data, firmware, include_unmatched_memory)
      lines << "## Monitors"
      monitors_section(lines, data, include_monitor_serial)
      lines << "## Audio"
      audio_section(lines, data)
      lines << "## Input Devices"
      inputs_section(lines, data)
      lines << "## Network"
      network_section(lines, data, include_identifiers)
      lines << "## Bluetooth"
      bluetooth_section(lines, data)
      lines << "## Printers"
      if !include_identifiers && data.printers.available
        add_rows(lines, [{"Detected printers", data.printers.names.size.to_s}])
      elsif data.printers.names.empty?
        add_rows(lines, [{"Printers", data.printers.available ? "None" : "Unknown"}])
      else
        add_rows(lines, data.printers.names.map { |name| {"Printer", name} })
      end
      lines << "## Operating System"
      system_section(lines, data)
      lines << "## Power"
      power_section(lines, data)
      lines << "## Sensors"
      sensors_section(lines, data)
      lines << "## Video"
      video_section(lines, data)
      lines.join("\n")
    end

    def plain_text(report : String, *, details : Bool) : String
      title = details ? "System View — Detailed report" : "System View — Summary"
      lines = [title, "=" * title.size]
      row_indent = "  "
      report.lines.skip(1).each do |line|
        if heading = line.match(/\A([#]{2,4}) (.*)\z/)
          level = heading[1].size
          next if !details && level == 2 # The summary already appears in the report title.
          label = heading[2]
          depth = details ? level - 2 : level - 3
          indent = "  " * depth
          lines << "" unless lines.last.empty?
          lines << indent + label
          if depth == 0
            lines << "-" * label.size
            lines << ""
          end
          row_indent = indent + "  "
        else
          lines << row_indent + line.sub(/\A- \*\*(.*?):\*\* /, "\\1: ")
        end
      end
      lines.join("\n").gsub(/[\x00-\x09\x0b-\x1f\x7f-\x{9f}]/, "")
    end

    private def report_title(data : Snapshot) : String
      data.hostname.presence || data.os.presence || "Unknown system"
    end

    private def sensors_section(lines : Array(String), data : Snapshot) : Nil
      add_rows(lines, [{"Sensor readings", "Not reported"}]) if data.sensors.empty?
      data.sensors.group_by { |sensor| sensor.id.split('/').first }.each_value do |items|
        lines << "### #{items.first.chip}"
        items.each do |sensor|
          number = sensor.id.split('/').last.gsub(/\D/, "")
          label = sensor.label.presence || (sensor.kind == "temp" ? "Temperature #{number}" : "Fan #{number}")
          value = if reading = sensor.value
                    sensor.kind == "temp" ? "#{reading.round(1)} °C" : "#{reading.to_i64} rpm"
                  else
                    "Not reported"
                  end
          add_rows(lines, [{label, value}])
        end
      end
    end

    private def video_section(lines : Array(String), data : Snapshot) : Nil
      add_rows(lines, [{"Video devices", "Not reported"}]) if data.video_devices.empty?
      data.video_devices.each do |device|
        lines << "### #{device.name}"
        add_rows(lines, [{"Name", device.name}, {"Device", device.device}, {"Type", device.kind == "capture" ? "Video capture" : ""}])
      end
    end

    private def power_section(lines : Array(String), data : Snapshot) : Nil
      supply = data.power_supply
      if supply.batteries.empty? && supply.adapters.empty?
        add_rows(lines, [{"Power information", "Not reported"}])
      end
      supply.adapters.each do |adapter|
        lines << "### Power adapter · #{adapter.name}"
        add_rows(lines, [{"Connected", enabled(adapter.online)}])
      end
      supply.batteries.each do |battery|
        lines << "### Battery · #{battery.name}"
        status = case battery.status
                 when "Charging", "Discharging", "Not charging" then battery.status
                 when "Full"                                    then "Fully charged"
                 else                                                "Unknown"
                 end
        health = if (full = battery.full) && (design = battery.design) && design > 0
                   "#{(full / design * 100).round(1)} %"
                 else
                   "Not reported"
                 end
        remaining = battery.remaining_seconds.try { |seconds| seconds == 0 ? "0 min" : uptime_text(seconds.to_f64) } || "Not reported"
        label = battery.status == "Charging" ? "Estimated time to full" : "Estimated time remaining"
        add_rows(lines, [{"Manufacturer", battery.vendor}, {"Model", battery.model}, {"Status", status},
                         {"Charge", battery.percent.try { |value| "#{value.round(1)} %" } || "Not reported"},
                         {"Full charge capacity", battery.full.try { |value| "#{value.round(2)} #{battery.unit}" } || "Not reported"},
                         {"Design capacity", battery.design.try { |value| "#{value.round(2)} #{battery.unit}" } || "Not reported"},
                         {"Battery health", health}, {"Charge cycles", battery.cycles.try(&.to_s) || "Not reported"},
                         {"Battery power", battery.power.try { |value| "#{value.round(2)} W" } || "Not reported"}, {label, remaining}])
      end
    end

    private def add_rows(lines : Array(String), entries : Array(Tuple(String, String))) : Nil
      entries.each do |title, value|
        next if value.empty?
        parts = value.split("\n").reject(&.empty?)
        next if parts.empty?
        lines << "- **#{title}:** #{parts.shift}"
        parts.each { |line| lines << "  - #{line}" }
      end
    end

    private def unknown(value : String) : String
      value.empty? ? "Unknown" : value
    end

    private def capacity(bytes : UInt64, binary : Bool = false) : String
      bytes > 0 ? SystemView.format_bytes(bytes, binary) : "Unknown"
    end

    private def enabled(value : Bool?) : String
      value.nil? ? "Unknown" : (value ? "Yes" : "No")
    end

    private def uptime_text(seconds : Float64) : String
      return "Unknown" unless seconds > 0
      total = seconds.to_i
      days = total // 86_400
      hours = (total % 86_400) // 3_600
      minutes = (total % 3_600) // 60
      if days > 0
        "%{days} d %{hours} h %{minutes} min" % {days: days, hours: hours, minutes: minutes}
      elsif hours > 0
        "%{hours} h %{minutes} min" % {hours: hours, minutes: minutes}
      else
        "%{minutes} min" % {minutes: minutes}
      end
    end

    private def frequency(khz : UInt64) : String
      return "Unknown" if khz == 0
      khz >= 1_000_000 ? "#{(khz / 1_000_000.0).round(2)} GHz" : "#{(khz / 1000.0).round(1)} MHz"
    end

    private def link_speed(mbps : Float64) : String
      return "Unknown" unless mbps > 0
      mbps >= 1000 ? "#{(mbps / 1000).round(2)} Gbit/s" : "#{mbps.round(1)} Mbit/s"
    end

    private def network_kind(kind : String) : String
      case kind
      when "wifi"      then "Wi-Fi"
      when "bluetooth" then "Bluetooth PAN"
      else                  "Ethernet (LAN)"
      end
    end

    private def network_state(state : String) : String
      case state
      when "connected"     then "Connected"
      when "disconnected"  then "Disconnected"
      when "connecting"    then "Connecting"
      when "disconnecting" then "Disconnecting"
      when "unavailable"   then "Unavailable"
      when "unmanaged"     then "Unmanaged"
      when "failed"        then "Connection failed"
      else                      "Unknown"
      end
    end

    private def address_method(method : String) : String
      case method
      when "auto"       then "Automatic"
      when "manual"     then "Manual"
      when "dhcp"       then "DHCP"
      when "link-local" then "Link-local"
      when "shared"     then "Shared"
      when "disabled"   then "Disabled"
      when "ignore"     then "Ignored"
      else                   "Unknown"
      end
    end

    private def input_kind(kind : String) : String
      case kind
      when "keyboard"    then "Keyboard"
      when "mouse"       then "Mouse"
      when "gamepad"     then "Gamepad / Joystick"
      when "touchpad"    then "Touchpad"
      when "touchscreen" then "Touchscreen"
      when "tablet"      then "Graphics tablet"
      else                    "Input device"
      end
    end

    private def overview_section(lines : Array(String), data : Snapshot, include_network : Bool) : Nil
      hardware = [] of Tuple(String, String)
      cpu = data.processor
      cpu_info = [cpu.name, "%{cores} cores · %{threads} threads" % {cores:   cpu.cores > 0 ? cpu.cores.to_s : "Unknown",
                                                                     threads: cpu.threads > 0 ? cpu.threads.to_s : "Unknown"}].reject(&.empty?).join("\n")
      hardware << {"Processor", cpu_info}
      hardware << {"Mainboard", [data.mainboard.vendor, data.mainboard.name].reject(&.empty?).join(" ")}
      graphics = data.graphics.map do |gpu|
        vendor = gpu.board_vendor.empty? ? gpu.vendor : gpu.board_vendor
        vendor = "ASUS" if vendor.starts_with?("ASUSTeK")
        [vendor.empty? ? "Unknown" : vendor, gpu.name, capacity(gpu.memory, binary: true)].join(" · ")
      end
      hardware << {"Graphics", graphics.join("\n")} unless graphics.empty?
      monitors = data.monitors.map do |monitor|
        [monitor.vendor, monitor.model, monitor.preferred_mode, monitor.connector].map { |value| unknown(value) }.join(" · ")
      end
      hardware << {"Monitors", monitors.join("\n")} unless monitors.empty?
      memory_info = [common_memory_model(data.memory), capacity(data.memory.installed, binary: true)].reject(&.empty?)
      kinds = data.memory.modules.map(&.kind).reject(&.empty?).uniq
      memory_info << kinds.join(" / ") unless kinds.empty?
      hardware << {"Memory", memory_info.join(" · ")}
      storage = data.drives.map { |drive| "#{drive.model} · #{capacity(drive.bytes)}" }
      hardware << {"Storage", storage.join("\n")} unless storage.empty?
      if include_network
        connections = data.connectivity.devices.map do |device|
          lan_ip = device.kind == "ethernet" ? device.ipv4.addresses.first?.try(&.split('/').first) || "" : ""
          [network_kind(device.kind), device.interface, network_state(device.state),
           device.ssid, device.speed_mbps > 0 ? link_speed(device.speed_mbps) : "", lan_ip].reject(&.empty?).join(" · ")
        end
        data.connectivity.bluetooth.each do |adapter|
          connections << ["Bluetooth", adapter.name.presence || adapter.id,
                          adapter.powered.nil? ? "Unknown" : (adapter.powered ? "Active" : "Inactive")].join(" · ")
        end
        hardware << {"Network", connections.empty? ? "None" : connections.join("\n")}
      end
      lines << "### Hardware summary"
      add_rows(lines, hardware)
      lines << "### System"
      add_rows(lines, [{"Operating System", data.os}, {"Kernel", data.kernel},
                       {"Desktop Environment", data.desktop}, {"Uptime", uptime_text(data.uptime)}])
    end

    private def common_memory_model(memory : Memory) : String
      modules = memory.modules
      return "" if memory.installed == 0 || modules.empty? || modules.sum(&.bytes.to_u128) != memory.installed
      first = modules.first
      return "" if first.manufacturer.empty? || first.part_number.empty?
      return "" unless modules.all? { |mod| mod.manufacturer.downcase == first.manufacturer.downcase && mod.part_number.upcase == first.part_number.upcase }
      [[first.manufacturer, first.series].reject(&.empty?).join(" "), first.part_number].join(" · ")
    end

    private def graphics_section(lines : Array(String), data : Snapshot) : Nil
      lines << "- **Display controller:** Unknown" if data.graphics.empty?
      data.graphics.each do |gpu|
        lines << "### #{gpu.name}"
        lines << "#### Identification"
        add_rows(lines, [{"GPU model", gpu.model}, {"GPU manufacturer", gpu.vendor},
                         {"Card manufacturer", gpu.board_vendor}, {"Board model", gpu.board_model},
                         {"Model group", gpu.model_group}])
        attached = data.monitors.select { |monitor| monitor.graphics_address == gpu.address }
        unless attached.empty?
          displays = attached.map do |monitor|
            [monitor_title(monitor), monitor.connector, monitor.current_mode,
             monitor.current_hz > 0 ? "#{monitor.current_hz.round(2)} Hz" : ""].reject(&.empty?).join(" · ")
          end
          add_rows(lines, [{"Connected monitors", displays.join("\n")}])
        end
        lines << "#### PCI and driver"
        add_rows(lines, [{"PCI ID", "#{gpu.vendor_id}:#{gpu.device_id}"},
                         {"Subsystem ID", gpu.subsystem_id}, {"Revision", gpu.revision},
                         {"PCI address", gpu.address}, {"Kernel driver", gpu.driver},
                         {"Current PCIe link", gpu.pcie_current.presence || "Not reported"}, {"Maximum PCIe link", gpu.pcie_maximum.presence || "Not reported"}])
        lines << "#### Memory and clocks"
        add_rows(lines, [{"Dedicated video memory", capacity(gpu.memory, binary: true)},
                         {"Current GPU clock", gpu.clock_mhz > 0 ? "#{gpu.clock_mhz} MHz" : "Not reported"},
                         {"Current video memory clock", gpu.memory_clock_mhz > 0 ? "#{gpu.memory_clock_mhz} MHz" : "Not reported"},
                         {"GPU utilization", gpu.utilization.try { |value| "#{value.round(1)} %" } || "Not reported"},
                         {"GPU power", gpu.power_watts.try { |value| "#{value.round(2)} W" } || "Not reported"}])
        lines << "#### Graphics APIs"
        vk_kind = case gpu.vulkan_device_type
                  when "PHYSICAL_DEVICE_TYPE_DISCRETE_GPU"   then "Discrete GPU"
                  when "PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU" then "Integrated GPU"
                  when "PHYSICAL_DEVICE_TYPE_VIRTUAL_GPU"    then "Virtual GPU"
                  else                                            "Not reported"
                  end
        add_rows(lines, [{"OpenGL", gpu.opengl.empty? ? "Not reported" : gpu.opengl},
                         {"GLSL", gpu.glsl.empty? ? "Not reported" : gpu.glsl},
                         {"OpenGL ES", gpu.opengl_es.empty? ? "Not reported" : gpu.opengl_es},
                         {"OpenGL renderer", gpu.renderer},
                         {"Vulkan", gpu.vulkan.empty? ? "Not reported" : gpu.vulkan},
                         {"Vulkan driver", gpu.vulkan_driver}, {"Vulkan device type", vk_kind},
                         {"Vulkan driver version", gpu.vulkan_driver_version.presence || "Not reported"}])
      end
    end

    private def processor_section(lines : Array(String), data : Snapshot, firmware : FirmwareDetails?) : Nil
      cpu = data.processor
      lines << "### Identification"
      add_rows(lines, [{"Model", cpu.name}, {"Manufacturer", cpu.vendor},
                       {"Architecture", cpu.architecture}, {"CPU family", cpu.family},
                       {"Model ID", cpu.model_id}, {"Stepping", cpu.stepping}])
      lines << "### Topology and socket"
      add_rows(lines, [{"Physical cores", cpu.cores > 0 ? cpu.cores.to_s : "Unknown"},
                       {"Logical processors", cpu.threads > 0 ? cpu.threads.to_s : "Unknown"},
                       {"Socket count", cpu.sockets > 0 ? cpu.sockets.to_s : "Unknown"}])
      if firmware
        firmware.processors.each_with_index do |entry, index|
          lines << "### Socket #{index + 1}" if firmware.processors.size > 1
          add_rows(lines, [{"Socket", entry.socket}, {"Socket type", entry.upgrade}])
        end
      end
      lines << "### Clock speed"
      speed = cpu.clocks
      current = frequency(speed.current_min_khz)
      current += " – #{frequency(speed.current_max_khz)}" if speed.current_max_khz > speed.current_min_khz
      add_rows(lines, [{"Base clock", frequency(speed.base_khz)},
                       {"Minimum clock", frequency(speed.minimum_khz)},
                       {"Maximum clock", frequency(speed.maximum_khz)},
                       {"Current clock range", current}])
      lines << "### Clock control"
      add_rows(lines, [{"Available frequency steps", speed.steps_khz.map { |khz| frequency(khz) }.join(" · ")},
                       {"Frequency driver", speed.driver}, {"Governor", speed.governor},
                       {"Boost enabled", speed.boost.nil? ? "Unknown" : (speed.boost ? "Yes" : "No")}])
      if firmware
        firmware.processors.each_with_index do |entry, index|
          suffix = firmware.processors.size > 1 ? " · Socket #{index + 1}" : ""
          lines << "### Additional processor information#{suffix}"
          add_rows(lines, [{"Voltage", entry.voltage}, {"External clock", entry.external_clock},
                           {"Configured clock", entry.configured_clock}, {"Maximum clock", entry.maximum_clock}])
        end
      end
      lines << "### Caches"
      cpu.caches.each do |cache|
        kind = case cache.kind
               when "Data"        then "Data"
               when "Instruction" then "Instructions"
               when "Unified"     then "Data and instructions"
               else                    cache.kind
               end
        total = cache.bytes <= UInt64::MAX // cache.instances ? capacity(cache.bytes * cache.instances, binary: true) : "Unknown"
        info = ["%{count} × %{size} · %{total} total" % {count: cache.instances,
                                                         size: capacity(cache.bytes, binary: true), total: total}]
        info << "%{size} cache lines" % {size: capacity(cache.line_bytes, binary: true)} if cache.line_bytes > 0
        info << "%{ways}-way associative" % {ways: cache.ways} if cache.ways > 0
        add_rows(lines, [{"L#{cache.level} cache (#{kind})", info.join("\n")}])
      end
      if firmware
        firmware.processors.each_with_index do |entry, index|
          suffix = firmware.processors.size > 1 ? " · Socket #{index + 1}" : ""
          lines << "### Processor features#{suffix}"
          add_rows(lines, [{"Processor Features", entry.capabilities.join("\n")},
                           {"Characteristics", entry.characteristics.join("\n")}])
        end
      end
    end

    private def mainboard_section(lines : Array(String), data : Snapshot) : Nil
      board = data.mainboard
      lines << "### Identification"
      add_rows(lines, [{"Manufacturer", board.vendor}, {"Model", board.name}, {"Revision", board.version}])
      lines << "### Firmware"
      add_rows(lines, [{"BIOS vendor", board.bios_vendor}, {"BIOS version", board.bios_version},
                       {"BIOS date", board.bios_date}])
      lines << "### Boot and security"
      mode = case board.boot_mode
             when "uefi"   then "UEFI"
             when "legacy" then "Legacy BIOS"
             else               "Unknown"
             end
      secure_boot = board.secure_boot.nil? ? "Unknown" : (board.secure_boot ? "Active" : "Inactive")
      tpm = if board.tpm_present.nil?
              "Unknown"
            elsif !board.tpm_present
              "Not detected"
            elsif board.tpm_versions.empty?
              "Detected"
            else
              board.tpm_versions.map { |version| "TPM #{version}" }.join(" · ")
            end
      add_rows(lines, [{"Boot mode", mode}, {"Secure Boot", secure_boot}, {"TPM", tpm}])
    end

    private def drives_section(lines : Array(String), data : Snapshot) : Nil
      lines << "- **Drives:** Unknown" if data.drives.empty?
      data.drives.each do |drive|
        lines << "### #{drive.model}"
        add_rows(lines, [{"Model", drive.model}, {"Manufacturer", drive.vendor},
                         {"Capacity", capacity(drive.bytes)}, {"Type", drive.kind},
                         {"Connection", drive.connection}, {"Device", "/dev/#{drive.name}"},
                         {"Removable", drive.removable ? "Yes" : "No"},
                         {"Status (SMART)", drive.health.failing.nil? ? "Not reported" : (drive.health.failing ? "Warning" : "OK")},
                         {"Temperature", drive.health.temperature.try { |value| "#{value.round(1)} °C" } || "Not reported"},
                         {"Power-on hours", drive.health.power_on_hours.try(&.to_s) || "Not reported"},
                         {"Last updated", DriveHealthDiscovery.updated_text(drive.health.updated_at).presence || "Not reported"}])
      end
    end

    private def memory_section(lines : Array(String), data : Snapshot, firmware : FirmwareDetails?, include_unmatched_memory : Bool) : Nil
      memory = data.memory
      lines << "### Memory"
      add_rows(lines, [{"Installed RAM", capacity(memory.installed, binary: true)},
                       {"Usable RAM", capacity(memory.total, binary: true)},
                       {"Available RAM", capacity(memory.available, binary: true)},
                       {"Swap", memory.swap == 0 ? "None" : capacity(memory.swap, binary: true)}])
      matched = Set(Int32).new
      memory.modules.each_with_index do |mod, index|
        title = mod.slot.empty? ? "Module #{index + 1}" : mod.slot
        lines << "### #{title}"
        info = [capacity(mod.bytes, binary: true)]
        info << mod.kind unless mod.kind.empty?
        info << "#{mod.speed_mts} MT/s" if mod.speed_mts > 0
        voltage = mod.voltage > 0 && mod.voltage.finite? ? "#{mod.voltage} V" : ""
        minimum = mod.minimum_voltage > 0 && mod.minimum_voltage.finite? ? "#{mod.minimum_voltage} V" : ""
        maximum = mod.maximum_voltage > 0 && mod.maximum_voltage.finite? ? "#{mod.maximum_voltage} V" : ""
        part = mod.part_number
        manufacturer = mod.manufacturer
        if firmware
          matching = firmware.memory.each_with_index.select { |entry, _| [entry.bank, entry.slot].reject(&.empty?).join(" · ") == mod.slot }.to_a
          if matching.size == 1 && (!include_unmatched_memory || (!mod.slot.empty? && memory.modules.count { |other| other.slot == mod.slot } == 1))
            entry, firmware_index = matching.first
            matched.add(firmware_index)
            voltage = entry.voltage unless entry.voltage.empty?
            minimum = entry.minimum_voltage unless entry.minimum_voltage.empty?
            maximum = entry.maximum_voltage unless entry.maximum_voltage.empty?
            part = entry.part_number unless entry.part_number.empty?
            manufacturer = entry.manufacturer unless entry.manufacturer.empty?
          end
        end
        identity = RamIdentifiers.identify(part, manufacturer)
        brand = [identity.manufacturer, identity.series].reject(&.empty?).join(" ")
        model = [brand, part].reject(&.empty?).join(" · ")
        add_rows(lines, [{"Model", [model, info.join(" · ")].reject(&.empty?).join("\n")},
                         {"Timings (CL–tRCD–tRP–tRAS)", "Not reported"},
                         {"Voltage", voltage}, {"Minimum voltage", minimum}, {"Maximum voltage", maximum}])
      end
      return unless include_unmatched_memory && firmware
      firmware.memory.each_with_index do |entry, index|
        next if matched.includes?(index)
        location = [entry.bank, entry.slot].reject(&.empty?).join(" · ")
        lines << "### Firmware memory device #{index + 1}"
        add_rows(lines, [{"Location", location}, {"Manufacturer", entry.manufacturer}, {"Part number", entry.part_number},
                         {"Voltage", entry.voltage}, {"Minimum voltage", entry.minimum_voltage}, {"Maximum voltage", entry.maximum_voltage}])
      end
    end

    private def monitors_section(lines : Array(String), data : Snapshot, include_serial : Bool) : Nil
      lines << "- **Monitor:** Unknown" if data.monitors.empty?
      data.monitors.each_with_index do |monitor, index|
        lines << "### #{monitor_title(monitor, index + 1)}"
        rows = [{"Manufacturer", monitor.vendor}, {"Model", monitor.model},
                {"Product ID", monitor.product_id}, {"Connection", monitor.connector},
                {"Active", monitor.active ? "Yes" : "No"},
                {"Current resolution", monitor.current_mode.empty? ? "Not reported" : monitor.current_mode},
                {"Current refresh rate", monitor.current_hz > 0 ? "#{monitor.current_hz.round(2)} Hz" : "Not reported"},
                {"Preferred resolution", monitor.preferred_mode},
                {"Preferred refresh rate", monitor.preferred_hz > 0 ? "#{monitor.preferred_hz.round(2)} Hz" : ""}]
        rows << {"Serial number", monitor.serial} if include_serial
        if monitor.width_mm > 0 && monitor.height_mm > 0
          diagonal = Math.sqrt(monitor.width_mm.to_f64 ** 2 + monitor.height_mm.to_f64 ** 2) / 25.4
          rows << {"Display size", "#{monitor.width_mm} × #{monitor.height_mm} mm"}
          rows << {"Diagonal", "#{diagonal.round(1)}″"}
        end
        rows << {"Supported resolutions", monitor.modes.join(" · ")} unless monitor.modes.empty?
        add_rows(lines, rows)
      end
    end

    private def monitor_title(monitor : Monitor, fallback : Int32 = 1) : String
      title = "Monitor #{monitor.number > 0 ? monitor.number : fallback}"
      monitor.primary == true ? "#{title} (Primary)" : title
    end

    private def audio_section(lines : Array(String), data : Snapshot) : Nil
      lines << "### Audio session"
      add_rows(lines, [{"Audio server", data.audio_session.server.presence || "Not reported"},
                       {"Default output", data.audio_session.output.presence || "Not reported"},
                       {"Default input", data.audio_session.input.presence || "Not reported"}])
      lines << "- **Audio device:** Unknown" if data.audio.empty?
      data.audio.each do |device|
        lines << "### #{device.name}"
        add_rows(lines, [{"Name", device.name}, {"Device ID", device.id},
                         {"Driver", device.driver}, {"Codecs", device.codecs.join("\n")}])
      end
    end

    private def inputs_section(lines : Array(String), data : Snapshot) : Nil
      lines << "- **Input device:** Unknown" if data.inputs.empty?
      data.inputs.each do |device|
        lines << "### #{device.name}"
        add_rows(lines, [{"Type", input_kind(device.kind)}, {"Connection", device.bus},
                         {"Vendor ID", device.vendor_id}, {"Product ID", device.product_id}])
      end
    end

    private def network_section(lines : Array(String), data : Snapshot, include_identifiers : Bool) : Nil
      lines << "- **Network adapters:** None" if data.connectivity.devices.empty?
      data.connectivity.devices.each do |device|
        title = [network_kind(device.kind), device.interface, device.connection].reject(&.empty?).join(" · ")
        lines << "### #{title}"
        rows = [] of Tuple(String, String)
        rows << {"Model", device.name} unless device.name.empty?
        rows << {"Interface", device.interface}
        rows << {"Status", network_state(device.state)}
        rows << {"Connection profile", device.connection} unless device.connection.empty?
        rows << {"Link speed", link_speed(device.speed_mbps)}
        unless device.duplex.empty? || device.duplex == "unknown"
          rows << {"Duplex", device.duplex == "full" ? "Full duplex" : (device.duplex == "half" ? "Half duplex" : device.duplex)}
        end
        rows << {"MAC address", device.mac}
        rows << {"Permanent MAC address", device.permanent_mac} unless device.permanent_mac.empty?
        rows << {"MTU", device.mtu > 0 ? "#{device.mtu} B" : ""}
        rows << {"Kernel driver", device.driver}
        if device.kind == "wifi"
          rows << {"SSID", device.ssid}
          rows << {"Access point (BSSID)", device.bssid}
          rows << {"Signal strength", device.signal.try { |signal| "#{signal}%" } || ""}
          rows << {"Frequency", device.frequency_mhz > 0 ? "#{device.frequency_mhz} MHz" : ""}
          rows << {"Security", device.security == "open" ? "Open network" : device.security}
        end
        add_rows(lines, rows)
        network_addresses(lines, device.ipv4, 4, include_identifiers)
        network_addresses(lines, device.ipv6, 6, include_identifiers)
      end
    end

    private def bluetooth_section(lines : Array(String), data : Snapshot) : Nil
      add_rows(lines, [{"Bluetooth adapters", "None"}]) if data.connectivity.bluetooth.empty?
      data.connectivity.bluetooth.each do |adapter|
        title = adapter.name.empty? || adapter.name == adapter.id ? adapter.id : "#{adapter.id} · #{adapter.name}"
        lines << "### #{title}"
        add_rows(lines, [{"Name", adapter.name}, {"MAC address", adapter.address},
                         {"Enabled", enabled(adapter.powered)}, {"Bluetooth version", adapter.version},
                         {"Link speed", "Not reported"}, {"Discoverable", enabled(adapter.discoverable)},
                         {"Pairable", enabled(adapter.pairable)},
                         {"Kernel driver", adapter.driver}] + [{"Connected devices", adapter.devices.count(&.connected).to_s}])
        adapter.devices.each do |device|
          lines << "### #{device.name.presence || device.address.presence || "Bluetooth device"}"
          device_rows = [{"MAC address", device.address},
                         {"Connected", enabled(device.connected)}, {"Paired", enabled(device.paired)}]
          device_rows << {"Signal strength", "#{device.rssi} dBm"} if device.connected && device.rssi
          add_rows(lines, device_rows)
        end
      end
    end

    private def network_addresses(lines : Array(String), config : NetworkAddress, version : Int32, include_identifiers : Bool) : Nil
      missing = config.available ? "None" : "Unknown"
      prefix = "IPv#{version} · "
      unless include_identifiers
        add_rows(lines, [{prefix + "Address configuration", address_method(config.method)}, {prefix + "DHCP", enabled(config.dhcp)}])
        return
      end
      add_rows(lines, [{prefix + "IP addresses", config.addresses.empty? ? missing : config.addresses.join("\n")},
                       {prefix + "Address configuration", address_method(config.method)},
                       {prefix + "DHCP", enabled(config.dhcp)},
                       {prefix + "Gateway", config.gateway.empty? ? missing : config.gateway},
                       {prefix + "DNS servers", config.dns.empty? ? missing : config.dns.join("\n")},
                       {prefix + "Search domains", config.domains.join("\n")}])
    end

    private def system_section(lines : Array(String), data : Snapshot) : Nil
      lines << "### System"
      add_rows(lines, [{"Operating System", data.os}, {"Kernel", data.kernel},
                       {"Desktop Environment", data.desktop}, {"Hostname", data.hostname},
                       {"Uptime", uptime_text(data.uptime)}])
      lines << "### Runtime environment"
      runtime = data.runtime
      virtualization = runtime.virtualization == "virtual-machine" ? "Virtual machine" : runtime.virtualization
      add_rows(lines, [{"Session type", unknown(runtime.session)}, {"System architecture", unknown(runtime.architecture)},
                       {"Virtualization", unknown(virtualization)}, {"Container", unknown(runtime.container)},
                       {"Application format", unknown(runtime.app_format)}])
    end
  end
end
