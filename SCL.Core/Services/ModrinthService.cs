using System.Text.Json;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class ModrinthService
{
    private readonly HttpClient _http;
    private readonly ConfigService _config;
    private readonly DownloadService _download;
    private readonly LogService _log;
    private const string BaseUrl = "https://api.modrinth.com/v2";

    public ModrinthService(HttpClient http, ConfigService config, DownloadService download, LogService log)
    {
        _http = http;
        _config = config;
        _download = download;
        _log = log;
    }

    public async Task<ModrinthSearchResult?> SearchProjectsAsync(string projectType, string? query = null, int limit = 20, int offset = 0, CancellationToken ct = default)
    {
        try
        {
            var facetsJson = $"[[\"project_type:{projectType}\"]]";
            var queryParam = string.IsNullOrEmpty(query) ? "" : $"&query={Uri.EscapeDataString(query)}";
            var url = $"{BaseUrl}/search?facets={Uri.EscapeDataString(facetsJson)}{queryParam}&limit={limit}&offset={offset}";

            _log.Info($"Modrinth search: type={projectType} offset={offset} limit={limit}");
            var json = await _http.GetStringAsync(url, ct);
            var result = JsonSerializer.Deserialize<ModrinthSearchResult>(json);
            _log.Info($"Modrinth found {result?.Hits.Count ?? 0} results (total: {result?.TotalHits ?? 0})");
            return result;
        }
        catch (Exception ex)
        {
            _log.Error($"Modrinth search failed: {ex.Message}");
            return null;
        }
    }

    public async Task<List<ModrinthVersion>> GetProjectVersionsAsync(string projectId, string? mcVersion = null, CancellationToken ct = default)
    {
        try
        {
            var url = $"{BaseUrl}/project/{projectId}/version";
            if (!string.IsNullOrEmpty(mcVersion))
                url += $"?game_versions=[\"{mcVersion}\"]";

            var json = await _http.GetStringAsync(url, ct);
            return JsonSerializer.Deserialize<List<ModrinthVersion>>(json) ?? [];
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to get project versions for {projectId}: {ex.Message}");
            return [];
        }
    }

    public async Task DownloadProjectFileAsync(ModrinthVersion version, string saveDir, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var primaryFile = version.Files.FirstOrDefault(f => f.Primary) ?? version.Files.FirstOrDefault();
        if (primaryFile == null) return;

        var savePath = Path.Combine(saveDir, primaryFile.Filename);
        Directory.CreateDirectory(saveDir);

        await _download.DownloadFileAsync(primaryFile.Url, savePath, progress, ct);

        // Also download dependency project files if any
        if (version.Dependencies != null)
        {
            foreach (var dep in version.Dependencies)
            {
                if (dep.DependencyType != "required" || string.IsNullOrEmpty(dep.ProjectId))
                    continue;

                try
                {
                    var depVersions = await GetProjectVersionsAsync(dep.ProjectId, null, ct);
                    var depVersion = depVersions.FirstOrDefault();
                    if (depVersion != null)
                        await DownloadProjectFileAsync(depVersion, saveDir, null, ct);
                }
                catch (Exception ex)
                {
                    _log.Error($"Dependency download failed for {dep.ProjectId}: {ex.Message}");
                }
            }
        }
    }
}
