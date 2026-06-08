using System.Text.Json;
using System.Text.Json.Nodes;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class FabricService
{
    private readonly HttpClient _http;
    private readonly ConfigService _config;
    private readonly DownloadService _download;
    private readonly LogService _log;

    public FabricService(HttpClient http, ConfigService config, DownloadService download, LogService log)
    {
        _http = http;
        _config = config;
        _download = download;
        _log = log;
    }

    public async Task<List<string>> GetSupportedVersionsAsync()
    {
        try
        {
            var json = await _http.GetStringAsync("https://meta.fabricmc.net/v2/versions/game");
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.EnumerateArray()
                .Select(e => e.GetProperty("version").GetString()!)
                .ToList();
        }
        catch (Exception ex)
        {
            _log.Error($"获取 Fabric 版本列表失败: {ex.Message}");
            return [];
        }
    }

    public async Task<string?> InstallFabricAsync(string mcVersionId, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        // Ensure vanilla version is installed first
        if (!_config.IsVersionInstalled(mcVersionId))
        {
            _log.Error($"请先安装 Minecraft {mcVersionId}");
            return null;
        }

        _log.Info($"正在获取 Fabric 信息 for {mcVersionId}...");

        // Get latest loader version
        var loaderJson = await _http.GetStringAsync(
            $"https://meta.fabricmc.net/v2/versions/loader/{mcVersionId}", ct);
        using var loaderDoc = JsonDocument.Parse(loaderJson);
        var loaderVersion = loaderDoc.RootElement.EnumerateArray()
            .FirstOrDefault(e => e.GetProperty("stable").GetBoolean())
            .GetProperty("version").GetString();
        if (loaderVersion == null)
            loaderVersion = loaderDoc.RootElement[0].GetProperty("version").GetString()!;

        // Get Fabric profile JSON
        var profileUrl = $"https://meta.fabricmc.net/v2/versions/loader/{mcVersionId}/{loaderVersion}/profile/json";
        var profileJson = await _http.GetStringAsync(profileUrl, ct);
        var profile = JsonNode.Parse(profileJson)!;

        var versionId = profile["id"]?.GetValue<string>() ?? $"fabric-loader-{loaderVersion}-{mcVersionId}";
        var versionDir = Path.Combine(_config.VersionsDir, versionId);
        Directory.CreateDirectory(versionDir);

        // Save version JSON
        var jsonPath = Path.Combine(versionDir, $"{versionId}.json");
        await File.WriteAllTextAsync(jsonPath, profileJson, ct);

        // Download Fabric libraries
        var libraries = profile["libraries"]?.AsArray();
        if (libraries != null)
        {
            var downloadTasks = new List<(string url, string path, string? sha1)>();
            foreach (var lib in libraries)
            {
                var name = lib!["name"]?.GetValue<string>() ?? "";
                var artifact = lib["downloads"]?["artifact"];
                if (artifact == null) continue;

                var url = artifact["url"]?.GetValue<string>();
                var path = artifact["path"]?.GetValue<string>();
                if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(path)) continue;

                var sha1 = artifact["sha1"]?.GetValue<string>();

                var savePath = Path.Combine(_config.LibrariesDir, path);
                var saveDir = Path.GetDirectoryName(savePath);
                if (!string.IsNullOrEmpty(saveDir) && !Directory.Exists(saveDir))
                    Directory.CreateDirectory(saveDir);

                if (!File.Exists(savePath))
                    downloadTasks.Add((url, savePath, sha1));
            }

            if (downloadTasks.Count > 0)
            {
                _log.Info($"正在下载 {downloadTasks.Count} 个 Fabric 库文件...");
                await _download.DownloadParallelAsync(downloadTasks, progress, ct);
            }
        }

        _log.Info($"Fabric {loaderVersion} for {mcVersionId} 安装完成!");
        return versionId;
    }
}
