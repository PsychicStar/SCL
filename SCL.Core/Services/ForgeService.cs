using System.Diagnostics;
using System.Text.Json;

namespace SCL.Core.Services;

public class ForgeService
{
    private readonly HttpClient _http;
    private readonly ConfigService _config;
    private readonly JavaService _java;
    private readonly DownloadService _download;
    private readonly LogService _log;

    public ForgeService(HttpClient http, ConfigService config, JavaService java,
        DownloadService download, LogService log)
    {
        _http = http;
        _config = config;
        _java = java;
        _download = download;
        _log = log;
    }

    public async Task<List<string>> GetSupportedVersionsAsync()
    {
        try
        {
            var json = await _http.GetStringAsync(
                "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json");
            using var doc = JsonDocument.Parse(json);
            var promos = doc.RootElement.GetProperty("promos");

            var versions = new HashSet<string>();
            foreach (var prop in promos.EnumerateObject())
            {
                if (prop.Name.EndsWith("-recommended") || prop.Name.EndsWith("-latest"))
                {
                    var mcVersion = prop.Name[..prop.Name.LastIndexOf('-')];
                    versions.Add(mcVersion);
                }
            }
            return versions.OrderByDescending(v => v).ToList();
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to get Forge version list: {ex.Message}");
            return [];
        }
    }

    public async Task<string?> GetForgeVersionAsync(string mcVersion)
    {
        try
        {
            var json = await _http.GetStringAsync(
                "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json");
            using var doc = JsonDocument.Parse(json);
            var promos = doc.RootElement.GetProperty("promos");

            // Try recommended first, then latest
            if (promos.TryGetProperty($"{mcVersion}-recommended", out var rec))
                return rec.GetString();
            if (promos.TryGetProperty($"{mcVersion}-latest", out var lat))
                return lat.GetString();

            return null;
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to get Forge version for {mcVersion}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Installs Forge for a given Minecraft version.
    /// Returns the installed version ID (e.g. "1.20.1-forge-47.3.0") on success, null on failure.
    /// </summary>
    public async Task<string?> InstallAsync(string mcVersion,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!_config.IsVersionInstalled(mcVersion))
        {
            _log.Error("Please install vanilla Minecraft first");
            return null;
        }

        var forgeVersion = await GetForgeVersionAsync(mcVersion);
        if (forgeVersion == null)
        {
            _log.Error($"No Forge version found for Minecraft {mcVersion}");
            return null;
        }

        _log.Info($"Installing Forge {mcVersion}-{forgeVersion}...");

        // Forge uses different Maven coordinates for new vs old versions
        // New format (1.20+): net.minecraftforge:forge:<mcVersion>-<forgeVersion>
        // The installer URL pattern
        var fullVersion = $"{mcVersion}-{forgeVersion}";
        var installerUrl =
            $"https://maven.minecraftforge.net/net/minecraftforge/forge/{fullVersion}/forge-{fullVersion}-installer.jar";

        var installerDir = Path.Combine(_config.MinecraftDir, "installers");
        var installerPath = Path.Combine(installerDir, $"forge-{fullVersion}-installer.jar");
        Directory.CreateDirectory(installerDir);

        if (!File.Exists(installerPath))
        {
            try
            {
                await _download.DownloadFileAsync(installerUrl, installerPath, progress, ct);
            }
            catch (Exception ex)
            {
                _log.Error($"Failed to download Forge installer: {ex.Message}");
                // Clean up partial download
                try { File.Delete(installerPath); } catch (Exception delEx) { _log.Error($"清理下载文件失败: {delEx.Message}"); }
                return null;
            }
        }

        var javaPath = _java.FindAllJava().FirstOrDefault()?.Path;
        if (string.IsNullOrEmpty(javaPath) || !File.Exists(javaPath))
        {
            _log.Error("No Java runtime found. Please install Java first.");
            return null;
        }

        _log.Info("Running Forge installer (this may take a minute)...");

        var psi = new ProcessStartInfo
        {
            FileName = javaPath,
            Arguments = $"-jar \"{installerPath}\" --installClient \"{_config.MinecraftDir}\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi);
        if (process == null)
        {
            _log.Error("Failed to start Forge installer process");
            return null;
        }

        var output = await process.StandardOutput.ReadToEndAsync(ct);
        var error = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0)
        {
            _log.Error($"Forge installer failed (exit code {process.ExitCode}): {error}");
            // Try to show the most relevant error line
            var errorLines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var lastError = errorLines.LastOrDefault() ?? "Unknown error";
            _log.Error($"Last error: {lastError}");
            return null;
        }

        // Verify the installed version JSON exists
        var forgeVersionId = $"{mcVersion}-forge-{forgeVersion}";
        var versionJsonPath = Path.Combine(_config.VersionsDir, forgeVersionId, $"{forgeVersionId}.json");
        if (!File.Exists(versionJsonPath))
        {
            _log.Error($"Forge installer completed but version JSON not found at: {versionJsonPath}");
            _log.Error($"Installer output: {output}");
            // Check if the output mentions the actual version ID
            var match = System.Text.RegularExpressions.Regex.Match(output, @"version[:\s]+([\w.\-]+)");
            if (match.Success)
            {
                forgeVersionId = match.Groups[1].Value;
                versionJsonPath = Path.Combine(_config.VersionsDir, forgeVersionId, $"{forgeVersionId}.json");
                if (!File.Exists(versionJsonPath))
                {
                    _log.Error($"Also tried {forgeVersionId} but not found");
                    return null;
                }
            }
            else
            {
                return null;
            }
        }

        _log.Info($"Forge {forgeVersion} installed successfully! Version ID: {forgeVersionId}");
        return forgeVersionId;
    }
}
