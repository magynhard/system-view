using SystemView.Core.Discovery;
using SystemView.Tests.Support;
using Xunit;

namespace SystemView.Tests;

public sealed class NetworkTests
{
    [Fact]
    public void CombinesPerInterfaceLanConfigurationWithPhysicalLinkParameters()
    {
        var data = NetworkDiscovery.Scan(FixtureNetworkBus.CreateNetworkFiles(), new FixtureNetworkBus());
        var lan = data.Devices.First(d => d.Interface == "enp1s0");
        Assert.Equal("Realtek Example 2.5GbE", lan.Name);
        Assert.Equal("ethernet", lan.Kind);
        Assert.Equal(2500.0, lan.SpeedMbps);
        Assert.Equal("full", lan.Duplex);
        Assert.Equal("02:11:22:33:44:55", lan.Mac);
        Assert.Equal("00:11:22:33:44:55", lan.PermanentMac);
        Assert.Equal(["192.0.2.10/24"], lan.Ipv4.Addresses);
        Assert.True(lan.Ipv4.Dhcp);
        Assert.Equal(["192.0.2.53", "192.0.2.54"], lan.Ipv4.Dns);
        Assert.Equal("192.0.2.1", lan.Ipv4.Gateway);
        Assert.Equal(["example.test"], lan.Ipv4.Domains);
        Assert.Equal(["2001:db8::10/64", "fe80::10/64"], lan.Ipv6.Addresses);
        Assert.Null(lan.Ipv6.Dhcp);
        Assert.Equal("fe80::1", lan.Ipv6.Gateway);
        Assert.Equal(["2001:db8:0:0:0:0:0:53"], lan.Ipv6.Dns);
    }

    [Fact]
    public void ReadsActiveWifiAndBluetoothWithoutScanning()
    {
        var bus = new FixtureNetworkBus();
        var data = NetworkDiscovery.Scan(FixtureNetworkBus.CreateNetworkFiles(), bus);
        var wifi = data.Devices.First(d => d.Kind == "wifi");
        Assert.Equal("Test ä", wifi.Ssid);
        Assert.Equal(866.7, wifi.SpeedMbps);
        Assert.Equal(82, wifi.Signal);
        Assert.Equal(5180u, wifi.FrequencyMhz);
        Assert.Equal("WPA2 / WPA3", wifi.Security);
        Assert.Equal("00:ab:cd:ef:12:34", wifi.Bssid);
        Assert.False(wifi.Ipv4.Dhcp);
        Assert.Equal(["198.51.100.53"], wifi.Ipv4.Dns);
        Assert.True(wifi.Ipv6.Available);
        Assert.False(wifi.Ipv6.Dhcp);
        Assert.Equal(["GetAll", "GetDevices", "GetManagedObjects", "GetSettings"], bus.Calls.Select(c => c.Method).Distinct().OrderBy(m => m));

        var adapter = data.Bluetooth[0];
        Assert.Equal("Example Bluetooth", adapter.Name);
        Assert.Equal("5.3", adapter.Version);
        Assert.True(adapter.Powered);
        Assert.False(adapter.Discoverable);
        Assert.Equal(["Headphones", "Old mouse"], adapter.Devices.Select(d => d.Name));
        Assert.Equal((short)-48, adapter.Devices[0].Rssi);
    }

    [Fact]
    public void RetainsPhysicalLinksWithoutDBusAndHandlesOweAndUnusualSsids()
    {
        var files = FixtureNetworkBus.CreateNetworkFiles();
        files.Directories["/sys/class/bluetooth"] = ["hci0", "hci0:1"];
        var offline = NetworkDiscovery.Scan(files);
        Assert.Equal(["enp1s0", "enp2s0", "wlan0"], offline.Devices.Select(d => d.Interface));
        Assert.Equal("connected", offline.Devices[0].State);
        Assert.Equal(2500.0, offline.Devices[0].SpeedMbps);
        Assert.False(offline.Devices[0].Ipv4.Available);
        Assert.Equal("disconnected", offline.Devices[1].State);
        Assert.Equal(0.0, offline.Devices[1].SpeedMbps);
        Assert.Equal(["hci0"], offline.Bluetooth.Select(b => b.Id));
        Assert.Null(offline.Bluetooth[0].Powered);

        var bus = new FixtureNetworkBus();
        bus.PropertiesMap[("/nm/AP/1", "org.freedesktop.NetworkManager.AccessPoint")] =
            "({'Ssid': <[byte 0x3c, 0x26, 0x00, 0xff]>, 'RsnFlags': <uint32 2048>},)";
        var wifi = NetworkDiscovery.Scan(FixtureNetworkBus.CreateNetworkFiles(), bus).Devices.First(d => d.Kind == "wifi");
        Assert.Equal("OWE", wifi.Security);
        Assert.Equal("<&\uFFFD\uFFFD", wifi.Ssid);
    }

    [Fact]
    public void KeepsBluetoothAndNetworkManagerIndependent()
    {
        var bus = new FixtureNetworkBus();
        bus.Replies.Remove(("/org/freedesktop/NetworkManager", "GetDevices"));
        var data = NetworkDiscovery.Scan(FixtureNetworkBus.CreateNetworkFiles(), bus);
        Assert.False(data.Devices[0].Ipv4.Available);
        Assert.Equal("5.3", data.Bluetooth[0].Version);

        bus = new FixtureNetworkBus();
        bus.Replies.Remove(("/", "GetManagedObjects"));
        data = NetworkDiscovery.Scan(FixtureNetworkBus.CreateNetworkFiles(), bus);
        Assert.Equal("192.0.2.1", data.Devices[0].Ipv4.Gateway);
        Assert.Empty(data.Bluetooth);
    }
}
