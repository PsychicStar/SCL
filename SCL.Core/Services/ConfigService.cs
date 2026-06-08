using System.Text.Json;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class ConfigService
{
    private string _configPath = string.Empty;
    private string _configDir = string.Empty;
    private SCLConfig _config = new();

    public SCLConfig Config => _config;

    private static string ExeDir => AppContext.BaseDirectory;

    private string _minecraftDir = string.Empty;
    public string MinecraftDir => _minecraftDir;

    public string VersionsDir => Path.Combine(MinecraftDir, "versions");
    public string LibrariesDir => Path.Combine(MinecraftDir, "libraries");
    public string AssetsDir => Path.Combine(MinecraftDir, "assets");

    public ConfigService()
    {
        Load();
    }

    private void Load()
    {
        // Start with default path, will be overridden by saved config
        _minecraftDir = Path.Combine(ExeDir, ".sclminecraft");
        _configDir = Path.Combine(_minecraftDir, "config");
        _configPath = Path.Combine(_configDir, "config.json");

        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                _config = JsonSerializer.Deserialize<SCLConfig>(json) ?? new SCLConfig();

                // Apply saved MinecraftDir AFTER deserialization
                if (!string.IsNullOrEmpty(_config.MinecraftDir))
                {
                    _minecraftDir = _config.MinecraftDir;
                }
            }

            if (!Directory.Exists(_configDir))
                Directory.CreateDirectory(_configDir);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ConfigService.Load failed: {ex.Message}");
            _config = new SCLConfig();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(_configDir);
        _config.MinecraftDir = _minecraftDir;
        var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_configPath, json);
    }

    /// <summary>
    /// Updates the Minecraft directory at runtime and persists the change.
    /// Must be called when the user changes the directory in Settings.
    /// </summary>
    public void SetMinecraftDir(string newDir)
    {
        if (string.IsNullOrEmpty(newDir))
            return;

        _minecraftDir = newDir;
        _config.MinecraftDir = newDir;
        Save();
    }

    public bool IsVersionInstalled(string versionId)
    {
        var jarPath = Path.Combine(VersionsDir, versionId, $"{versionId}.jar");
        var jsonPath = Path.Combine(VersionsDir, versionId, $"{versionId}.json");
        return File.Exists(jarPath) && File.Exists(jsonPath);
    }

    public string GetVersionJsonPath(string versionId)
        => Path.Combine(VersionsDir, versionId, $"{versionId}.json");

    public string GetVersionJarPath(string versionId)
        => Path.Combine(VersionsDir, versionId, $"{versionId}.jar");

    public string GetInstanceDir(string instanceId)
        => Path.Combine(MinecraftDir, "instances", instanceId);

    public void EnsureDefaultInstance()
    {
        if (_config.Instances.Count == 0)
        {
            var defaultInstance = new GameInstance
            {
                Id = "default",
                Name = "默认实例",
                MaxMemoryMb = _config.MaxMemoryMb,
                JavaPath = _config.JavaPath
            };
            _config.Instances.Add(defaultInstance);
            _config.LastInstanceId = defaultInstance.Id;
            Save();
        }
    }
}
