require "json"
require "./inventory"
require "./firmware"

module SystemView::CLIJSON
  extend self

  # Explicit field lists keep the CLI schema independent of the inventory records.
  private macro fields(record, *names)
    { {% for name in names %} {{name.id}}: {{record}}.{{name.id}}, {% end %} }
  end

  def summary(data : Snapshot)
    {
      schema_version: 1, report: "summary",
      system: fields(data, :os, :kernel, :desktop),
      processor: fields(data.processor, :name, :cores, :threads),
      mainboard: fields(data.mainboard, :name, :vendor),
      memory: {installed_bytes: data.memory.installed},
      graphics: data.graphics.map { |gpu| {name: gpu.name, vendor: gpu.vendor, board_vendor: gpu.board_vendor, memory_bytes: gpu.memory} },
      drives: data.drives.map { |drive| fields(drive, :model, :bytes) },
      monitors: data.monitors.map { |monitor| fields(monitor, :vendor, :model, :connector, :preferred_mode) },
    }
  end

  def details(data : Snapshot, include_identifiers : Bool, firmware : FirmwareDetails? = nil)
    cpu = data.processor
    memory = data.memory
    system = fields(data, :os, :kernel, :desktop, :product).merge({uptime_seconds: data.uptime})
    printers = {available: data.printers.available, count: data.printers.names.size}
    report = {
      schema_version: 1, report: "details",
      system: include_identifiers ? system.merge({hostname: data.hostname}) : system,
      runtime: fields(data.runtime, :session, :architecture, :virtualization, :container, :app_format),
      processor: fields(cpu, :name, :vendor, :architecture, :cores, :threads, :sockets, :family, :model_id, :stepping, :flags).merge({
        clocks: fields(cpu.clocks, :minimum_khz, :maximum_khz, :base_khz, :current_min_khz, :current_max_khz, :steps_khz, :driver, :governor, :boost),
        caches: cpu.caches.map { |cache| fields(cache, :level, :kind, :bytes, :instances, :line_bytes, :ways) },
      }),
      mainboard: fields(data.mainboard, :name, :vendor, :version, :bios_vendor, :bios_version, :bios_date, :boot_mode, :secure_boot, :tpm_present, :tpm_versions),
      memory: {
        installed_bytes: memory.installed, usable_bytes: memory.total,
        available_bytes: memory.available, swap_bytes: memory.swap,
        modules: memory.modules.map do |mod|
          fields(mod, :slot, :bytes, :part_number, :kind, :speed_mts, :manufacturer, :series).merge({
            voltage_volts: mod.voltage, minimum_voltage_volts: mod.minimum_voltage, maximum_voltage_volts: mod.maximum_voltage,
          })
        end,
      },
      graphics: data.graphics.map do |gpu|
        fields(gpu, :name, :vendor_id, :device_id, :driver, :address, :model, :vendor, :board_vendor,
          :board_model, :model_group, :subsystem_id, :revision, :clock_mhz, :memory_clock_mhz,
          :pcie_current, :pcie_maximum, :power_watts).merge({memory_bytes: gpu.memory, utilization_percent: gpu.utilization})
      end,
      drives: data.drives.map do |drive|
        fields(drive, :name, :model, :vendor, :bytes, :kind, :removable, :connection).merge({
          health: fields(drive.health, :failing, :power_on_hours).merge({
            temperature_celsius: drive.health.temperature, updated_at_unix_seconds: drive.health.updated_at,
          }),
        })
      end,
      monitors: data.monitors.map do |monitor|
        info = fields(monitor, :connector, :model, :vendor, :product_id, :width_mm, :height_mm, :preferred_mode,
          :preferred_hz, :modes, :active, :number, :primary, :current_mode, :current_hz, :graphics_address)
        include_identifiers ? info.merge({serial: monitor.serial}) : info
      end,
      audio: data.audio.map { |device| fields(device, :name, :id, :driver, :codecs) },
      audio_session: include_identifiers ? fields(data.audio_session, :server, :output, :input) : fields(data.audio_session, :server),
      input_devices: data.inputs.map { |device| fields(device, :name, :kind, :bus, :vendor_id, :product_id) },
      cameras: data.video_devices.map { |device| fields(device, :name, :device, :kind) },
      printers: include_identifiers ? printers.merge({names: data.printers.names}) : printers,
      network: data.connectivity.devices.map { |device| network(device, include_identifiers) },
      bluetooth: data.connectivity.bluetooth.map { |adapter| bluetooth(adapter, include_identifiers) },
      power: {
        batteries: data.power_supply.batteries.map do |battery|
          fields(battery, :name, :vendor, :model, :status, :percent, :full, :design, :unit, :cycles, :remaining_seconds).merge({power_watts: battery.power})
        end,
        adapters: data.power_supply.adapters.map { |adapter| fields(adapter, :name, :online) },
      },
      sensors: data.sensors.map do |sensor|
        fields(sensor, :id, :chip, :label, :kind, :value).merge({unit: sensor.kind == "temp" ? "celsius" : "rpm"})
      end,
    }
    return report unless firmware
    report.merge({firmware: {
      processors: firmware.processors.map do |cpu_entry|
        fields(cpu_entry, :socket, :upgrade, :capabilities, :characteristics).merge({
          voltage_volts:        measurement(cpu_entry.voltage, " V"),
          external_clock_mhz:   measurement(cpu_entry.external_clock, " MHz"),
          maximum_clock_mhz:    measurement(cpu_entry.maximum_clock, " MHz"),
          configured_clock_mhz: measurement(cpu_entry.configured_clock, " MHz"),
        })
      end,
      memory: firmware.memory.map do |module_entry|
        fields(module_entry, :slot, :bank, :manufacturer, :part_number).merge({
          voltage_volts:         measurement(module_entry.voltage, " V"),
          minimum_voltage_volts: measurement(module_entry.minimum_voltage, " V"),
          maximum_voltage_volts: measurement(module_entry.maximum_voltage, " V"),
        })
      end,
    }})
  end

  private def measurement(value : String, suffix : String) : Float64?
    return nil unless value.ends_with?(suffix)
    number = value.rchop(suffix).to_f64?
    number if number && number.finite? && number > 0
  end

  private def network(device : NetworkDevice, include_identifiers : Bool)
    info = fields(device, :interface, :kind, :name, :driver, :state, :speed_mbps, :duplex, :frequency_mhz, :security).merge({
      mtu_bytes: device.mtu, signal_percent: device.signal,
      ipv4: address(device.ipv4, include_identifiers), ipv6: address(device.ipv6, include_identifiers),
    })
    include_identifiers ? info.merge(fields(device, :mac, :permanent_mac, :connection, :ssid, :bssid)) : info
  end

  private def address(config : NetworkAddress, include_identifiers : Bool)
    info = fields(config, :available, :method, :dhcp)
    include_identifiers ? info.merge(fields(config, :addresses, :gateway, :dns, :domains)) : info
  end

  private def bluetooth(adapter : BluetoothAdapter, include_identifiers : Bool)
    info = fields(adapter, :id, :powered, :discoverable, :pairable, :version, :driver, :roles).merge({
      devices: adapter.devices.map do |device|
        status = fields(device, :connected, :paired).merge({rssi_dbm: device.rssi})
        include_identifiers ? status.merge(fields(device, :name, :address)) : status
      end,
    })
    include_identifiers ? info.merge(fields(adapter, :name, :address)) : info
  end
end
