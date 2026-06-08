using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class JavaService
{
    private readonly ConfigService _config;
    private readonly HttpClient _http;
    private readonly DownloadService _download;
    private readonly LogService _log;

    public JavaService(ConfigService config, HttpClient http, DownloadService download, LogService log)
    {
        _config = config;
        _http = http;
        _download = download;
        _log = log;
    }

    private List<JavaInfo>? _cachedJavas;

    public List<JavaInfo> FindAllJava()
    {
        if (_cachedJavas != null) return _cachedJavas;
        return RefreshJavas();
    }

    public List<JavaInfo> RefreshJavas()
    {
        _cachedJavas = DetectAllJava();
        return _cachedJavas;
    }

    private List<JavaInfo> DetectAllJava()
    {
        var results = new List<JavaInfo>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenVersions = new Dictionary<string, JavaInfo>();

        foreach (var path in GetAllJavaCandidates())
        {
            var fullPath = Path.GetFullPath(path);
            if (!seenPaths.Add(fullPath)) continue;
            if (!File.Exists(fullPath)) continue;

            var info = ParseVersion(fullPath);
            if (info == null) continue;

            var key = $"{info.MajorVersion}|{info.Version}";
            if (seenVersions.TryGetValue(key, out var existing))
            {
                if (fullPath.EndsWith("javaw.exe", StringComparison.OrdinalIgnoreCase))
                    seenVersions[key] = info;
            }
            else
            {
                seenVersions[key] = info;
            }
        }

        return seenVersions.Values
            .OrderByDescending(j => j.MajorVersion)
            .ToList();
    }

    public JavaInfo? FindBestJava(IEnumerable<JavaInfo> allJavas, string mcVersionId)
    {
        // Always pick the highest available Java - new versions need it, old versions tolerate it
        return allJavas
            .OrderByDescending(j => j.MajorVersion)
            .FirstOrDefault();
    }

    public static int GetRequiredJavaMajor(string mcVersionId)
    {
        var parts = mcVersionId.TrimStart('v').Split('.');
        if (parts.Length >= 2 &&
            int.TryParse(parts[0], out var major) &&
            int.TryParse(parts[1], out var minor))
        {
            if (major == 1 && minor >= 20) return 21;
            if (major == 1 && minor >= 18) return 17;
            if (major == 1 && minor >= 17) return 16;
        }
        return 8;
    }

    private static IEnumerable<string> GetAllJavaCandidates()
    {
        var searchRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            @"C:\Program Files\Eclipse Adoptium",
            @"C:\Program Files\Eclipse Foundation",
            @"C:\Program Files\Microsoft",
            @"C:\Program Files\Zulu",
            @"C:\Program Files\BellSoft",
            @"C:\Program Files\Semeru",
            @"C:\Program Files\Amazon Corretto",
            @"C:\Program Files\ojdkbuild",
            @"C:\Program Files\JetBrains",
            @"C:\Program Files\Android",
        };

        var exeNames = new[] { "javaw.exe", "java.exe" };

        foreach (var root in searchRoots)
        {
            if (!Directory.Exists(root)) continue;

            foreach (var exeName in exeNames)
            {
                var direct = Path.Combine(root, "bin", exeName);
                if (File.Exists(direct)) yield return direct;

                foreach (var subDir in GetSubDirectoriesSafe(root))
                {
                    yield return Path.Combine(subDir, "bin", exeName);

                    // Some JDKs are nested deeper (e.g. JetBrains/jbr/bin/)
                    foreach (var subSubDir in GetSubDirectoriesSafe(subDir))
                    {
                        yield return Path.Combine(subSubDir, "bin", exeName);
                    }
                }
            }
        }

        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrEmpty(javaHome))
        {
            foreach (var exeName in exeNames)
                yield return Path.Combine(javaHome, "bin", exeName);
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';'))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            foreach (var exeName in exeNames)
                yield return Path.Combine(dir.Trim(), exeName);
        }

        yield return "javaw.exe";
        yield return "java.exe";
    }

    private static JavaInfo? ParseVersion(string javaPath)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = javaPath,
                    Arguments = "-version",
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var output = process.StandardError.ReadToEnd();
            process.WaitForExit(3000);

            if (!process.HasExited)
            {
                process.Kill();
                return null;
            }

            if (process.ExitCode != 0) return null;

            return ParseVersionOutput(javaPath, output);
        }
        catch
        {
            return null;
        }
    }

    private static JavaInfo? ParseVersionOutput(string javaPath, string output)
    {
        // Java 8 style: java version "1.8.0_421"
        // Java 11+ style: openjdk version "21.0.5" 2024-10-15 LTS
        // Oracle style: java version "21.0.5" 2024-10-15 LTS

        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;

        var versionStr = "";
        var vendor = "";

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            var quoteStart = trimmed.IndexOf('"');
            if (quoteStart >= 0)
            {
                var quoteEnd = trimmed.IndexOf('"', quoteStart + 1);
                if (quoteEnd > quoteStart)
                {
                    versionStr = trimmed.Substring(quoteStart + 1, quoteEnd - quoteStart - 1);
                }
            }

            if (trimmed.Contains("OpenJDK", StringComparison.OrdinalIgnoreCase))
                vendor = "OpenJDK";
            else if (trimmed.Contains("GraalVM", StringComparison.OrdinalIgnoreCase))
                vendor = "GraalVM";
            else if (trimmed.Contains("Zulu", StringComparison.OrdinalIgnoreCase))
                vendor = "Zulu";
            else if (trimmed.Contains("Corretto", StringComparison.OrdinalIgnoreCase))
                vendor = "Corretto";
            else if (trimmed.Contains("Oracle", StringComparison.OrdinalIgnoreCase) ||
                     trimmed.Contains("Java(TM)", StringComparison.OrdinalIgnoreCase))
                vendor = "Oracle";
            else if (trimmed.Contains("Temurin", StringComparison.OrdinalIgnoreCase))
                vendor = "Temurin";
            else if (trimmed.Contains("Dragonwell", StringComparison.OrdinalIgnoreCase))
                vendor = "Dragonwell";
            else if (trimmed.Contains("JetBrains", StringComparison.OrdinalIgnoreCase) ||
                     trimmed.Contains("JBR", StringComparison.OrdinalIgnoreCase))
                vendor = "JetBrains";
            else if (trimmed.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
                vendor = "Microsoft";
            else if (trimmed.Contains("Semeru", StringComparison.OrdinalIgnoreCase))
                vendor = "Semeru";
            else if (trimmed.Contains("Liberica", StringComparison.OrdinalIgnoreCase))
                vendor = "Liberica";

            if (!string.IsNullOrEmpty(versionStr) && !string.IsNullOrEmpty(vendor))
                break;
        }

        if (string.IsNullOrEmpty(versionStr)) return null;

        // Parse "1.8.0_421" -> 8, or "21.0.5" -> 21
        var parts = versionStr.Split('.');
        int major;
        if (parts.Length >= 3 && parts[0] == "1")
            major = int.Parse(parts[1]);
        else if (parts.Length >= 1)
            major = int.Parse(parts[0]);
        else
            return null;

        return new JavaInfo
        {
            Path = javaPath,
            Version = versionStr,
            MajorVersion = major,
            Vendor = vendor
        };
    }

    public async Task<JavaInfo?> DownloadJavaAsync(int majorVersion, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        _log.Info($"正在查找 Java {majorVersion} 下载源...");

        var apiUrl = $"https://api.adoptium.net/v3/assets/latest/{majorVersion}/hotspot?image_type=jre&os=windows&architecture=x64";
        var json = await _http.GetStringAsync(apiUrl, ct);

        using var doc = JsonDocument.Parse(json);
        var binaries = doc.RootElement.EnumerateArray().FirstOrDefault();

        if (binaries.ValueKind == JsonValueKind.Undefined)
        {
            _log.Error($"未找到 Java {majorVersion} 的下载源");
            return null;
        }

        var package = binaries.GetProperty("binary");
        var downloadUrl = package.GetProperty("installer").GetProperty("link").GetString()!;
        var versionStr = binaries.GetProperty("version").GetProperty("openjdk_version").GetString()!;

        var runtimesDir = Path.Combine(_config.MinecraftDir, "runtimes");
        var javaDir = Path.Combine(runtimesDir, $"java-{majorVersion}");
        var zipTempPath = Path.Combine(runtimesDir, $"java-{majorVersion}.zip");

        if (Directory.Exists(javaDir))
        {
            var javaExe = Path.Combine(javaDir, "bin", "javaw.exe");
            if (File.Exists(javaExe))
            {
                _log.Info($"Java {majorVersion} 已存在");
                return new JavaInfo { Path = javaExe, Version = versionStr, MajorVersion = majorVersion, Vendor = "Adoptium" };
            }
        }

        Directory.CreateDirectory(runtimesDir);

        _log.Info($"正在下载 Java {majorVersion} ({versionStr})...");
        await _download.DownloadFileAsync(downloadUrl, zipTempPath, progress, ct);

        // ZIP files from Adoptium contain a root folder like "jdk-21.0.5+11-jre"
        _log.Info("正在解压 Java...");
        Directory.CreateDirectory(javaDir);

        using var zip = ZipFile.OpenRead(zipTempPath);
        foreach (var entry in zip.Entries)
        {
            var entryPath = entry.FullName;
            // Strip the top-level folder from the zip
            var slashIndex = entryPath.IndexOfAny(['/', '\\']);
            var relativePath = slashIndex >= 0 ? entryPath.Substring(slashIndex + 1) : entryPath;
            if (string.IsNullOrEmpty(relativePath)) continue;

            var destPath = Path.Combine(javaDir, relativePath);
            if (entryPath.EndsWith("/") || entryPath.EndsWith("\\"))
            {
                Directory.CreateDirectory(destPath);
            }
            else
            {
                var destDir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destDir))
                    Directory.CreateDirectory(destDir);
                entry.ExtractToFile(destPath, overwrite: true);
            }
        }

        DeleteWithRetry(zipTempPath);

        var javaExePath = Path.Combine(javaDir, "bin", "javaw.exe");
        if (File.Exists(javaExePath))
        {
            _config.Config.JavaPath = javaExePath;
            _config.Save();
            _log.Info($"Java {majorVersion} 下载安装完成");
            return new JavaInfo { Path = javaExePath, Version = versionStr, MajorVersion = majorVersion, Vendor = "Adoptium" };
        }

        _log.Error("Java 安装后未找到可执行文件");
        return null;
    }

    private static string[] GetSubDirectoriesSafe(string path)
    {
        try { return Directory.GetDirectories(path); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"GetSubDirectoriesSafe failed for {path}: {ex.Message}"); return []; }
    }

    private static void DeleteWithRetry(string path)
    {
        for (var i = 0; i < 3; i++)
            try { if (File.Exists(path)) File.Delete(path); return; }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"DeleteWithRetry: {ex.Message}"); Thread.Sleep(100); }
    }
}
