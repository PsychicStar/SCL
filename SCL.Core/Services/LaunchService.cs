using System.Diagnostics;
using System.IO.Compression;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class LaunchService
{
    private readonly ConfigService _config;
    private readonly DownloadService _download;
    private readonly LogService _log;

    public LaunchService(ConfigService config, DownloadService download, LogService log)
    {
        _config = config;
        _download = download;
        _log = log;
    }

    public async Task<Process> LaunchAsync(
        VersionDetails details,
        string versionId,
        string username,
        string javaPath,
        int maxMemoryMb,
        string? gameDirOverride = null,
        string? onlineUuid = null,
        string? onlineAccessToken = null)
    {
        var nativesDir = Path.Combine(_config.VersionsDir, versionId, "natives");
        ExtractNatives(details, nativesDir);

        var libraries = GetLibraryClasspath(details, _config.LibrariesDir);
        var versionJar = _config.GetVersionJarPath(versionId);

        var classpath = string.Join(";", new[] { versionJar }.Concat(libraries));

        var offlineUuid = onlineUuid ?? GenerateOfflineUuid(username);
        var accessToken = onlineAccessToken ?? "0";
        var userType = onlineUuid != null ? "msa" : "legacy";
        var gameDir = gameDirOverride ?? _config.MinecraftDir;
        var assetsDir = _config.AssetsDir;

        var jvmArgs = new List<string>
        {
            $"-Xmx{maxMemoryMb}M",
            $"-Djava.library.path=\"{nativesDir}\"",
            $"-Dminecraft.launcher.brand=\"SCL\"",
            $"-Dminecraft.launcher.version=\"1.0\"",
        };

        // Logging config for modern versions
        if (details.Logging?.Client?.File?.Id != null)
        {
            var logConfigPath = await DownloadLoggingConfig(details);
            if (logConfigPath != null)
            {
                var logArg = details.Logging.Client.Argument
                    .Replace("${path}", logConfigPath.Replace("\\", "/"));
                jvmArgs.Add(logArg);
            }
        }

        jvmArgs.Add("-cp");
        jvmArgs.Add($"\"{classpath}\"");
        jvmArgs.Add(details.MainClass);

        var gameArgs = BuildGameArgs(details, username, versionId, gameDir, assetsDir, offlineUuid, accessToken, userType);

        var allArgs = jvmArgs.Concat(gameArgs).ToList();
        _log.Info($"启动参数: {string.Join(" ", allArgs)}");

        if (!File.Exists(javaPath))
        {
            _log.Error($"Java 路径不存在: {javaPath}");
            throw new FileNotFoundException($"Java 可执行文件未找到: {javaPath}");
        }

        var psi = new ProcessStartInfo
        {
            FileName = javaPath,
            Arguments = string.Join(" ", allArgs),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = gameDir
        };

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };

        process.OutputDataReceived += (s, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                _log.Game(e.Data);
        };
        process.ErrorDataReceived += (s, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                _log.GameError(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        _ = Task.Run(async () =>
        {
            await process.WaitForExitAsync();
            _log.Info($"Minecraft 已退出 (退出码 {process.ExitCode})");
        });

        return process;
    }

    private static List<string> BuildGameArgs(VersionDetails details, string username,
        string versionId, string gameDir, string assetsDir, string uuid,
        string accessToken, string userType)
    {
        var vars = new Dictionary<string, string>
        {
            ["auth_player_name"] = username,
            ["version_name"] = versionId,
            ["game_directory"] = gameDir,
            ["assets_root"] = assetsDir,
            ["assets_index_name"] = details.AssetIndex.Id,
            ["auth_uuid"] = uuid,
            ["auth_access_token"] = accessToken,
            ["user_type"] = userType,
            ["version_type"] = details.Type,
            ["clientid"] = "0",
            ["auth_xuid"] = "0",
            ["user_properties"] = "{}"
        };

        List<string> rawArgs;

        if (details.UsesNewArguments)
        {
            // New format: arguments.game can contain both strings and nested arrays.
            // Nested arrays like ["--arg", "value"] need to be flattened into individual args.
            rawArgs = details.Arguments!.Game
                .SelectMany(e => e.ValueKind == System.Text.Json.JsonValueKind.Array
                    ? e.EnumerateArray().Select(a => a.GetString()!)
                    : new[] { e.GetString()! })
                .ToList();
        }
        else if (!string.IsNullOrEmpty(details.MinecraftArguments))
        {
            rawArgs = details.MinecraftArguments.Split(' ').ToList();
        }
        else
        {
            rawArgs = ["--username", "${auth_player_name}", "--version", "${version_name}",
                "--gameDir", "${game_directory}", "--assetsDir", "${assets_root}",
                "--assetIndex", "${assets_index_name}", "--uuid", "${auth_uuid}",
                "--accessToken", "${auth_access_token}", "--userType", "${user_type}",
                "--versionType", "${version_type}"];
        }

        return rawArgs.Select(arg => ResolveArg(arg, vars)).ToList();
    }

    private static string ResolveArg(string arg, Dictionary<string, string> vars)
    {
        foreach (var (key, value) in vars)
        {
            arg = arg.Replace($"${{{key}}}", value);
        }
        return arg;
    }

    private async Task<string?> DownloadLoggingConfig(VersionDetails details)
    {
        if (details.Logging?.Client?.File?.Url == null) return null;

        var loggingDir = Path.Combine(_config.AssetsDir, "log_configs");
        Directory.CreateDirectory(loggingDir);

        var fileId = details.Logging.Client.File.Id;
        var configPath = Path.Combine(loggingDir, fileId);

        if (!File.Exists(configPath))
        {
            try
            {
                await _download.DownloadFileAsync(details.Logging.Client.File.Url, configPath);
            }
            catch (Exception ex)
            {
                _log.Error($"DownloadLoggingConfig failed: {ex.Message}");
                return null;
            }
        }

        return configPath;
    }

    private void ExtractNatives(VersionDetails details, string nativesDir)
    {
        if (Directory.Exists(nativesDir) && Directory.GetFiles(nativesDir).Length > 0)
            return;

        Directory.CreateDirectory(nativesDir);

        var osKey = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "osx"
            : "linux";

        foreach (var lib in details.Libraries)
        {
            if (lib.Natives == null) continue;
            if (!lib.Natives.TryGetValue(osKey, out var nativeClassifier)) continue;

            // Filter by library rules (same logic as GetLibraryClasspath)
            if (!IsLibraryAllowedOnCurrentOs(lib)) continue;

            var classifierPath = lib.Downloads?.Classifiers?.GetValueOrDefault(nativeClassifier)?.Path;
            if (string.IsNullOrEmpty(classifierPath)) continue;

            var jarPath = Path.Combine(_config.LibrariesDir, classifierPath);

            if (!File.Exists(jarPath)) continue;

            try
            {
                using var zip = ZipFile.OpenRead(jarPath);
                foreach (var entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    if (entry.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var ext = Path.GetExtension(entry.Name).ToLowerInvariant();
                    if (ext is not (".dll" or ".so" or ".dylib" or ".jnilib"))
                        continue;

                    var destPath = Path.Combine(nativesDir, entry.Name);
                    if (!File.Exists(destPath))
                        entry.ExtractToFile(destPath, overwrite: false);
                }
            }
            catch (Exception ex)
            {
                _log.Error($"ExtractNatives failed for {jarPath}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Checks whether a library's rules allow it on the current OS.
    /// A library with no rules is allowed by default.
    /// A library with only "disallow" rules is allowed unless disallowed.
    /// A library with "allow" rules is disallowed unless explicitly allowed.
    /// </summary>
    private static bool IsLibraryAllowedOnCurrentOs(VersionLibrary lib)
    {
        if (lib.Rules == null || lib.Rules.Count == 0)
            return true;

        var currentOs = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "osx"
            : "linux";

        var allowed = false;
        var hasAllowRule = false;

        foreach (var rule in lib.Rules)
        {
            if (!rule.TryGetProperty("action", out var action))
                continue;

            var isAllow = action.GetString() == "allow";

            if (rule.TryGetProperty("os", out var os))
            {
                if (os.TryGetProperty("name", out var osName) && osName.GetString() == currentOs)
                {
                    hasAllowRule = hasAllowRule || isAllow;
                    if (isAllow) allowed = true;
                    else allowed = false; // Explicit disallow for current OS
                }
            }
            else
            {
                // Rule without OS applies to all platforms
                if (!isAllow) allowed = false;
            }
        }

        // If there are allow rules but none matched, the library is disallowed
        return hasAllowRule ? allowed : !hasAllowRule || allowed;
    }

    private static string GenerateOfflineUuid(string username)
    {
        var input = $"OfflinePlayer:{username}";
        var bytes = System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes(input));
        bytes[6] = (byte)((bytes[6] & 0x0f) | 0x30);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }

    private static List<string> GetLibraryClasspath(VersionDetails details, string librariesDir)
    {
        var paths = new List<string>();
        foreach (var lib in details.Libraries)
        {
            var artifactPath = lib.Downloads?.Artifact?.Path;
            if (string.IsNullOrEmpty(artifactPath)) continue;

            // Skip libraries with incompatible rules
            if (!IsLibraryAllowedOnCurrentOs(lib)) continue;

            var fullPath = Path.Combine(librariesDir, artifactPath);
            if (File.Exists(fullPath))
                paths.Add(fullPath);
        }
        return paths;
    }
}
