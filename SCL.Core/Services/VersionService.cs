using System.Text.Json;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class VersionService
{
    private readonly HttpClient _http;
    private VersionManifest? _cachedManifest;
    private DateTime _cacheTime;

    public VersionService(HttpClient http)
    {
        _http = http;
    }

    public async Task<VersionManifest> GetVersionManifestAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && _cachedManifest != null && (DateTime.UtcNow - _cacheTime).TotalMinutes < 10)
            return _cachedManifest;

        var json = await _http.GetStringAsync(
            "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json");
        _cachedManifest = JsonSerializer.Deserialize<VersionManifest>(json)
                          ?? throw new Exception("Failed to parse version manifest");
        _cacheTime = DateTime.UtcNow;
        return _cachedManifest;
    }

    public async Task<VersionDetails> GetVersionDetailsAsync(string url)
    {
        var json = await _http.GetStringAsync(url);
        return JsonSerializer.Deserialize<VersionDetails>(json)
               ?? throw new Exception("Failed to parse version details");
    }
}
