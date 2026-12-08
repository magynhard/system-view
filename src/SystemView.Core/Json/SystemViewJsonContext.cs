using System.Text.Json.Serialization;
using SystemView.Core.Cli;
using SystemView.Core.Models;
using SystemView.Core.Updater;

namespace SystemView.Core.Json;

public sealed class PactlInfoDto
{
    [JsonPropertyName("server_name")]
    public string? ServerName { get; set; }

    [JsonPropertyName("default_sink_name")]
    public string? DefaultSinkName { get; set; }

    [JsonPropertyName("default_source_name")]
    public string? DefaultSourceName { get; set; }
}

public sealed class PactlDeviceDto
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(Dictionary<string, RamIdentity>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(PactlInfoDto))]
[JsonSerializable(typeof(List<PactlDeviceDto>))]
[JsonSerializable(typeof(UpdateStatePayload))]
[JsonSerializable(typeof(GitHubReleaseDto))]
[JsonSerializable(typeof(CliSummaryReport))]
[JsonSerializable(typeof(CliDetailsReport))]
[JsonSerializable(typeof(CliUpdateCheckJson))]
[JsonSerializable(typeof(CliSelfUpdateUpToDateJson))]
[JsonSerializable(typeof(CliSelfUpdateInstalledJson))]
[JsonSerializable(typeof(CliCommandStatusJson))]
public partial class SystemViewJsonContext : JsonSerializerContext;
