using System.Reflection;
using System.Text.Json;
using SystemView.Core.Json;
using SystemView.Core.Models;

namespace SystemView.Core.Discovery;

public static class RamIdentifiers
{
    private static readonly IReadOnlyDictionary<string, RamIdentity> Mappings = LoadMappings();
    private static readonly IReadOnlyList<string> Prefixes = Mappings.Keys
        .OrderByDescending(prefix => prefix.Length)
        .ThenBy(prefix => prefix, StringComparer.Ordinal)
        .ToList();

    private static readonly HashSet<string> UnknownManufacturers = new(StringComparer.OrdinalIgnoreCase)
    {
        "unknown",
        "not specified",
        "not provided",
        "<bad index>",
    };

    private static IReadOnlyDictionary<string, RamIdentity> LoadMappings()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ram-identifiers.json")
            ?? throw new InvalidOperationException("Embedded resource 'ram-identifiers.json' not found.");
        return JsonSerializer.Deserialize(stream, SystemViewJsonContext.Default.DictionaryStringRamIdentity)
            ?? new Dictionary<string, RamIdentity>();
    }

    public static RamIdentity Identify(string partNumber, string reportedManufacturer = "")
    {
        var normalized = partNumber.Trim().ToUpperInvariant();
        var prefix = Prefixes.FirstOrDefault(candidate => normalized.StartsWith(candidate, StringComparison.Ordinal));
        var mapped = prefix is not null ? Mappings[prefix] : new RamIdentity();
        var manufacturer = reportedManufacturer.Trim();
        if (UnknownManufacturers.Contains(manufacturer))
        {
            manufacturer = string.Empty;
        }

        return new RamIdentity(
            string.IsNullOrEmpty(manufacturer) ? mapped.Manufacturer : manufacturer,
            mapped.Series);
    }
}
