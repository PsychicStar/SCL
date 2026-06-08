using System.Security.Cryptography;

namespace SCL.Core.Services;

public class DownloadService
{
    private readonly HttpClient _http;
    private readonly ConfigService _config;
    private readonly LogService _log;
    private readonly SemaphoreSlim _parallelLimit = new(8);

    public DownloadService(HttpClient http, ConfigService config, LogService log)
    {
        _http = http;
        _config = config;
        _log = log;
    }

    /// <summary>Use BMCLAPI mirror (bangbang93) for faster downloads in China.</summary>
    public bool UseMirror
    {
        get => _config.Config.UseMirror;
        set { _config.Config.UseMirror = value; _config.Save(); }
    }

    /// <summary>Rewrites Mojang CDN URLs to BMCLAPI mirror if UseMirror is enabled.</summary>
    private string ResolveUrl(string url)
    {
        if (!UseMirror || string.IsNullOrEmpty(url)) return url;

        return url
            .Replace("https://resources.download.minecraft.com", "https://bmclapi2.bangbang93.com/assets")
            .Replace("https://launchermeta.mojang.com", "https://bmclapi2.bangbang93.com")
            .Replace("https://launcher.mojang.com", "https://bmclapi2.bangbang93.com")
            .Replace("https://libraries.minecraft.net", "https://bmclapi2.bangbang93.com/libraries");
    }

    public async Task DownloadFileAsync(
        string url, string savePath,
        IProgress<double>? progress = null,
        CancellationToken ct = default,
        string? expectedSha1 = null)
    {
        var dir = Path.GetDirectoryName(savePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        if (File.Exists(savePath))
            return;

        var tempPath = savePath + ".downloading";

        long existingBytes = 0;
        if (File.Exists(tempPath))
        {
            existingBytes = new FileInfo(tempPath).Length;
        }

        var request = new HttpRequestMessage(HttpMethod.Get, ResolveUrl(url));
        if (existingBytes > 0)
        {
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existingBytes, null);
        }

        var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            response.Dispose();
            request.Dispose();
            DeleteWithRetry(tempPath);
            existingBytes = 0;
            request = new HttpRequestMessage(HttpMethod.Get, ResolveUrl(url));
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        response.EnsureSuccessStatusCode();

        var totalBytes = (response.Content.Headers.ContentLength ?? -1) + existingBytes;

        await using var contentStream = await response.Content.ReadAsStreamAsync(ct);
        var fileMode = existingBytes > 0 ? FileMode.Append : FileMode.Create;
        await using var fileStream = new FileStream(tempPath, fileMode, FileAccess.Write, FileShare.Read,
            8192, useAsync: true);

        var buffer = new byte[8192];
        long totalRead = existingBytes;
        int bytesRead;

        while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
        {
            await fileStream.WriteAsync(buffer, 0, bytesRead, ct);
            totalRead += bytesRead;

            if (totalBytes > 0)
                progress?.Report((double)totalRead / totalBytes * 100);
        }

        await fileStream.FlushAsync(ct);
        fileStream.Close();

        response.Dispose();
        request.Dispose();

        if (File.Exists(savePath))
            DeleteWithRetry(savePath);
        File.Move(tempPath, savePath);

        // SHA1 verification
        if (!string.IsNullOrEmpty(expectedSha1))
        {
            var actualSha1 = ComputeSha1(savePath);
            if (!string.Equals(actualSha1, expectedSha1, StringComparison.OrdinalIgnoreCase))
            {
                var fileName = Path.GetFileName(savePath);
                _log.Error($"SHA1 mismatch: {fileName} (expected: {expectedSha1}, got: {actualSha1})");
                File.Delete(savePath);
                throw new InvalidOperationException(
                    $"SHA1 mismatch for {fileName}. Expected: {expectedSha1}, Got: {actualSha1}");
            }
        }
    }

