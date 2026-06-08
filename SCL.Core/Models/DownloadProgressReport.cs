namespace SCL.Core.Models;

public class DownloadProgressReport
{
    public double Percentage { get; set; }
    public long BytesDownloaded { get; set; }
    public long TotalBytes { get; set; }
    public double SpeedMbps { get; set; }
    public TimeSpan? Eta { get; set; }

    public string SpeedText => SpeedMbps >= 1 ? $"{SpeedMbps:F1} MB/s" : $"{SpeedMbps * 1024:F0} KB/s";

    public string EtaText => Eta.HasValue
        ? Eta.Value.TotalMinutes >= 1
            ? $"{(int)Eta.Value.TotalMinutes}分{(int)Eta.Value.Seconds}秒"
            : $"{Eta.Value.Seconds}秒"
        : "";

    public string StatusText
    {
        get
        {
            var parts = new List<string>();
            if (Percentage > 0) parts.Add($"{Percentage:F0}%");
            if (SpeedMbps > 0) parts.Add(SpeedText);
            if (Eta.HasValue) parts.Add($"剩余 {EtaText}");
            if (TotalBytes > 0)
            {
                var totalMb = TotalBytes / 1024.0 / 1024.0;
                var doneMb = BytesDownloaded / 1024.0 / 1024.0;
                parts.Add(totalMb >= 1 ? $"{doneMb:F0}/{totalMb:F0} MB" : $"{BytesDownloaded / 1024}/{TotalBytes / 1024} KB");
            }
            return string.Join(" · ", parts);
        }
    }
}
