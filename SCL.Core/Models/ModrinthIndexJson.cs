using System.Text.Json.Serialization;

namespace SCL.Core.Models;

/// <summary>
/// .mrpack manifest (modrinth.index.json inside the ZIP).
/// </summary>
public class ModrinthIndexJson
{
    [JsonPropertyName("formatVersion")]
    public int FormatVersion { get; set; }

    [JsonPropertyName("game")]
    public string Game { get; set; } = "minecraft";

    [JsonPropertyName("versionId")]
    public string VersionId { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = string.Empty;

    [JsonPropertyName("files")]
    public List<ModrinthIndexFile> Files { get; set; } = [];

    [JsonPropertyName("dependencies")]
    public Dictionary<string, string> Dependencies { get; set; } = [];
}

public class ModrinthIndexFile
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("hashes")]
    public ModrinthIndexHashes? Hashes { get; set; }

    [JsonPropertyName("downloads")]
    public List<string> Downloads { get; set; } = [];

    [JsonPropertyName("fileSize")]
    public long FileSize { get; set; }

    /// <summary> Best download URL (first in the list). </summary>
    [JsonIgnore]
    public string? DownloadUrl => Downloads.Count > 0 ? Downloads[0] : null;
}

public class ModrinthIndexHashes
{
    [JsonPropertyName("sha1")]
    public string? Sha1 { get; set; }

    [JsonPropertyName("sha512")]
    public string? Sha512 { get; set; }
}
