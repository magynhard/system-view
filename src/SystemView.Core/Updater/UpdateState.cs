using System.Text.Json;
using System.Text.Json.Serialization;
using SystemView.Core.Json;

namespace SystemView.Core.Updater;

public sealed class UpdateStatePayload
{
    [JsonPropertyName("last_update_check_at")]
    public string? LastUpdateCheckAt { get; set; }
}

/// <summary>
/// Lightweight atomic persistence for the 24-hour startup update check cooldown.
/// </summary>
public sealed class UpdateState
{
    public string Path { get; }

    public static string DefaultPath()
    {
        var baseDir = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        if (string.IsNullOrEmpty(baseDir))
        {
            baseDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
        }

        return System.IO.Path.Combine(baseDir, VersionInfo.AppId, "update-check.json");
    }

    public UpdateState(string? path = null)
    {
        Path = path ?? DefaultPath();
    }

    public string? LastUpdateCheckAt()
    {
        try
        {
            if (!File.Exists(Path))
            {
                return null;
            }

            var json = File.ReadAllText(Path);
            var payload = JsonSerializer.Deserialize(json, SystemViewJsonContext.Default.UpdateStatePayload);
            return payload?.LastUpdateCheckAt;
        }
        catch
        {
            return null;
        }
    }

    public void RecordUpdateCheck(DateTimeOffset? now = null)
    {
        try
        {
            var timestamp = (now ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
            var dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tmp = $"{Path}.tmp.{Environment.ProcessId}";
            var payload = new UpdateStatePayload { LastUpdateCheckAt = timestamp };
            var serialized = JsonSerializer.Serialize(payload, SystemViewJsonContext.Default.UpdateStatePayload) + "\n";
            File.WriteAllText(tmp, serialized);
            File.Move(tmp, Path, overwrite: true);
        }
        catch
        {
            // Cooldown persistence is best-effort.
        }
    }
}
