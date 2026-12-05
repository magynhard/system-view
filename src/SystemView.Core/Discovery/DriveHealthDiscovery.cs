using System.Globalization;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static class DriveHealthDiscovery
{
    public const string Service = "org.freedesktop.UDisks2";
    public const string Root = "/org/freedesktop/UDisks2";

    /// <summary>
    /// Read only the daemon's cached properties: never open devices or trigger an
    /// update, which could wake a sleeping disk or require authorization.
    /// </summary>
    public static IReadOnlyList<Drive> Scan(IReadOnlyList<Drive> drives, INetworkBus bus)
    {
        var result = new List<Drive>(drives.Count);
        foreach (var drive in drives)
        {
            var block = bus.Properties(Service, $"{Root}/block_devices/{drive.Name}", $"{Service}.Block");
            var path = block?["Drive"]?.AsString() ?? string.Empty;
            if (string.IsNullOrEmpty(path) || path == "/")
            {
                result.Add(drive);
                continue;
            }

            var ata = bus.Properties(Service, path, $"{Service}.Drive.Ata");
            var nvme = ata.HasValue ? null : bus.Properties(Service, path, $"{Service}.NVMe.Controller");
            result.Add(drive with { Health = Parse(ata, nvme) });
        }

        return result;
    }

    public static DriveHealth Parse(NetworkValue? ata, NetworkValue? nvme)
    {
        if (ata.HasValue)
        {
            var a = ata.Value;
            if (a["SmartSupported"]?.AsBoolean() != true ||
                a["SmartEnabled"]?.AsBoolean() != true ||
                GetUInt64(a["SmartUpdated"]) == 0)
            {
                return new DriveHealth();
            }

            var temperature = GetDouble(a["SmartTemperature"]);
            var seconds = GetUInt64(a["SmartPowerOnSeconds"]);
            return new DriveHealth(
                Failing: a["SmartFailing"]?.AsBoolean(),
                Temperature: temperature > 0 && double.IsFinite(temperature) ? temperature - 273.15 : null,
                PowerOnHours: seconds > 0 ? seconds / 3600UL : null,
                UpdatedAt: GetUInt64(a["SmartUpdated"]));
        }

        if (nvme.HasValue && GetUInt64(nvme.Value["SmartUpdated"]) > 0)
        {
            var n = nvme.Value;
            var warning = n["SmartCriticalWarning"];
            var tempVar = n["SmartTemperature"]?.RawVariant;
            var kelvin = tempVar is not null && tempVar.GetTypeString() == "q" ? (double)tempVar.GetUint16() : 0.0;
            var hours = GetUInt64(n["SmartPowerOnHours"]);
            bool? failing = warning.HasValue && warning.Value.RawVariant.GetTypeString() == "as"
                ? warning.Value.Children().Count > 0
                : null;

            return new DriveHealth(
                Failing: failing,
                Temperature: kelvin > 0 ? kelvin - 273.15 : null,
                PowerOnHours: hours > 0 ? hours : null,
                UpdatedAt: GetUInt64(n["SmartUpdated"]));
        }

        return new DriveHealth();
    }

    public static string UpdatedText(ulong? value)
    {
        if (!value.HasValue || value.Value > (ulong)long.MaxValue)
        {
            return string.Empty;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeSeconds((long)value.Value)
                .ToLocalTime()
                .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static ulong GetUInt64(NetworkValue? value)
    {
        var variant = value?.RawVariant;
        return variant is not null && variant.GetTypeString() == "t" ? variant.GetUint64() : 0UL;
    }

    private static double GetDouble(NetworkValue? value)
    {
        var variant = value?.RawVariant;
        return variant is not null && variant.GetTypeString() == "d" ? variant.GetDouble() : 0.0;
    }
}
