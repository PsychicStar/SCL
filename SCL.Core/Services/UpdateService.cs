using System.Text.Json;

namespace SCL.Core.Services;

/// <summary>
/// Checks GitHub Releases for newer versions of SCL Launcher.
/// Non-blocking — failures are silently ignored (no network = no banner).
/// </summary>
public class UpdateService
{
    private readonly HttpClient _http;
    private readonly LogService _log;

    /// <summary>Current launcher version. Bump this on each release.</summary>
    public const string CurrentVersion = "1.0.0";

    /// <summary>GitHub owner/repo — change this to your actual repo.</summary>
    public const string RepoOwner = "PsychicStar";
    public const string RepoName = "SCL";

    public UpdateService(HttpClient http, LogService log)
    {
        _http = http;
        _log = log;
    }

    /// <summary>
    /// Returns a ReleaseInfo if a newer version is available, null otherwise.
    /// </summary>
    public async Task<ReleaseInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            var url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
            _http.DefaultRequestHeaders.UserAgent.TryParseAdd("SCL-Launcher/1.0");

            var json = await _http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var name = root.GetProperty("name").GetString() ?? tag;
            var htmlUrl = root.GetProperty("html_url").GetString() ?? "";
            var body = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";

            var latestVersion = StripLeadingV(tag);

            if (IsNewer(latestVersion, CurrentVersion))
            {
                _log.Info($"Update available: {CurrentVersion} → {latestVersion} ({name})");
                return new ReleaseInfo
                {
                    Version = latestVersion,
                    Name = name,
                    Url = htmlUrl,
                    Body = body,
                };
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Network errors, rate-limits, or repo not found — silently skip
            System.Diagnostics.Debug.WriteLine($"Update check failed: {ex.Message}");
        }

        return null;
    }

    private static string StripLeadingV(string tag) =>
        tag.StartsWith('v') || tag.StartsWith('V') ? tag[1..] : tag;

    /// <summary>Simple semver comparison: major.minor.patch.</summary>
    private static bool IsNewer(string latest, string current)
    {
        if (!Version.TryParse(latest, out var lv)) return false;
        if (!Version.TryParse(current, out var cv)) return false;
        return lv > cv;
    }
}

/// <summary>Info about a newer GitHub release.</summary>
public class ReleaseInfo
{
    public string Version { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}
