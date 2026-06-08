using System.Text.Json.Serialization;

namespace SCL.Core.Models;

public class VersionManifest
{
    [JsonPropertyName("latest")]
    public VersionManifestLatest Latest { get; set; } = new();

    [JsonPropertyName("versions")]
    public List<VersionManifestEntry> Versions { get; set; } = [];
}

public class VersionManifestLatest
{
    [JsonPropertyName("release")]
    public string Release { get; set; } = string.Empty;

    [JsonPropertyName("snapshot")]
    public string Snapshot { get; set; } = string.Empty;
}

public class VersionManifestEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("releaseTime")]
    public DateTime ReleaseTime { get; set; }
}
