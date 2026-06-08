using System.Diagnostics;
using System.Text.Json;

namespace SCL.Core.Services;

public class NeoForgeService
{
    private readonly HttpClient _http;
    private readonly ConfigService _config;
    private readonly JavaService _java;
    private readonly DownloadService _download;
    private readonly LogService _log;

    public NeoForgeService(HttpClient http, ConfigService config, JavaService java,
        DownloadService download, LogService log)
    {
        _http = http;
        _config = config;
        _java = java;
        _download = download;
        _log = log;
    }

    public async Task<List<string>> GetVersionsAsync()
    {
        try
        {
            var json = await _http.GetStringAsync("https://maven.neoforged.net/api/versions");
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to get NeoForge version list: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// Installs NeoForge for a given Minecraft version.
    /// Returns the installed version ID on success, null on failure.
    /// </summary>
    public async Task<string?> InstallAsync(string mcVersion,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!_config.IsVersionInstalled(mcVersion))
        {
            _log.Error("Please install vanilla Minecraft first");
            return null;
        }

        var versions = await GetVersionsAsync();
        // NeoForge versions look like "1.21.5-21.5.65-beta"
        var matches = versions
            .Where(v => v.StartsWith(mcVersion + "-"))
            .OrderByDescending(v => v)
            .ToList();

        if (matches.Count == 0)
        {
            _log.Error($"No NeoForge version found for Minecraft {mcVersion}");
            return null;
        }

        // Use the latest stable, or latest beta if no stable
        var neoVersion = matches.FirstOrDefault(v => !v.Contains("beta"))
                         ?? matches.First();

        _log.Info($"Installing NeoForge {neoVersion}...");

        // NeoForge installer URL pattern varies:
        // Older: neoforge-<version>-installer.jar
        // Newer (1.21+): neoforge-<version>-installer.jar at a different Maven path
        var installerUrl =
            $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{neoVersion}/neoforge-{neoVersion}-installer.jar";

        var installerDir = Path.Combine(_config.MinecraftDir, "installers");
        var installerPath = Path.Combine(installerDir, $"neoforge-{neoVersion}-installer.jar");
        Directory.CreateDirectory(installerDir);

        if (!File.Exists(installerPath))
        {
            try
            {
                await _download.DownloadFileAsync(installerUrl, installerPath, progress, ct);
            }
            catch (Exception ex)
            {
                _log.Error($"Failed to download NeoForge installer: {ex.Message}");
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

        _log.Info("Running NeoForge installer (this may take a minute)...");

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
            _log.Error("Failed to start NeoForge installer process");
            return null;
        }

        var output = await process.StandardOutput.ReadToEndAsync(ct);
        var error = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0)
        {
            _log.Error($"NeoForge installer failed (exit code {process.ExitCode})");
            var errorLines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var lastError = errorLines.LastOrDefault() ?? "Unknown error";
            _log.Error($"Last error: {lastError}");
            return null;
        }

        // Verify the installed version JSON exists
        // NeoForge produces version IDs like "neoforge-<neoVersion>"
        var neoVersionId = $"neoforge-{neoVersion}";
        var versionJsonPath = Path.Combine(_config.VersionsDir, neoVersionId, $"{neoVersionId}.json");
        if (!File.Exists(versionJsonPath))
        {
            _log.Error($"NeoForge installer completed but version JSON not found at: {versionJsonPath}");
            _log.Error($"Installer output: {output}");
            return null;
        }

        _log.Info($"NeoForge {neoVersion} installed successfully! Version ID: {neoVersionId}");
        return neoVersionId;
    }
}
