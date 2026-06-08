using System.Text.Json;
using SCL.Core.Models;

namespace SCL.Core.Services;

/// <summary>
/// CurseForge API integration using the v1 REST API.
/// Requires a free API key from https://console.curseforge.com/ — set CF_API_KEY below.
/// Provides mod, modpack, resource pack, shader, and world discovery.
/// </summary>
public class CurseForgeService
{
    private readonly HttpClient _http;
    private readonly DownloadService _download;
    private readonly LogService _log;
    private const string BaseUrl = "https://api.curseforge.com/v1";

    /// <summary>
    /// CurseForge API key. Get one for free at https://console.curseforge.com/
    /// Replace this placeholder with your real key.
    /// </summary>
    private const string CfApiKey = "$2a$10$iVLgq9lz16Tth4CVVK0LiOYpr1UurFJrZQq02s9vFv2Wioebf2hxW";

    public CurseForgeService(HttpClient http, DownloadService download, LogService log)
    {
        _http = http;
        _download = download;
        _log = log;
    }

    /// <summary>
    /// Adds the x-api-key header required by CurseForge v1 API.
    /// </summary>
    private void AddApiKey(HttpRequestMessage req)
    {
        req.Headers.Add("x-api-key", CfApiKey);
    }

    public async Task<List<CurseForgeProject>> SearchProjectsAsync(
        string section, string? query = null, int limit = 25, CancellationToken ct = default)
    {
        try
        {
            // Map our section names to CurseForge class IDs
            var classId = section switch
            {
                "modpack" => 4471,    // Modpacks
                "mod" => 6,           // Mods
                "resourcepack" => 12, // Resource Packs
                "shader" => 6552,     // Customization (shaders)
                "map" => 17,          // Worlds
                _ => 6
            };

            var gameVersion = section is "mod" or "modpack" ? "&gameVersion=1.20.1" : "";
            var sortField = section is "shader" or "map" or "resourcepack" ? 1 : 2; // 1=name, 2=popularity
            var queryParam = string.IsNullOrEmpty(query) ? "" : $"&searchFilter={Uri.EscapeDataString(query)}";

            var url = $"{BaseUrl}/mods/search?gameId=432&classId={classId}" +
                      $"&sortField={sortField}&sortOrder=desc&pageSize={limit}" +
                      $"{queryParam}{gameVersion}";

            _log.Info($"CurseForge search: section={section} classId={classId}");

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            AddApiKey(req);
            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();

            var json = await resp.Content.ReadAsStringAsync(ct);
            var result = JsonSerializer.Deserialize<CurseForgeSearchResult>(json);
            _log.Info($"CurseForge found {result?.Data.Count ?? 0} results");
            return result?.Data ?? [];
        }
        catch (Exception ex)
        {
            _log.Error($"CurseForge search failed: {ex.Message}");
            return [];
        }
    }

    public async Task<CurseForgeProject?> GetProjectAsync(int projectId, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/mods/{projectId}");
            AddApiKey(req);
            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();

            var json = await resp.Content.ReadAsStringAsync(ct);
            var result = JsonSerializer.Deserialize<CurseForgeProjectResponse>(json);
            return result?.Data;
        }
        catch (Exception ex)
        {
            _log.Error($"CurseForge project fetch failed: {ex.Message}");
            return null;
        }
    }

    public async Task<List<CurseForgeFile>> GetProjectFilesAsync(int projectId, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/mods/{projectId}/files?pageSize=5");
            AddApiKey(req);
            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();

            var json = await resp.Content.ReadAsStringAsync(ct);
            var result = JsonSerializer.Deserialize<CurseForgeFilesResponse>(json);
            return result?.Data ?? [];
        }
        catch (Exception ex)
        {
            _log.Error($"CurseForge files fetch failed: {ex.Message}");
            return [];
        }
    }

    public async Task DownloadFileAsync(CurseForgeFile file, string saveDir,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(file.DownloadUrl))
        {
            _log.Error($"No download URL for file {file.FileName}");
            return;
        }

        var savePath = Path.Combine(saveDir, file.FileName);
        Directory.CreateDirectory(saveDir);
        await _download.DownloadFileAsync(file.DownloadUrl, savePath, progress, ct);
    }
}
