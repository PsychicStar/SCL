namespace SCL.Core.Models;

public class JavaInfo
{
    public string Path { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public int MajorVersion { get; set; }
    public string Vendor { get; set; } = string.Empty;
    public string DisplayText => $"Java {MajorVersion} ({Version}){(string.IsNullOrEmpty(Vendor) ? "" : $" - {Vendor}")}";
    public string ShortDisplay => $"Java {MajorVersion}";
}
