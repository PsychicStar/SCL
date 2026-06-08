namespace SCL.Core.Models;

public class MinecraftVersion
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public DateTime ReleaseTime { get; set; }
    public bool IsInstalled { get; set; }
    public string VersionUrl { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;

    public string DisplayText => $"{Id} ({Type})";

    public string InstallStatus => IsInstalled ? "已安装" : "未安装";
}
