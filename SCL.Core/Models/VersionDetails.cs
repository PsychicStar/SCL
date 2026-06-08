using System.Text.Json;
using System.Text.Json.Serialization;

namespace SCL.Core.Models;

public class VersionDetails
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("mainClass")]
    public string MainClass { get; set; } = string.Empty;

    [JsonPropertyName("minecraftArguments")]
    public string MinecraftArguments { get; set; } = string.Empty;

    [JsonPropertyName("assets")]
    public string Assets { get; set; } = string.Empty;

    [JsonPropertyName("assetIndex")]
    public VersionAssetIndex AssetIndex { get; set; } = new();

    [JsonPropertyName("libraries")]
    public List<VersionLibrary> Libraries { get; set; } = [];

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("downloads")]
    public VersionDownloads Downloads { get; set; } = new();

    [JsonPropertyName("arguments")]
    public VersionArguments? Arguments { get; set; }

    [JsonPropertyName("logging")]
    public VersionLogging? Logging { get; set; }

    [JsonPropertyName("minimumLauncherVersion")]
    public int MinimumLauncherVersion { get; set; }

    [JsonIgnore]
    public bool UsesNewArguments => Arguments != null;
}

public class VersionArguments
{
    [JsonPropertyName("game")]
    public List<JsonElement> Game { get; set; } = [];

    [JsonPropertyName("jvm")]
    public List<JsonElement> Jvm { get; set; } = [];
}

public class VersionLogging
{
    [JsonPropertyName("client")]
    public VersionLoggingClient Client { get; set; } = new();
}

public class VersionLoggingClient
{
    [JsonPropertyName("argument")]
    public string Argument { get; set; } = string.Empty;

    [JsonPropertyName("file")]
    public VersionLoggingFile File { get; set; } = new();

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;
}

public class VersionLoggingFile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("sha1")]
    public string Sha1 { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
}

public class VersionDownloads
{
    [JsonPropertyName("client")]
    public VersionDownload Client { get; set; } = new();
}

public class VersionDownload
{
    [JsonPropertyName("sha1")]
    public string Sha1 { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
}

public class VersionAssetIndex
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("sha1")]
    public string Sha1 { get; set; } = string.Empty;

    [JsonPropertyName("totalSize")]
    public long TotalSize { get; set; }
}

public class VersionLibrary
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("downloads")]
    public VersionLibraryDownloads? Downloads { get; set; }

    [JsonPropertyName("natives")]
    public Dictionary<string, string>? Natives { get; set; }

    [JsonPropertyName("rules")]
    public List<JsonElement>? Rules { get; set; }
}

public class VersionLibraryDownloads
{
    [JsonPropertyName("artifact")]
    public VersionLibraryArtifact? Artifact { get; set; }

    [JsonPropertyName("classifiers")]
    public Dictionary<string, VersionLibraryArtifact>? Classifiers { get; set; }
}

public class VersionLibraryArtifact
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("sha1")]
    public string Sha1 { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }
}
