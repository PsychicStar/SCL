using System.Text.Json.Serialization;

namespace SCL.Core.Models;

public class GameInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = string.Empty;
    public string VersionId { get; set; } = string.Empty;
    public string JavaPath { get; set; } = string.Empty;
    public int MaxMemoryMb { get; set; } = 4096;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [JsonIgnore]
    public string DisplayInfo =>
        string.IsNullOrEmpty(VersionId) ? "未选择版本" : $"版本 {VersionId}";
}