    public async Task DownloadParallelAsync(
        IEnumerable<(string url, string path, string? sha1)> files,
        IProgress<double>? totalProgress = null,
        CancellationToken ct = default)
    {
        var fileList = files.ToList();
        if (fileList.Count == 0) return;

        var totalBytes = 0L;
        var downloadedBytes = 0L;
        var startTime = DateTime.UtcNow;
        var lockObj = new object();
        var lastReportTime = startTime;

        // Pre-scan: count already-downloaded file sizes
        foreach (var (_, path, _) in fileList)
        {
            if (File.Exists(path))
            {
                var size = new FileInfo(path).Length;
                totalBytes += size;
                downloadedBytes += size;
            }
        }

        // Query Content-Length via HEAD for files that still need downloading
        var filesToDownload = fileList.Where(f => !File.Exists(f.path)).ToList();
        if (filesToDownload.Count > 0)
        {
            using var headSemaphore = new SemaphoreSlim(16);
            var headTasks = filesToDownload.Select(async f =>
            {
                await headSemaphore.WaitAsync(ct);
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Head, ResolveUrl(f.url));
                    using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                    resp.EnsureSuccessStatusCode();
                    return resp.Content.Headers.ContentLength ?? 0L;
                }
                catch (Exception ex)
                {
                    _log.Error($"HEAD request failed for {f.url}: {ex.Message}");
                    return 0L;
                }
                finally { headSemaphore.Release(); }
            });
            var headSizes = await Task.WhenAll(headTasks);
            totalBytes += headSizes.Sum();
        }

        var tasks = fileList.Select(async file =>
        {
            await _parallelLimit.WaitAsync(ct);
            try
            {
                var fileBytes = await DownloadFileAndGetSizeAsync(file.url, file.path, ct, file.sha1);
                lock (lockObj)
                {
                    downloadedBytes += fileBytes;

                    // Throttle progress updates to max ~10 per second
                    var now = DateTime.UtcNow;
                    if (totalBytes > 0 && (now - lastReportTime).TotalMilliseconds >= 100)
                    {
                        var pct = (double)downloadedBytes / totalBytes * 100;
                        totalProgress?.Report(Math.Min(pct, 99.9));
                        lastReportTime = now;
                    }
                }
            }
            finally { _parallelLimit.Release(); }
        });

        await Task.WhenAll(tasks);

        // Final progress report
        if (totalBytes > 0)
            totalProgress?.Report(100);
    }

    private async Task<long> DownloadFileAndGetSizeAsync(string url, string savePath, CancellationToken ct, string? expectedSha1 = null)
    {
        try
        {
            if (File.Exists(savePath))
            {
                // Verify SHA1 for already-existing files before counting them
                if (!string.IsNullOrEmpty(expectedSha1))
                {
                    var actualSha1 = ComputeSha1(savePath);
                    if (!string.Equals(actualSha1, expectedSha1, StringComparison.OrdinalIgnoreCase))
                    {
                        _log.Error($"SHA1 mismatch for existing file: {Path.GetFileName(savePath)} (expected: {expectedSha1}, got: {actualSha1})");
                        DeleteWithRetry(savePath);
                        // Fall through to re-download
                    }
                    else
                    {
                        return new FileInfo(savePath).Length;
                    }
                }
                return new FileInfo(savePath).Length;
            }

            var dir = Path.GetDirectoryName(savePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var tempPath = savePath + ".downloading";
            DeleteWithRetry(tempPath);

            var request = new HttpRequestMessage(HttpMethod.Get, ResolveUrl(url));
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            await using var contentStream = await response.Content.ReadAsStreamAsync(ct);
            await using var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.Read, 8192, useAsync: true);

            var buffer = new byte[8192];
            var total = 0L;
            int read;
            while ((read = await contentStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer, 0, read, ct);
                total += read;
            }

            await fileStream.FlushAsync(ct);
            fileStream.Close();
            response.Dispose();
            request.Dispose();

            if (File.Exists(savePath)) File.Delete(savePath);
            File.Move(tempPath, savePath);

            // SHA1 verification
            if (!string.IsNullOrEmpty(expectedSha1))
            {
                var actualSha1 = ComputeSha1(savePath);
                if (!string.Equals(actualSha1, expectedSha1, StringComparison.OrdinalIgnoreCase))
                {
                    var fileName = Path.GetFileName(savePath);
                    _log.Error($"SHA1 mismatch: {fileName} (expected: {expectedSha1}, got: {actualSha1})");
                    DeleteWithRetry(savePath);
                    return 0;
                }
            }

            return total;
        }
        catch (Exception ex)
        {
            _log.Error($"DownloadFileAndGetSize failed for {url}: {ex.Message}");
            return 0;
        }
    }

    public async Task<string> DownloadStringAsync(string url, CancellationToken ct = default)
    {
        return await _http.GetStringAsync(ResolveUrl(url), ct);
    }

    private static void DeleteWithRetry(string path)
    {
        for (var i = 0; i < 3; i++)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                return;
            }
            catch
            {
                Thread.Sleep(100);
            }
        }
    }

    private static string ComputeSha1(string filePath)
    {
        using var sha1 = SHA1.Create();
        using var fs = File.OpenRead(filePath);
        return BitConverter.ToString(sha1.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
    }
}
