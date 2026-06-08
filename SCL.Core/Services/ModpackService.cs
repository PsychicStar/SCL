using System.IO.Compression;
using System.Text.Json;
using SCL.Core.Models;

namespace SCL.Core.Services;

/// <summary>
/// Imports .mrpack modpacks — ZIP files containing modrinth.index.json + overrides.
/// Flow: extract → install MC version → install loader → download mods → extract overrides.
/// </summary>
public class ModpackService
{
    private readonly HttpClient _http;
    private readonly ConfigService _config;
    private readonly DownloadService _download;
    private readonly VersionService _versionService;
    private readonly FabricService _fabric;
    private readonly LogService _log;

    public ModpackService(
        HttpClient http, ConfigService config, DownloadService download,
        VersionService versionService, FabricService fabric, LogService log)
    {
        _http = http;
        _config = config;
        _download = download;
        _versionService = versionService;
        _fabric = fabric;
        _log = log;
    }

    /// <summary>
    /// Imports a .mrpack file and returns the created GameInstance name.
    /// </summary>
    public async Task<string?> ImportMrpackAsync(
        string mrpackPath,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(mrpackPath))
        {
            _log.Error($"Modpack file not found: {mrpackPath}");
            return null;
        }

        _log.Info($"Reading modpack: {Path.GetFileName(mrpackPath)}");

        // Step 1: Extract modrinth.index.json from the ZIP
        using var zip = ZipFile.OpenRead(mrpackPath);
        var indexEntry = zip.GetEntry("modrinth.index.json");
        if (indexEntry == null)
        {
            _log.Error("Invalid .mrpack: modrinth.index.json not found");
            return null;
        }

        using var indexStream = indexEntry.Open();
        var index = await JsonSerializer.DeserializeAsync<ModrinthIndexJson>(indexStream, cancellationToken: ct);
        if (index == null)
        {
            _log.Error("Invalid .mrpack: failed to parse modrinth.index.json");
            return null;
        }

        _log.Info($"Modpack: {index.Name} (MC {index.VersionId}, {index.Files.Count} files)");

        // Step 2: Ensure MC version is installed
        var mcVersionId = index.Dependencies.GetValueOrDefault("minecraft") ?? index.VersionId;
        var effectiveVersionId = mcVersionId;

        if (!_config.IsVersionInstalled(mcVersionId))
        {
            _log.Info($"Installing Minecraft {mcVersionId}...");
            var manifest = await _versionService.GetVersionManifestAsync();
            var versionEntry = manifest.Versions.FirstOrDefault(v => v.Id == mcVersionId);
            if (versionEntry == null)
            {
                _log.Error($"Minecraft version {mcVersionId} not found in version manifest");
                return null;
            }

            var jsonContent = await _download.DownloadStringAsync(versionEntry.Url, ct);
            var details = JsonSerializer.Deserialize<VersionDetails>(jsonContent);
            if (details == null)
            {
                _log.Error($"Failed to parse version details for {mcVersionId}");
                return null;
            }

            // Save version JSON + download client JAR
            var versionDir = Path.Combine(_config.VersionsDir, mcVersionId);
            Directory.CreateDirectory(versionDir);
            var jsonPath = _config.GetVersionJsonPath(mcVersionId);
            await File.WriteAllTextAsync(jsonPath, jsonContent, ct);

            if (!string.IsNullOrEmpty(details.Downloads.Client.Url))
                await _download.DownloadFileAsync(details.Downloads.Client.Url, _config.GetVersionJarPath(mcVersionId), null, ct);

            // Download asset index
            if (!string.IsNullOrEmpty(details.AssetIndex.Url))
            {
                var indexesDir = Path.Combine(_config.AssetsDir, "indexes");
                Directory.CreateDirectory(indexesDir);
                await _download.DownloadFileAsync(details.AssetIndex.Url,
                    Path.Combine(indexesDir, $"{details.AssetIndex.Id}.json"), null, ct);
            }
        }

        // Step 3: Install loader if specified
        if (index.Dependencies.ContainsKey("fabric-loader"))
        {
            _log.Info("Installing Fabric loader...");
            var result = await _fabric.InstallFabricAsync(mcVersionId, progress, ct);
            if (result != null) effectiveVersionId = result;
        }
        else if (index.Dependencies.ContainsKey("forge"))
        {
            _log.Warn("Forge modpacks require manual Forge installation (not yet automated)");
        }
        else if (index.Dependencies.ContainsKey("neoforge"))
        {
            _log.Warn("NeoForge modpacks require manual NeoForge installation (not yet automated)");
        }

        // Step 4: Create instance
        var instanceName = index.Name;
        if (string.IsNullOrWhiteSpace(instanceName))
            instanceName = Path.GetFileNameWithoutExtension(mrpackPath);

        var instance = new GameInstance
        {
            Name = instanceName,
            VersionId = effectiveVersionId,
        };
        _config.Config.Instances.Add(instance);
        var instanceDir = _config.GetInstanceDir(instance.Id);
        var modsDir = Path.Combine(instanceDir, "mods");
        Directory.CreateDirectory(modsDir);

        // Step 5: Download mod files
        if (index.Files.Count > 0)
        {
            _log.Info($"Downloading {index.Files.Count} mod files...");

            var totalFiles = index.Files.Count;
            var completed = 0;

            foreach (var file in index.Files)
            {
                ct.ThrowIfCancellationRequested();

                var url = file.DownloadUrl;
                if (string.IsNullOrEmpty(url)) continue;

                var destPath = Path.Combine(instanceDir, file.Path);
                var destDir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destDir))
                    Directory.CreateDirectory(destDir);

                try
                {
                    await _download.DownloadFileAsync(url, destPath, null, ct, file.Hashes?.Sha1);
                }
                catch (Exception ex)
                {
                    _log.Warn($"Failed to download {file.Path}: {ex.Message}");
                }

                completed++;
                progress?.Report((double)completed / totalFiles * 100);
            }
        }

        // Step 6: Extract overrides folder
        var overridesEntry = zip.Entries.FirstOrDefault(e =>
            e.FullName.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(e.Name));
        if (overridesEntry != null)
        {
            _log.Info("Extracting overrides...");
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase))
                    continue;

                var relativePath = entry.FullName.Substring("overrides/".Length);
                if (string.IsNullOrEmpty(relativePath)) continue;

                var destPath = Path.Combine(instanceDir, relativePath);

                if (string.IsNullOrEmpty(entry.Name))
                {
                    // Directory entry
                    Directory.CreateDirectory(destPath);
                }
                else
                {
                    var destParent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(destParent))
                        Directory.CreateDirectory(destParent);

                    entry.ExtractToFile(destPath, overwrite: true);
                }
            }
        }

        _config.Config.LastInstanceId = instance.Id;
        _config.Save();

        _log.Info($"Modpack '{instanceName}' imported successfully! Version: {effectiveVersionId}");
        return instanceName;
    }
}
